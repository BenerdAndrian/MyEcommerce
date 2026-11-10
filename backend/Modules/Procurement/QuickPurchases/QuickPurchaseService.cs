using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

public interface IQuickPurchaseService
{
    // Lập phiếu: một transaction ghi phiếu + cộng tồn + giá vốn + chi két / khoản ứng; vượt hạn mức → PendingReview + báo Admin
    Task<QuickPurchaseDto> CreateAsync(int warehouseId, CreateQuickPurchaseDto dto, CancellationToken ct = default);
    Task<QuickPurchaseDto> GetAsync(int id, CancellationToken ct = default);
    Task<PagedResult<QuickPurchaseDto>> QueryAsync(QuickPurchaseQueryDto query, CancellationToken ct = default);
    // Admin duyệt / không duyệt phiếu chờ duyệt (quy trách nhiệm, không đảo tồn / tiền)
    Task<QuickPurchaseDto> ReviewAsync(int id, ReviewQuickPurchaseDto dto, CancellationToken ct = default);
}

public sealed class QuickPurchaseService(
    StoreDbContext db,
    IInventoryService inventory,
    IPurchaseUnitService purchaseUnits,
    IStockOperators operators,
    IStoreCashDrawer drawer,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    ICurrentUserService currentUser,
    IOptions<StoreCurrencyOptions> currency,
    TimeProvider time) : IQuickPurchaseService
{
    private bool IsAdmin => currentUser.IsInRole("Admin");
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<QuickPurchaseDto> CreateAsync(int warehouseId, CreateQuickPurchaseDto dto, CancellationToken ct = default)
    {
        await EnsureCanOperateAsync(warehouseId, ct);
        var key = dto.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > QuickPurchaseRules.MaxKeyLength)
            throw new BadRequestException($"Khóa idempotency là bắt buộc (tối đa {QuickPurchaseRules.MaxKeyLength} ký tự).");
        if (await FindIdAsync(warehouseId, key, ct) is { } existingId)
            return SameRequest(await LoadDtoAsync(existingId, ct), dto);
        if (!await db.Set<Warehouse>().AnyAsync(x => x.Id == warehouseId && x.IsActive, ct))
            throw new BadRequestException("Kho nhận không tồn tại hoặc đã tắt.");

        var code = CurrencyPrecision.Normalize(currency.Value.BaseCurrency);
        var lines = dto.Lines ?? [];
        var payments = dto.Payments ?? [];
        if (QuickPurchaseRules.ValidateLines(lines.Select(x => x.ProductVariantId).ToList()) is { } error)
            throw new BadRequestException(error);

        var slip = new QuickPurchase
        {
            WarehouseId = warehouseId, Place = Trim(dto.Place), Note = Trim(dto.Note), IdempotencyKey = key, Currency = code,
            CreatedByUserId = currentUser.UserId, CreatedAt = Now
        };
        foreach (var input in lines)
        {
            QuickPurchaseRules.EnsureMoney(input.Amount, code, "Tiền dòng hàng", allowZero: true);
            var quantity = await purchaseUnits.ResolveQuantityAsync(input.ProductVariantId, input.PurchaseUnitId, input.PurchaseQty, input.Quantity, ct);
            slip.Lines.Add(new QuickPurchaseLine
            {
                ProductVariantId = input.ProductVariantId, Quantity = quantity.BaseQty, Amount = input.Amount,
                UnitCost = QuickPurchaseRules.UnitCost(input.Amount, quantity.BaseQty),
                PurchaseUnitId = quantity.Unit?.PurchaseUnitId, PurchaseUnitName = quantity.Unit?.Name, PurchaseUnitFactor = quantity.Unit?.Factor,
                PurchaseQty = quantity.PurchaseQty, ExpiresAt = input.ExpiresAt
            });
        }
        slip.TotalAmount = slip.Lines.Sum(x => x.Amount);
        QuickPurchaseRules.ValidatePayments(slip.TotalAmount, payments, code);
        await EnsureAdvancersAsync(payments, ct);
        foreach (var input in payments)
            slip.Payments.Add(new QuickPurchasePayment
            {
                Source = input.Source, Amount = input.Amount, ShiftId = input.ShiftId, Reference = Trim(input.Reference),
                AdvancerUserId = input.AdvancerUserId, AdvancerName = Trim(input.AdvancerName)
            });
        slip.ReviewThreshold = await settings.GetIntAsync(BusinessSettingKeys.PurchasingQuickPurchaseReviewAmount, ct);
        slip.Status = QuickPurchaseRules.StatusOnCreate(slip.TotalAmount, slip.ReviewThreshold);

        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            db.Add(slip);
            await db.SaveChangesAsync(ct);
            var slipCode = QuickPurchaseRules.Code(slip.Id);
            var label = slip.Place == null ? slipCode : $"{slipCode} ({slip.Place})";
            // Một nơi cộng tồn + giá vốn bình quân: InventoryService.ReceiveStockAsync (sổ tồn nguồn QuickPurchase + dòng phiếu)
            foreach (var line in slip.Lines.OrderBy(x => x.ProductVariantId))
                await inventory.ReceiveStockAsync(new ReceiveInventoryDto
                {
                    ProductVariantID = line.ProductVariantId, WarehouseID = warehouseId, ReceivedProductQuantity = line.Quantity,
                    SourceType = InventorySourceType.QuickPurchase, QuickPurchaseLineId = line.Id, UnitCost = line.UnitCost,
                    Note = Truncate($"Mua nhanh {label}", 255), ExpiresAt = line.ExpiresAt
                });
            for (var i = 0; i < slip.Payments.Count; i++)
            {
                var payment = slip.Payments[i];
                if (payment.Source == QuickPurchasePaymentSource.Drawer)
                    payment.CashMovementId = await drawer.PayOutAsync(new DrawerPayOutRequest(
                        warehouseId, payment.ShiftId!.Value, payment.Amount, code, Truncate($"Mua nhanh {label}", 500), $"qp-{slip.Id}-{i}"), ct);
                else if (payment.Source == QuickPurchasePaymentSource.Advance)
                    db.Add(new ExpenseAdvance
                    {
                        WarehouseId = warehouseId, QuickPurchaseId = slip.Id, QuickPurchasePaymentId = payment.Id, AdvancerUserId = payment.AdvancerUserId,
                        AdvancerName = payment.AdvancerName, Currency = code, Amount = payment.Amount, Status = ExpenseAdvanceStatus.Open,
                        CreatedByUserId = currentUser.UserId, CreatedAt = slip.CreatedAt
                    });
            }
            if (slip.Status == QuickPurchaseStatus.PendingReview)
                outbox.Add(new QuickPurchaseReviewRequested(slip.Id));
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (transaction != null && DbConstraintErrors.IsUniqueViolation(ex))
        {
            // Hai lần gửi cùng khóa chạy song song: bên sau trả phiếu bên trước đã ghi
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            var winner = await FindIdAsync(warehouseId, key, ct) ?? throw new ConflictException("Phiếu đang được ghi, vui lòng thử lại.");
            return SameRequest(await LoadDtoAsync(winner, ct), dto);
        }
        catch (DbUpdateConcurrencyException) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Tồn kho vừa thay đổi, vui lòng thử lại.");
        }
        catch when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw;
        }
        return await LoadDtoAsync(slip.Id, ct);
    }

    public async Task<QuickPurchaseDto> GetAsync(int id, CancellationToken ct = default)
    {
        var warehouseId = await db.Set<QuickPurchase>().Where(x => x.Id == id).Select(x => (int?)x.WarehouseId).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy phiếu mua nhanh.");
        await EnsureCanOperateAsync(warehouseId, ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<PagedResult<QuickPurchaseDto>> QueryAsync(QuickPurchaseQueryDto query, CancellationToken ct = default)
    {
        if (query.From != null && query.To != null && query.From >= query.To)
            throw new BadRequestException("Thời gian bắt đầu phải trước thời gian kết thúc.");
        var q = db.Set<QuickPurchase>().AsNoTracking();
        // Phạm vi trong truy vấn: Admin mọi kho, còn lại chỉ kho mình thao tác được (nhân viên kho / quản lý cửa hàng)
        if (!IsAdmin)
        {
            var operable = (await operators.OperableWarehouseIdsAsync(ct)).ToList();
            q = q.Where(x => operable.Contains(x.WarehouseId));
        }
        if (query.WarehouseId is { } warehouseId)
            q = q.Where(x => x.WarehouseId == warehouseId);
        if (query.Status is { } status)
            q = q.Where(x => x.Status == status);
        if (query.From is { } from)
            q = q.Where(x => x.CreatedAt >= from);
        if (query.To is { } to)
            q = q.Where(x => x.CreatedAt < to);

        var page = Math.Max(query.Page, 1);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var ids = await q.OrderByDescending(x => x.Id).Skip((page - 1) * size).Take(size).Select(x => x.Id).ToListAsync(ct);
        return new PagedResult<QuickPurchaseDto>
        {
            Items = await LoadDtosAsync(ids, ct), CurrentPage = page, PageSize = size, TotalItems = total,
            TotalPages = (int)Math.Ceiling(total / (double)size)
        };
    }

    public async Task<QuickPurchaseDto> ReviewAsync(int id, ReviewQuickPurchaseDto dto, CancellationToken ct = default)
    {
        var note = Trim(dto.Note);
        if (!dto.Approve && note == null)
            throw new BadRequestException("Không duyệt cần ghi lý do.");
        var status = dto.Approve ? QuickPurchaseStatus.Approved : QuickPurchaseStatus.NotApproved;
        var now = Now;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // ⚙️ Quyết định một lần: UPDATE có điều kiện "đang chờ duyệt" → hai Admin bấm cùng lúc, bên sau 409
        var updated = await db.Set<QuickPurchase>().Where(x => x.Id == id && x.Status == QuickPurchaseStatus.PendingReview)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status).SetProperty(x => x.ReviewedByUserId, currentUser.UserId)
                .SetProperty(x => x.ReviewedAt, now).SetProperty(x => x.ReviewNote, note), ct);
        if (updated == 0)
            throw await db.Set<QuickPurchase>().AnyAsync(x => x.Id == id, ct)
                ? new ConflictException("Phiếu này không ở trạng thái chờ duyệt.")
                : new NotFoundException("Không tìm thấy phiếu mua nhanh.");
        outbox.Add(new QuickPurchaseReviewed(id));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await LoadDtoAsync(id, ct);
    }

    private async Task EnsureCanOperateAsync(int warehouseId, CancellationToken ct)
    {
        if (!IsAdmin)
            await operators.EnsureCanOperateAsync(warehouseId, ct);
    }

    // FB20a: người ứng là tài khoản nhân viên (có vai trò nội bộ); tên tự do chỉ Admin ghi (chủ shop / người nhà)
    private async Task EnsureAdvancersAsync(IReadOnlyList<QuickPurchasePaymentInputDto> payments, CancellationToken ct)
    {
        var advances = payments.Where(x => x.Source == QuickPurchasePaymentSource.Advance).ToList();
        if (advances.Any(x => x.AdvancerUserId == null) && !IsAdmin)
            throw new ForbiddenException("Chỉ Admin được ghi người ứng không có tài khoản.");
        var userIds = advances.Where(x => x.AdvancerUserId != null).Select(x => x.AdvancerUserId!.Value).Distinct().ToList();
        if (userIds.Count == 0)
            return;
        var staffRoleNames = PrivilegedRoles.Names.ToList();
        var staffRoleIds = db.Set<Role>().Where(r => staffRoleNames.Contains(r.RoleName)).Select(r => r.Id);
        var staff = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && (staffRoleIds.Contains(u.RoleID) || db.Set<UserRole>().Any(r => r.UserId == u.Id && staffRoleIds.Contains(r.RoleId))))
            .CountAsync(ct);
        if (staff != userIds.Count)
            throw new BadRequestException("Người ứng phải là tài khoản nhân viên của shop.");
    }

    private static QuickPurchaseDto SameRequest(QuickPurchaseDto existing, CreateQuickPurchaseDto dto)
    {
        var sameLines = existing.Lines.OrderBy(x => x.ProductVariantId).Select(x => (x.ProductVariantId, x.Amount))
            .SequenceEqual((dto.Lines ?? []).OrderBy(x => x.ProductVariantId).Select(x => (x.ProductVariantId, x.Amount)));
        var samePayments = existing.Payments.Select(x => (x.Source, x.Amount)).SequenceEqual((dto.Payments ?? []).Select(x => (x.Source, x.Amount)));
        return sameLines && samePayments ? existing : throw new ConflictException("Khóa idempotency đã dùng cho một phiếu khác.");
    }

    private Task<int?> FindIdAsync(int warehouseId, string key, CancellationToken ct) =>
        db.Set<QuickPurchase>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && x.IdempotencyKey == key).Select(x => (int?)x.Id).SingleOrDefaultAsync(ct);

    private async Task<QuickPurchaseDto> LoadDtoAsync(int id, CancellationToken ct) => (await LoadDtosAsync([id], ct)).Single();

    // Một chỗ map phiếu → DTO
    private async Task<List<QuickPurchaseDto>> LoadDtosAsync(List<int> ids, CancellationToken ct)
    {
        var slips = await db.Set<QuickPurchase>().AsNoTracking().Include(x => x.Lines).Include(x => x.Payments).Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var variantIds = slips.SelectMany(x => x.Lines).Select(x => x.ProductVariantId).Distinct().ToList();
        var skus = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.SKU, ct);
        var advances = await db.Set<ExpenseAdvance>().AsNoTracking().Where(x => ids.Contains(x.QuickPurchaseId))
            .ToDictionaryAsync(x => x.QuickPurchasePaymentId, x => x.Id, ct);
        return slips.OrderByDescending(x => x.Id).Select(x => new QuickPurchaseDto
        {
            QuickPurchaseId = x.Id, Code = QuickPurchaseRules.Code(x.Id), WarehouseId = x.WarehouseId, Place = x.Place, Note = x.Note,
            Currency = x.Currency, TotalAmount = x.TotalAmount, Status = x.Status, ReviewThreshold = x.ReviewThreshold,
            CreatedByUserId = x.CreatedByUserId, CreatedAt = x.CreatedAt, ReviewedByUserId = x.ReviewedByUserId, ReviewedAt = x.ReviewedAt,
            ReviewNote = x.ReviewNote,
            Lines = x.Lines.OrderBy(l => l.Id).Select(l => new QuickPurchaseLineDto
            {
                LineId = l.Id, ProductVariantId = l.ProductVariantId, Sku = skus.GetValueOrDefault(l.ProductVariantId, ""), Quantity = l.Quantity,
                PurchaseUnitId = l.PurchaseUnitId, PurchaseUnitName = l.PurchaseUnitName, PurchaseUnitFactor = l.PurchaseUnitFactor,
                PurchaseQty = l.PurchaseQty, Amount = l.Amount, UnitCost = l.UnitCost
            }).ToList(),
            Payments = x.Payments.OrderBy(p => p.Id).Select(p => new QuickPurchasePaymentDto
            {
                PaymentId = p.Id, Source = p.Source, Amount = p.Amount, ShiftId = p.ShiftId, CashMovementId = p.CashMovementId,
                Reference = p.Reference, AdvancerUserId = p.AdvancerUserId, AdvancerName = p.AdvancerName,
                ExpenseAdvanceId = advances.TryGetValue(p.Id, out var advanceId) ? advanceId : null
            }).ToList()
        }).ToList();
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

// Người lập: Admin, nhân viên kho được gán kho, quản lý cửa hàng bán từ kho đó (IStockOperators); Admin duyệt phiếu vượt hạn mức
[ApiController]
public class QuickPurchaseController(IQuickPurchaseService service) : ControllerBase
{
    [Authorize(Roles = "Admin,Warehouse,StoreManager")]
    [HttpPost("api/warehouses/{warehouseId:int}/quick-purchases")]
    [ProducesResponseType<QuickPurchaseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(int warehouseId, CreateQuickPurchaseDto dto, CancellationToken ct) =>
        Ok(await service.CreateAsync(warehouseId, dto, ct));

    [Authorize(Roles = "Admin,Warehouse,StoreManager")]
    [HttpGet("api/quick-purchases")]
    [ProducesResponseType<PagedResult<QuickPurchaseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] QuickPurchaseQueryDto query, CancellationToken ct) => Ok(await service.QueryAsync(query, ct));

    [Authorize(Roles = "Admin,Warehouse,StoreManager")]
    [HttpGet("api/quick-purchases/{id:int}")]
    [ProducesResponseType<QuickPurchaseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await service.GetAsync(id, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/quick-purchases/{id:int}/review")]
    [ProducesResponseType<QuickPurchaseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Review(int id, ReviewQuickPurchaseDto dto, CancellationToken ct) => Ok(await service.ReviewAsync(id, dto, ct));
}

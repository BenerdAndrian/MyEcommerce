using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public interface IExpenseAdvanceService
{
    Task<PagedResult<ExpenseAdvanceDto>> QueryAsync(ExpenseAdvanceQueryDto query, CancellationToken ct = default);
    // Khoản người đang đăng nhập đã ứng (được shop nợ)
    Task<List<ExpenseAdvanceDto>> MineAsync(CancellationToken ct = default);
    Task<ExpenseAdvanceDto> GetAsync(int id, CancellationToken ct = default);
    // FB20b: một lần hoàn — két ca (quản lý cửa hàng, PayOut liên kết) hoặc chuyển khoản (Admin, mã giao dịch)
    Task<ExpenseAdvanceDto> ReimburseAsync(int id, ReimburseExpenseAdvanceDto dto, CancellationToken ct = default);
    // FB20c: Admin chuyển toàn bộ phần còn nợ thành vốn chủ góp (lý do)
    Task<ExpenseAdvanceDto> ConvertToCapitalAsync(int id, ExpenseAdvanceDecisionDto dto, CancellationToken ct = default);
    // Admin đảo một dòng ghi sai (lý do); tiền két đã chi không tự hoàn lại — quản lý ghi PayIn nếu tiền thật được trả lại két
    Task<ExpenseAdvanceDto> ReverseAsync(int id, int entryId, ExpenseAdvanceDecisionDto dto, CancellationToken ct = default);
    Task<PurchaseFundingReportDto> FundingReportAsync(DateTime from, DateTime to, int? warehouseId, CancellationToken ct = default);
    // Worker: khoản quá hạn chưa nhắc trong N ngày → sự kiện theo kho → số khoản được nhắc
    Task<int> SendOverdueRemindersAsync(CancellationToken ct = default);
}

public sealed class ExpenseAdvanceService(
    StoreDbContext db,
    IStockOperators operators,
    IStoreCashDrawer drawer,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    ICurrentUserService currentUser,
    TimeProvider time) : IExpenseAdvanceService
{
    private bool IsAdmin => currentUser.IsInRole("Admin");
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<ExpenseAdvanceDto>> QueryAsync(ExpenseAdvanceQueryDto query, CancellationToken ct = default)
    {
        var days = await ReminderDaysAsync(ct);
        var now = Now;
        var q = db.Set<ExpenseAdvance>().AsNoTracking();
        // Phạm vi trong truy vấn: Admin mọi kho, còn lại kho mình thao tác (nhân viên kho / quản lý cửa hàng)
        if (!IsAdmin)
        {
            var operable = (await operators.OperableWarehouseIdsAsync(ct)).ToList();
            q = q.Where(x => operable.Contains(x.WarehouseId));
        }
        if (query.WarehouseId is { } warehouseId)
            q = q.Where(x => x.WarehouseId == warehouseId);
        if (query.AdvancerUserId is { } advancer)
            q = q.Where(x => x.AdvancerUserId == advancer);
        if (query.Status is { } status)
            q = q.Where(x => x.Status == status);
        if (query.OutstandingOnly || query.OverdueOnly)
            q = q.Where(x => x.Status == ExpenseAdvanceStatus.Open || x.Status == ExpenseAdvanceStatus.PartiallyReimbursed);   // còn nợ (Compute)
        if (query.OverdueOnly)
        {
            var cutoff = days > 0 ? now.AddDays(-days) : DateTime.MinValue;
            q = q.Where(x => days > 0 && x.CreatedAt <= cutoff);
        }

        var page = Math.Max(query.Page, 1);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var ids = await q.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size).Select(x => x.Id).ToListAsync(ct);
        return new PagedResult<ExpenseAdvanceDto>
        {
            Items = await LoadDtosAsync(ids, days, ct), CurrentPage = page, PageSize = size, TotalItems = total,
            TotalPages = (int)Math.Ceiling(total / (double)size)
        };
    }

    public async Task<List<ExpenseAdvanceDto>> MineAsync(CancellationToken ct = default)
    {
        var ids = await db.Set<ExpenseAdvance>().AsNoTracking().Where(x => x.AdvancerUserId == currentUser.UserId)
            .OrderByDescending(x => x.Id).Take(200).Select(x => x.Id).ToListAsync(ct);
        return await LoadDtosAsync(ids, await ReminderDaysAsync(ct), ct);
    }

    public async Task<ExpenseAdvanceDto> GetAsync(int id, CancellationToken ct = default)
    {
        var row = await db.Set<ExpenseAdvance>().AsNoTracking().Where(x => x.Id == id).Select(x => new { x.WarehouseId, x.AdvancerUserId }).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy khoản ứng.");
        // Người ứng xem được khoản của mình
        if (row.AdvancerUserId != currentUser.UserId)
            await EnsureCanOperateAsync(row.WarehouseId, ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<ExpenseAdvanceDto> ReimburseAsync(int id, ReimburseExpenseAdvanceDto dto, CancellationToken ct = default)
    {
        var key = RequireKey(dto.IdempotencyKey);
        var advance = await LoadTrackedAsync(id, ct);
        if (advance.Entries.FirstOrDefault(x => x.IdempotencyKey == key) is { } done)
            return Same(done, ExpenseAdvanceEntryKind.Reimbursement, dto.Amount) ? await LoadDtoAsync(id, ct) : throw KeyReused();
        if (!Enum.IsDefined(dto.Method))
            throw new BadRequestException("Cách hoàn không hợp lệ.");
        // Bốn mắt: người ứng không tự hoàn cho mình (trừ Admin)
        if (advance.AdvancerUserId == currentUser.UserId && !IsAdmin)
            throw new ForbiddenException("Không tự hoàn ứng cho chính mình: nhờ quản lý khác hoặc Admin.");
        if (dto.Method == ExpenseAdvanceReimbursementMethod.Transfer)
        {
            if (!IsAdmin)
                throw new ForbiddenException("Hoàn ứng bằng chuyển khoản do Admin ghi.");
            if (string.IsNullOrWhiteSpace(dto.Reference) || dto.ShiftId != null)
                throw new BadRequestException("Chuyển khoản cần mã giao dịch, không ghi ca.");
        }
        else if (dto.ShiftId == null || !string.IsNullOrWhiteSpace(dto.Reference))
            throw new BadRequestException("Hoàn từ két cần ca đang mở (shiftId), không ghi mã giao dịch.");
        else if (!IsAdmin)
            await operators.EnsureCanOperateAsync(advance.WarehouseId, ct);
        ExpenseAdvanceRules.EnsureReimbursable(dto.Amount, ExpenseAdvanceRules.Compute(advance.Amount, advance.Entries).Outstanding, advance.Currency);

        var entry = NewEntry(ExpenseAdvanceEntryKind.Reimbursement, dto.Amount, key, Trim(dto.Note));
        (entry.Method, entry.ShiftId, entry.Reference) = (dto.Method, dto.ShiftId, Trim(dto.Reference));
        return await AppendAsync(advance, entry, async () =>
        {
            if (dto.Method == ExpenseAdvanceReimbursementMethod.Drawer)
                entry.CashMovementId = await drawer.PayOutAsync(new DrawerPayOutRequest(advance.WarehouseId, dto.ShiftId!.Value, dto.Amount, advance.Currency,
                    $"Hoàn ứng #{advance.Id} ({AdvancerLabel(advance)}) phiếu {QuickPurchaseRules.Code(advance.QuickPurchaseId)}", $"ea-{advance.Id}-{advance.Version}"), ct);
        }, ct);
    }

    public async Task<ExpenseAdvanceDto> ConvertToCapitalAsync(int id, ExpenseAdvanceDecisionDto dto, CancellationToken ct = default)
    {
        var key = RequireKey(dto.IdempotencyKey);
        var reason = RequireReason(dto.Reason);
        var advance = await LoadTrackedAsync(id, ct);
        if (advance.Entries.FirstOrDefault(x => x.IdempotencyKey == key) is { } done)
            return done.Kind == ExpenseAdvanceEntryKind.CapitalConversion ? await LoadDtoAsync(id, ct) : throw KeyReused();
        var outstanding = ExpenseAdvanceRules.Compute(advance.Amount, advance.Entries).Outstanding;
        if (outstanding <= 0)
            throw new ConflictException("Khoản ứng không còn nợ để chuyển thành vốn góp.");
        return await AppendAsync(advance, NewEntry(ExpenseAdvanceEntryKind.CapitalConversion, outstanding, key, reason), null, ct);
    }

    public async Task<ExpenseAdvanceDto> ReverseAsync(int id, int entryId, ExpenseAdvanceDecisionDto dto, CancellationToken ct = default)
    {
        var key = RequireKey(dto.IdempotencyKey);
        var reason = RequireReason(dto.Reason);
        var advance = await LoadTrackedAsync(id, ct);
        if (advance.Entries.FirstOrDefault(x => x.IdempotencyKey == key) is { } done)
            return done.Kind == ExpenseAdvanceEntryKind.Reversal && done.ReversesEntryId == entryId ? await LoadDtoAsync(id, ct) : throw KeyReused();
        var target = advance.Entries.FirstOrDefault(x => x.Id == entryId) ?? throw new NotFoundException("Không tìm thấy dòng sổ của khoản ứng này.");
        if (target.Kind == ExpenseAdvanceEntryKind.Reversal)
            throw new BadRequestException("Không đảo một dòng đảo.");
        if (advance.Entries.Any(x => x.ReversesEntryId == entryId))
            throw new ConflictException("Dòng này đã được đảo.");
        var reversal = NewEntry(ExpenseAdvanceEntryKind.Reversal, target.Amount, key, reason);
        reversal.ReversesEntryId = entryId;
        return await AppendAsync(advance, reversal, null, ct);
    }

    public async Task<PurchaseFundingReportDto> FundingReportAsync(DateTime from, DateTime to, int? warehouseId, CancellationToken ct = default)
    {
        if (from >= to)
            throw new BadRequestException("Thời gian bắt đầu phải trước thời gian kết thúc.");
        var slips = db.Set<QuickPurchase>().AsNoTracking().Where(x => x.CreatedAt >= from && x.CreatedAt < to && (warehouseId == null || x.WarehouseId == warehouseId));
        // Cộng tiền trong bộ nhớ (SQLite không cộng decimal trên server; số phiếu một kỳ nhỏ)
        var slipRows = await slips.Select(x => new { x.Id, x.TotalAmount, x.Currency }).ToListAsync(ct);
        var payments = await slips.SelectMany(x => x.Payments).Select(x => new { Key = x.Source, Sum = x.Amount }).ToListAsync(ct);
        var slipIds = slipRows.Select(x => x.Id).ToList();
        var advances = await db.Set<ExpenseAdvance>().AsNoTracking().Include(x => x.Entries).Where(x => slipIds.Contains(x.QuickPurchaseId)).ToListAsync(ct);
        var reimbursed = advances.SelectMany(a =>
        {
            var reversed = a.Entries.Where(e => e.ReversesEntryId != null).Select(e => e.ReversesEntryId!.Value).ToHashSet();
            return a.Entries.Where(e => e.Kind == ExpenseAdvanceEntryKind.Reimbursement && !reversed.Contains(e.Id));
        }).ToList();
        decimal Paid(QuickPurchasePaymentSource source) => payments.Where(x => x.Key == source).Sum(x => x.Sum);
        var balances = advances.Select(a => ExpenseAdvanceRules.Compute(a.Amount, a.Entries)).ToList();
        return new PurchaseFundingReportDto
        {
            From = from, To = to, WarehouseId = warehouseId, Currency = CurrencyPrecision.Normalize(slipRows.FirstOrDefault()?.Currency ?? "VND"),
            SlipCount = slipRows.Count, TotalSpent = slipRows.Sum(x => x.TotalAmount),
            FromDrawer = Paid(QuickPurchasePaymentSource.Drawer), ByTransfer = Paid(QuickPurchasePaymentSource.Transfer), Advanced = Paid(QuickPurchasePaymentSource.Advance),
            AdvanceReimbursedFromDrawer = reimbursed.Where(x => x.Method == ExpenseAdvanceReimbursementMethod.Drawer).Sum(x => x.Amount),
            AdvanceReimbursedByTransfer = reimbursed.Where(x => x.Method == ExpenseAdvanceReimbursementMethod.Transfer).Sum(x => x.Amount),
            AdvanceConvertedToCapital = balances.Sum(x => x.Capital),
            AdvanceOutstanding = balances.Sum(x => x.Outstanding)
        };
    }

    public async Task<int> SendOverdueRemindersAsync(CancellationToken ct = default)
    {
        var days = await ReminderDaysAsync(ct);
        if (days <= 0)
            return 0;
        var now = Now;
        var cutoff = now.AddDays(-days);
        var due = await db.Set<ExpenseAdvance>().AsNoTracking()
            .Where(x => (x.Status == ExpenseAdvanceStatus.Open || x.Status == ExpenseAdvanceStatus.PartiallyReimbursed) && x.CreatedAt <= cutoff && (x.LastRemindedAt == null || x.LastRemindedAt <= cutoff))
            .Select(x => new { x.Id, x.WarehouseId }).Take(500).ToListAsync(ct);
        if (due.Count == 0)
            return 0;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var ids = due.Select(x => x.Id).ToList();
        // ⚙️ Đánh dấu bằng UPDATE trực tiếp (không đụng Version): không tranh với lần hoàn ứng đang chạy
        await db.Set<ExpenseAdvance>().Where(x => ids.Contains(x.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastRemindedAt, now), ct);
        foreach (var group in due.GroupBy(x => x.WarehouseId))
            outbox.Add(new ExpenseAdvancesOverdue(group.Key, group.Select(x => x.Id).ToList()));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return due.Count;
    }

    // ⚙️ Một chỗ ghi dòng sổ: tính lại số dư từ sổ, tăng Version (khóa lạc quan) trong một transaction; hai lần ghi cùng lúc → 409,
    // cùng khóa idempotency song song → trả kết quả bên thắng
    private async Task<ExpenseAdvanceDto> AppendAsync(ExpenseAdvance advance, ExpenseAdvanceEntry entry, Func<Task>? sideEffect, CancellationToken ct)
    {
        advance.Entries.Add(entry);
        var balance = ExpenseAdvanceRules.Compute(advance.Amount, advance.Entries);
        (advance.ReimbursedAmount, advance.CapitalAmount, advance.Status) = (balance.Reimbursed, balance.Capital, balance.Status);
        advance.Version++;
        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            await db.SaveChangesAsync(ct);
            if (sideEffect != null)
                await sideEffect();
            outbox.Add(new ExpenseAdvanceEntryRecorded(advance.Id, entry.Id));
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            if (ex is DbUpdateConcurrencyException)
                throw new ConflictException("Khoản ứng vừa được cập nhật, vui lòng tải lại.");
            if (ex is DbUpdateException update && DbConstraintErrors.IsUniqueViolation(update) &&
                await db.Set<ExpenseAdvanceEntry>().AnyAsync(x => x.ExpenseAdvanceId == advance.Id && x.IdempotencyKey == entry.IdempotencyKey, ct))
                return await LoadDtoAsync(advance.Id, ct);
            throw;
        }
        return await LoadDtoAsync(advance.Id, ct);
    }

    private ExpenseAdvanceEntry NewEntry(ExpenseAdvanceEntryKind kind, decimal amount, string key, string? note) => new()
    {
        Kind = kind, Amount = amount, IdempotencyKey = key, Note = note, CreatedByUserId = currentUser.UserId, CreatedAt = Now
    };

    private async Task<ExpenseAdvance> LoadTrackedAsync(int id, CancellationToken ct) =>
        await db.Set<ExpenseAdvance>().Include(x => x.Entries).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy khoản ứng.");

    private async Task EnsureCanOperateAsync(int warehouseId, CancellationToken ct)
    {
        if (!IsAdmin)
            await operators.EnsureCanOperateAsync(warehouseId, ct);
    }

    private async Task<int> ReminderDaysAsync(CancellationToken ct) => await settings.GetIntAsync(BusinessSettingKeys.PurchasingAdvanceReminderDays, ct);

    private static bool Same(ExpenseAdvanceEntry entry, ExpenseAdvanceEntryKind kind, decimal amount) => entry.Kind == kind && entry.Amount == amount;
    private static ConflictException KeyReused() => new("Khóa idempotency đã dùng cho một dòng khác.");

    private static string RequireKey(string? key)
    {
        var trimmed = key?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > QuickPurchaseRules.MaxKeyLength
            ? throw new BadRequestException($"Khóa idempotency là bắt buộc (tối đa {QuickPurchaseRules.MaxKeyLength} ký tự).")
            : trimmed;
    }

    private static string RequireReason(string? reason) =>
        Trim(reason) is { } trimmed && trimmed.Length <= QuickPurchaseRules.MaxNoteLength ? trimmed : throw new BadRequestException("Cần ghi lý do (tối đa 500 ký tự).");

    private static string AdvancerLabel(ExpenseAdvance x) => x.AdvancerName ?? $"nhân viên #{x.AdvancerUserId}";
    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<ExpenseAdvanceDto> LoadDtoAsync(int id, CancellationToken ct) => (await LoadDtosAsync([id], await ReminderDaysAsync(ct), ct)).Single();

    // Một chỗ map khoản ứng → DTO (số dư tính từ sổ, cùng luật với lúc ghi)
    private async Task<List<ExpenseAdvanceDto>> LoadDtosAsync(List<int> ids, int reminderDays, CancellationToken ct)
    {
        var now = Now;
        var advances = await db.Set<ExpenseAdvance>().AsNoTracking().Include(x => x.Entries).Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        return ids.Select(id => advances.Single(x => x.Id == id)).Select(x =>
        {
            var balance = ExpenseAdvanceRules.Compute(x.Amount, x.Entries);
            var reversed = x.Entries.Where(e => e.ReversesEntryId != null).Select(e => e.ReversesEntryId!.Value).ToHashSet();
            return new ExpenseAdvanceDto
            {
                ExpenseAdvanceId = x.Id, WarehouseId = x.WarehouseId, QuickPurchaseId = x.QuickPurchaseId, QuickPurchaseCode = QuickPurchaseRules.Code(x.QuickPurchaseId),
                AdvancerUserId = x.AdvancerUserId, AdvancerName = x.AdvancerName, Currency = x.Currency, Amount = x.Amount,
                ReimbursedAmount = balance.Reimbursed, CapitalAmount = balance.Capital, OutstandingAmount = balance.Outstanding, Status = balance.Status,
                AgeDays = (int)(now - x.CreatedAt).TotalDays, Overdue = ExpenseAdvanceRules.IsOverdue(x.CreatedAt, balance.Outstanding, reminderDays, now),
                CreatedAt = x.CreatedAt,
                Entries = x.Entries.OrderBy(e => e.Id).Select(e => new ExpenseAdvanceEntryDto
                {
                    EntryId = e.Id, Kind = e.Kind, Amount = e.Amount, Method = e.Method, ShiftId = e.ShiftId, CashMovementId = e.CashMovementId,
                    Reference = e.Reference, Note = e.Note, ReversesEntryId = e.ReversesEntryId, Reversed = reversed.Contains(e.Id),
                    CreatedByUserId = e.CreatedByUserId, CreatedAt = e.CreatedAt
                }).ToList()
            };
        }).ToList();
    }
}

public sealed class ExpenseAdvanceReminderWorker(IServiceScopeFactory scopes, ILogger<ExpenseAdvanceReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var count = await scope.ServiceProvider.GetRequiredService<IExpenseAdvanceService>().SendOverdueRemindersAsync(stoppingToken);
                if (count > 0)
                    logger.LogInformation("Khoản ứng quá hạn: nhắc {Count} khoản.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Nhắc khoản ứng quá hạn thất bại.");
            }
        }
    }
}

// Người ứng nhận thông báo khi được hoàn / chuyển vốn góp / dòng bị đảo; Admin + người thao tác kho nhận nhắc khoản quá hạn
public sealed class ExpenseAdvanceNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, IStockOperators operators, StoreDbContext db)
    : IDomainEventHandler<ExpenseAdvanceEntryRecorded>, IDomainEventHandler<ExpenseAdvancesOverdue>
{
    private const string Rule = nameof(ExpenseAdvanceNotificationRule);

    public async Task HandleAsync(ExpenseAdvanceEntryRecorded e, CancellationToken cancellationToken)
    {
        var row = await (from entry in db.Set<ExpenseAdvanceEntry>().AsNoTracking()
                         join advance in db.Set<ExpenseAdvance>() on entry.ExpenseAdvanceId equals advance.Id
                         where entry.Id == e.EntryId
                         select new { entry.Kind, entry.Amount, entry.Note, advance.AdvancerUserId, advance.Currency, advance.QuickPurchaseId }).SingleOrDefaultAsync(cancellationToken);
        if (row?.AdvancerUserId is not { } advancer)
            return;
        var money = AfterSaleNotification.Money(row.Amount, row.Currency);
        var code = QuickPurchaseRules.Code(row.QuickPurchaseId);
        var (title, body) = row.Kind switch
        {
            ExpenseAdvanceEntryKind.Reimbursement => ("Đã hoàn tiền ứng", $"Shop đã hoàn {money} tiền bạn ứng cho phiếu {code}."),
            ExpenseAdvanceEntryKind.CapitalConversion => ("Tiền ứng chuyển thành vốn góp", $"{money} tiền ứng cho phiếu {code} được ghi là vốn góp: {row.Note}"),
            _ => ("Một dòng hoàn ứng bị đảo", $"Dòng {money} của khoản ứng phiếu {code} bị đảo: {row.Note}")
        };
        await publisher.PublishAsync(new NotificationRequest(OrderNotification.Key(e, Rule, "advancer"), NotificationTypes.ExpenseAdvanceUpdated, title, body,
            [advancer], Data(e.ExpenseAdvanceId)), cancellationToken);
    }

    public async Task HandleAsync(ExpenseAdvancesOverdue e, CancellationToken cancellationToken)
    {
        var rows = await db.Set<ExpenseAdvance>().AsNoTracking().Where(x => e.ExpenseAdvanceIds.Contains(x.Id))
            .Select(x => new { x.Currency, x.Amount, x.ReimbursedAmount, x.CapitalAmount }).ToListAsync(cancellationToken);
        var open = rows.Select(x => new { x.Currency, Outstanding = x.Amount - x.ReimbursedAmount - x.CapitalAmount }).Where(x => x.Outstanding > 0).ToList();
        if (open.Count == 0)
            return;
        var name = await db.Set<Warehouse>().Where(x => x.Id == e.WarehouseId).Select(x => x.WarehouseName).SingleOrDefaultAsync(cancellationToken);
        var users = (await recipients.AdminsAsync(cancellationToken)).Union(await operators.UserIdsAsync([e.WarehouseId], cancellationToken)).ToList();
        await publisher.PublishAsync(new NotificationRequest(OrderNotification.Key(e, Rule, "overdue"), NotificationTypes.ExpenseAdvanceOverdue,
            "Khoản ứng quá hạn chưa hoàn",
            $"{name}: {open.Count} khoản ứng chưa hoàn, còn nợ {AfterSaleNotification.Money(open.Sum(x => x.Outstanding), open[0].Currency)}.",
            users, new { entityType = "warehouse", entityId = e.WarehouseId, link = $"/expense-advances?warehouseId={e.WarehouseId}&overdueOnly=true" }), cancellationToken);
    }

    private static object Data(int id) => new { entityType = "expenseAdvance", entityId = id, link = $"/expense-advances/{id}" };
}

[ApiController]
public class ExpenseAdvanceController(IExpenseAdvanceService service) : ControllerBase
{
    [Authorize(Roles = "Admin,Warehouse,StoreManager")]
    [HttpGet("api/expense-advances")]
    [ProducesResponseType<PagedResult<ExpenseAdvanceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] ExpenseAdvanceQueryDto query, CancellationToken ct) => Ok(await service.QueryAsync(query, ct));

    [Authorize]
    [HttpGet("api/expense-advances/mine")]
    [ProducesResponseType<List<ExpenseAdvanceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await service.MineAsync(ct));

    [Authorize]
    [HttpGet("api/expense-advances/{id:int}")]
    [ProducesResponseType<ExpenseAdvanceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await service.GetAsync(id, ct));

    // Két: quản lý cửa hàng của kho; chuyển khoản: Admin (kiểm trong service)
    [Authorize(Roles = "Admin,StoreManager")]
    [HttpPost("api/expense-advances/{id:int}/reimbursements")]
    [ProducesResponseType<ExpenseAdvanceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reimburse(int id, ReimburseExpenseAdvanceDto dto, CancellationToken ct) => Ok(await service.ReimburseAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/expense-advances/{id:int}/convert-to-capital")]
    [ProducesResponseType<ExpenseAdvanceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConvertToCapital(int id, ExpenseAdvanceDecisionDto dto, CancellationToken ct) => Ok(await service.ConvertToCapitalAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/expense-advances/{id:int}/entries/{entryId:int}/reverse")]
    [ProducesResponseType<ExpenseAdvanceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reverse(int id, int entryId, ExpenseAdvanceDecisionDto dto, CancellationToken ct) => Ok(await service.ReverseAsync(id, entryId, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/reports/purchase-funding")]
    [ProducesResponseType<PurchaseFundingReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Funding([FromQuery] DateTime from, [FromQuery] DateTime to, [FromQuery] int? warehouseId, CancellationToken ct) =>
        Ok(await service.FundingReportAsync(from, to, warehouseId, ct));
}

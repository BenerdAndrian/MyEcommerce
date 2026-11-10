using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public interface IStockProductionService
{
    Task<List<ProductionRecipeDto>> GetRecipesAsync(CancellationToken ct = default);
    Task<ProductionRecipeDto> GetRecipeAsync(int outputVariantId, CancellationToken ct = default);
    // Admin: tạo / thay công thức mẻ (version → 409; chặn vòng lặp nhiều cấp)
    Task<ProductionRecipeDto> SetRecipeAsync(int outputVariantId, ProductionRecipeUpsertDto dto, CancellationToken ct = default);
    // Admin / người thao tác kho: nấu mẻ — trừ nguyên liệu (phần còn trống), cộng thành phẩm, giá vốn theo nguyên liệu đã dùng
    Task<StockProductionDto> ProduceAsync(int warehouseId, ProduceDto dto, CancellationToken ct = default);
    // SX7: đảo một lần khi thành phẩm còn đủ (trừ thành phẩm, cộng lại nguyên liệu theo giá đã xuất)
    Task<StockProductionDto> ReverseAsync(int productionId, ReverseProductionDto dto, CancellationToken ct = default);
    Task<StockProductionDto> GetAsync(int productionId, CancellationToken ct = default);
    Task<List<StockProductionDto>> ListAsync(int warehouseId, DateTime? from, DateTime? to, CancellationToken ct = default);
}

public sealed class StockProductionService(
    StoreDbContext db,
    IInventoryService inventory,
    IStockOperators operators,
    ICurrentUserService currentUser,
    TimeProvider time) : IStockProductionService
{
    private bool IsAdmin => currentUser.IsInRole("Admin");
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<List<ProductionRecipeDto>> GetRecipesAsync(CancellationToken ct = default)
    {
        var ids = await db.Set<ProductionRecipe>().AsNoTracking().Select(x => x.OutputVariantId).ToListAsync(ct);
        return await LoadRecipesAsync(ids, ct);
    }

    public async Task<ProductionRecipeDto> GetRecipeAsync(int outputVariantId, CancellationToken ct = default) =>
        (await LoadRecipesAsync([outputVariantId], ct)).SingleOrDefault() ?? throw new NotFoundException("Hàng này chưa có công thức mẻ.");

    public async Task<ProductionRecipeDto> SetRecipeAsync(int outputVariantId, ProductionRecipeUpsertDto dto, CancellationToken ct = default)
    {
        var lines = (dto.Lines ?? []).Select(x => (x.InputVariantId, x.Quantity)).ToList();
        if (ProductionRules.ValidateRecipe(outputVariantId, dto.BatchYield, lines) is { } error)
            throw new BadRequestException(error);
        var variantIds = lines.Select(x => x.InputVariantId).Append(outputVariantId).ToList();
        var stocked = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id))
            .Select(x => new { x.Id, x.SKU, Stocked = x.Product.StockTracking == ProductStockTracking.Stocked }).ToListAsync(ct);
        if (stocked.Count != variantIds.Count)
            throw new NotFoundException("Có hàng (variant) không tồn tại.");
        if (stocked.FirstOrDefault(x => !x.Stocked) is { } noStock)
            throw new BadRequestException($"{noStock.SKU}: thành phẩm và nguyên liệu của mẻ phải là hàng có tồn riêng.");
        var graph = (await db.Set<ProductionRecipeLine>().AsNoTracking().Where(x => x.OutputVariantId != outputVariantId)
                .Select(x => new { x.OutputVariantId, x.InputVariantId }).ToListAsync(ct))
            .GroupBy(x => x.OutputVariantId).ToDictionary(g => g.Key, g => (IReadOnlyCollection<int>)g.Select(x => x.InputVariantId).ToList());
        if (ProductionRules.CreatesCycle(outputVariantId, lines.Select(x => x.InputVariantId), graph))
            throw new BadRequestException("Công thức tạo vòng lặp (nguyên liệu lại cần chính thành phẩm này).");

        var recipe = await db.Set<ProductionRecipe>().Include(x => x.Lines).SingleOrDefaultAsync(x => x.OutputVariantId == outputVariantId, ct);
        if (recipe == null)
        {
            if (dto.Version != null)
                throw new ConflictException("Công thức mẻ chưa có, tải lại trước khi sửa.");
            db.Add(recipe = new ProductionRecipe { OutputVariantId = outputVariantId });
        }
        else if (dto.Version != recipe.Version)
            throw new ConflictException("Công thức mẻ vừa được người khác sửa, vui lòng tải lại.");
        db.RemoveRange(recipe.Lines);
        recipe.Lines = lines.Select(x => new ProductionRecipeLine { OutputVariantId = outputVariantId, InputVariantId = x.InputVariantId, Quantity = x.Quantity }).ToList();
        (recipe.BatchYield, recipe.UpdatedByUserId, recipe.UpdatedAt) = (dto.BatchYield, currentUser.UserId, Now);
        recipe.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || DbConstraintErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("Công thức mẻ vừa được người khác sửa, vui lòng tải lại.");
        }
        return await GetRecipeAsync(outputVariantId, ct);
    }

    public async Task<StockProductionDto> ProduceAsync(int warehouseId, ProduceDto dto, CancellationToken ct = default)
    {
        await EnsureCanOperateAsync(warehouseId, ct);
        var key = dto.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > ProductionRules.MaxKeyLength)
            throw new BadRequestException($"Khóa idempotency là bắt buộc (tối đa {ProductionRules.MaxKeyLength} ký tự).");
        if (await FindIdAsync(warehouseId, key, ct) is { } existingId)
            return SameRequest(await LoadAsync(existingId, ct), dto);
        if (!await db.Set<Warehouse>().AnyAsync(x => x.Id == warehouseId && x.IsActive, ct))
            throw new BadRequestException("Kho không tồn tại hoặc đã tắt.");
        var recipe = await db.Set<ProductionRecipe>().AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.OutputVariantId == dto.OutputVariantId, ct)
            ?? throw new BadRequestException("Hàng này chưa có công thức mẻ.");
        var plan = ProductionRules.Plan(recipe.BatchYield, recipe.Lines.Select(x => (x.InputVariantId, x.Quantity)).ToList(), dto.Batches,
            dto.ActualYield, dto.ActualInputs?.Select(x => (x.InputVariantId, x.Quantity)).ToList());
        var note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();
        var sku = await db.Set<ProductVariants>().Where(x => x.Id == dto.OutputVariantId).Select(x => x.SKU).SingleAsync(ct);

        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var slip = new StockProduction
            {
                WarehouseId = warehouseId, OutputVariantId = dto.OutputVariantId, Batches = dto.Batches, PlannedYield = plan.PlannedYield,
                RecipeVersion = recipe.Version, ActualYield = plan.ActualYield, Note = note, IdempotencyKey = key,
                CreatedByUserId = currentUser.UserId, CreatedAt = Now
            };
            db.Add(slip);
            await db.SaveChangesAsync(ct);
            var reason = $"Nấu mẻ #{slip.Id}: {dto.Batches} mẻ {sku}";
            // ⚙️ Xuất theo thứ tự Id (cùng thứ tự khóa dòng tồn với bán hàng / hủy hàng)
            foreach (var line in plan.Lines)
            {
                var unitCost = line.Actual > 0 ? await inventory.ProductionConsumeAsync(line.InputVariantId, warehouseId, line.Actual, slip.Id, reason) : null;
                slip.Lines.Add(new StockProductionLine { InputVariantId = line.InputVariantId, PlannedQuantity = line.Planned, ActualQuantity = line.Actual, UnitCost = unitCost });
            }
            (slip.InputCost, slip.UnitCost) = ProductionRules.Cost(slip.Lines.Select(x => (x.ActualQuantity, x.UnitCost)).ToList(), plan.ActualYield);
            await inventory.ProductionOutputAsync(dto.OutputVariantId, warehouseId, plan.ActualYield, slip.UnitCost, slip.Id, reason);
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
            return await LoadAsync(slip.Id, ct);
        }
        catch (Exception ex) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            if (ex is DbUpdateConcurrencyException)
                throw new ConflictException("Tồn kho vừa thay đổi, vui lòng thử lại.");
            if (ex is DbUpdateException update && DbConstraintErrors.IsUniqueViolation(update) && await FindIdAsync(warehouseId, key, ct) is { } winner)
                return SameRequest(await LoadAsync(winner, ct), dto);
            throw;
        }
    }

    public async Task<StockProductionDto> ReverseAsync(int productionId, ReverseProductionDto dto, CancellationToken ct = default)
    {
        var reason = string.IsNullOrWhiteSpace(dto.Reason) ? throw new BadRequestException("Cần ghi lý do đảo phiếu.") : dto.Reason.Trim();
        var slip = await db.Set<StockProduction>().AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == productionId, ct)
            ?? throw new NotFoundException("Không tìm thấy phiếu nấu mẻ.");
        await EnsureCanOperateAsync(slip.WarehouseId, ct);
        var now = Now;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // ⚙️ Đảo một lần: UPDATE có điều kiện "chưa đảo" (hai người bấm cùng lúc → bên sau 409)
            if (await db.Set<StockProduction>().Where(x => x.Id == productionId && x.ReversedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReversedAt, now).SetProperty(x => x.ReversedByUserId, currentUser.UserId)
                        .SetProperty(x => x.ReverseReason, reason), ct) == 0)
                throw new ConflictException("Phiếu nấu mẻ đã được đảo.");
            var text = $"Đảo phiếu nấu mẻ #{productionId}: {reason}";
            await inventory.ProductionConsumeAsync(slip.OutputVariantId, slip.WarehouseId, slip.ActualYield, productionId, text);
            foreach (var line in slip.Lines.Where(x => x.ActualQuantity > 0).OrderBy(x => x.InputVariantId))
                await inventory.ProductionOutputAsync(line.InputVariantId, slip.WarehouseId, line.ActualQuantity, line.UnitCost, productionId, text);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            if (ex is DbUpdateConcurrencyException)
                throw new ConflictException("Tồn kho vừa thay đổi, vui lòng thử lại.");
            throw;
        }
        return await LoadAsync(productionId, ct);
    }

    public async Task<StockProductionDto> GetAsync(int productionId, CancellationToken ct = default)
    {
        var warehouseId = await db.Set<StockProduction>().Where(x => x.Id == productionId).Select(x => (int?)x.WarehouseId).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy phiếu nấu mẻ.");
        await EnsureCanOperateAsync(warehouseId, ct);
        return await LoadAsync(productionId, ct);
    }

    public async Task<List<StockProductionDto>> ListAsync(int warehouseId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureCanOperateAsync(warehouseId, ct);
        if (from != null && to != null && from >= to)
            throw new BadRequestException("Thời gian bắt đầu phải trước thời gian kết thúc.");
        var ids = await db.Set<StockProduction>().AsNoTracking()
            .Where(x => x.WarehouseId == warehouseId && (from == null || x.CreatedAt >= from) && (to == null || x.CreatedAt < to))
            .OrderByDescending(x => x.Id).Take(200).Select(x => x.Id).ToListAsync(ct);
        return await LoadManyAsync(ids, ct);
    }

    private async Task EnsureCanOperateAsync(int warehouseId, CancellationToken ct)
    {
        if (!IsAdmin)
            await operators.EnsureCanOperateAsync(warehouseId, ct);
    }

    private static StockProductionDto SameRequest(StockProductionDto existing, ProduceDto dto) =>
        existing.OutputVariantId == dto.OutputVariantId && existing.Batches == dto.Batches
            ? existing
            : throw new ConflictException("Khóa idempotency đã dùng cho một phiếu khác.");

    private Task<int?> FindIdAsync(int warehouseId, string key, CancellationToken ct) =>
        db.Set<StockProduction>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && x.IdempotencyKey == key).Select(x => (int?)x.Id).SingleOrDefaultAsync(ct);

    private async Task<StockProductionDto> LoadAsync(int id, CancellationToken ct) => (await LoadManyAsync([id], ct)).Single();

    // Một chỗ map phiếu → DTO
    private async Task<List<StockProductionDto>> LoadManyAsync(List<int> ids, CancellationToken ct)
    {
        var slips = await db.Set<StockProduction>().AsNoTracking().Include(x => x.Lines).Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var variantIds = slips.SelectMany(x => x.Lines.Select(l => l.InputVariantId).Append(x.OutputVariantId)).Distinct().ToList();
        var skus = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.SKU, ct);
        return slips.OrderByDescending(x => x.Id).Select(x => new StockProductionDto
        {
            ProductionId = x.Id, WarehouseId = x.WarehouseId, OutputVariantId = x.OutputVariantId, OutputSku = skus.GetValueOrDefault(x.OutputVariantId, ""),
            Batches = x.Batches, PlannedYield = x.PlannedYield, ActualYield = x.ActualYield, RecipeVersion = x.RecipeVersion,
            InputCost = x.InputCost, UnitCost = x.UnitCost, Note = x.Note, CreatedByUserId = x.CreatedByUserId, CreatedAt = x.CreatedAt,
            Reversed = x.ReversedAt != null, ReversedByUserId = x.ReversedByUserId, ReversedAt = x.ReversedAt, ReverseReason = x.ReverseReason,
            Lines = x.Lines.OrderBy(l => l.InputVariantId).Select(l => new StockProductionLineDto
            {
                InputVariantId = l.InputVariantId, Sku = skus.GetValueOrDefault(l.InputVariantId, ""), PlannedQuantity = l.PlannedQuantity,
                ActualQuantity = l.ActualQuantity, UnitCost = l.UnitCost
            }).ToList()
        }).ToList();
    }

    private async Task<List<ProductionRecipeDto>> LoadRecipesAsync(List<int> outputIds, CancellationToken ct)
    {
        var recipes = await db.Set<ProductionRecipe>().AsNoTracking().Include(x => x.Lines).Where(x => outputIds.Contains(x.OutputVariantId)).ToListAsync(ct);
        var variantIds = recipes.SelectMany(x => x.Lines.Select(l => l.InputVariantId).Append(x.OutputVariantId)).Distinct().ToList();
        var names = (await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id))
                .Select(x => new { x.Id, x.SKU, x.Product.ProductName }).ToListAsync(ct))
            .ToDictionary(x => x.Id);
        return recipes.OrderBy(x => names[x.OutputVariantId].ProductName).Select(x => new ProductionRecipeDto
        {
            OutputVariantId = x.OutputVariantId, Sku = names[x.OutputVariantId].SKU, Name = names[x.OutputVariantId].ProductName,
            BatchYield = x.BatchYield, Version = x.Version, UpdatedAt = x.UpdatedAt,
            Lines = x.Lines.OrderBy(l => l.InputVariantId).Select(l => new ProductionRecipeLineDto
            {
                InputVariantId = l.InputVariantId, Sku = names[l.InputVariantId].SKU, Name = names[l.InputVariantId].ProductName, Quantity = l.Quantity
            }).ToList()
        }).ToList();
    }
}

// Công thức mẻ: Admin sửa, người thao tác kho xem; phiếu nấu mẻ: Admin / nhân viên kho / quản lý cửa hàng của kho (kiểm trong service)
[ApiController]
public class StockProductionController(IStockProductionService service) : ControllerBase
{
    private const string Operators = "Admin,Warehouse,StoreManager";

    [Authorize(Roles = Operators)]
    [HttpGet("api/production-recipes")]
    [ProducesResponseType<List<ProductionRecipeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Recipes(CancellationToken ct) => Ok(await service.GetRecipesAsync(ct));

    [Authorize(Roles = Operators)]
    [HttpGet("api/production-recipes/{outputVariantId:int}")]
    [ProducesResponseType<ProductionRecipeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Recipe(int outputVariantId, CancellationToken ct) => Ok(await service.GetRecipeAsync(outputVariantId, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/production-recipes/{outputVariantId:int}")]
    [ProducesResponseType<ProductionRecipeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetRecipe(int outputVariantId, ProductionRecipeUpsertDto dto, CancellationToken ct) =>
        Ok(await service.SetRecipeAsync(outputVariantId, dto, ct));

    [Authorize(Roles = Operators)]
    [HttpPost("api/warehouses/{warehouseId:int}/productions")]
    [ProducesResponseType<StockProductionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Produce(int warehouseId, ProduceDto dto, CancellationToken ct) => Ok(await service.ProduceAsync(warehouseId, dto, ct));

    [Authorize(Roles = Operators)]
    [HttpGet("api/warehouses/{warehouseId:int}/productions")]
    [ProducesResponseType<List<StockProductionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int warehouseId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct) =>
        Ok(await service.ListAsync(warehouseId, from, to, ct));

    [Authorize(Roles = Operators)]
    [HttpGet("api/productions/{productionId:int}")]
    [ProducesResponseType<StockProductionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int productionId, CancellationToken ct) => Ok(await service.GetAsync(productionId, ct));

    [Authorize(Roles = Operators)]
    [HttpPost("api/productions/{productionId:int}/reverse")]
    [ProducesResponseType<StockProductionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reverse(int productionId, ReverseProductionDto dto, CancellationToken ct) => Ok(await service.ReverseAsync(productionId, dto, ct));
}

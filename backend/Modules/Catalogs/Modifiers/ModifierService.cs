using ef;
using Microsoft.EntityFrameworkCore;

public class ModifierIngredientDto
{
    public int IngredientVariantId { get; set; }
    // ± lượng cho một phần (đơn vị gốc của nguyên liệu)
    public int QuantityDelta { get; set; }
}

public class ModifierOptionUpsertDto
{
    // Có Id → sửa lựa chọn cũ; không có → thêm. Lựa chọn cũ không gửi lên → tắt (đơn cũ vẫn tham chiếu)
    public int? OptionId { get; set; }
    public string Name { get; set; } = "";
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public List<ModifierIngredientDto> Ingredients { get; set; } = [];
}

public class ModifierGroupUpsertDto
{
    public string Name { get; set; } = "";
    public int MinSelect { get; set; }
    public int MaxSelect { get; set; } = 1;
    public List<ModifierOptionUpsertDto> Options { get; set; } = [];
}

public class ModifierOptionDto
{
    public int OptionId { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; }
    public List<ModifierIngredientDto> Ingredients { get; set; } = [];
}

public class ModifierGroupDto
{
    public int ModifierGroupId { get; set; }
    public string Name { get; set; } = "";
    public int MinSelect { get; set; }
    public int MaxSelect { get; set; }
    public bool IsActive { get; set; }
    public List<ModifierOptionDto> Options { get; set; } = [];
}

public interface IModifierService
{
    Task<List<ModifierGroupDto>> GetAllAsync(bool includeInactive, CancellationToken ct = default);
    Task<ModifierGroupDto> GetAsync(int id, CancellationToken ct = default);
    Task<ModifierGroupDto> CreateAsync(ModifierGroupUpsertDto dto, CancellationToken ct = default);
    Task<ModifierGroupDto> UpdateAsync(int id, ModifierGroupUpsertDto dto, CancellationToken ct = default);
    Task<ModifierGroupDto> SetActiveAsync(int id, bool isActive, CancellationToken ct = default);
    // Nhóm của sản phẩm theo thứ tự; PUT thay cả danh sách (body: [groupId, ...])
    Task<List<ModifierGroupDto>> GetForProductAsync(int productId, bool activeOnly, CancellationToken ct = default);
    Task<List<ModifierGroupDto>> SetForProductAsync(int productId, List<int> groupIds, CancellationToken ct = default);
    // Quầy / đặt hàng: nhóm + lựa chọn đang bật của các sản phẩm (luật ModifierRules.Resolve)
    Task<Dictionary<int, List<ModifierGroupSnapshot>>> SnapshotsAsync(IReadOnlyCollection<int> productIds, CancellationToken ct = default);
}

public class ModifierService(StoreDbContext db, TimeProvider time) : IModifierService
{
    public async Task<List<ModifierGroupDto>> GetAllAsync(bool includeInactive, CancellationToken ct = default) =>
        (await Query().Where(x => includeInactive || x.IsActive).OrderBy(x => x.Name).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<ModifierGroupDto> GetAsync(int id, CancellationToken ct = default) => ToDto(await LoadAsync(id, ct, tracking: false));

    public async Task<ModifierGroupDto> CreateAsync(ModifierGroupUpsertDto dto, CancellationToken ct = default)
    {
        await ValidateAsync(dto, null, ct);
        var now = time.GetUtcNow().UtcDateTime;
        var group = new ModifierGroup { CreatedAt = now };
        Apply(group, dto, now);
        db.Add(group);
        await db.SaveChangesAsync(ct);
        return await GetAsync(group.Id, ct);
    }

    public async Task<ModifierGroupDto> UpdateAsync(int id, ModifierGroupUpsertDto dto, CancellationToken ct = default)
    {
        var group = await LoadAsync(id, ct, tracking: true);
        await ValidateAsync(dto, group, ct);
        Apply(group, dto, time.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ModifierGroupDto> SetActiveAsync(int id, bool isActive, CancellationToken ct = default)
    {
        var group = await LoadAsync(id, ct, tracking: true);
        group.IsActive = isActive;
        group.UpdatedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return ToDto(group);
    }

    public async Task<List<ModifierGroupDto>> GetForProductAsync(int productId, bool activeOnly, CancellationToken ct = default)
    {
        await EnsureProductAsync(productId, ct);
        var links = await db.Set<ProductModifierGroup>().AsNoTracking().Where(x => x.ProductId == productId)
            .OrderBy(x => x.SortOrder).Select(x => x.ModifierGroupId).ToListAsync(ct);
        var groups = await Query().Where(x => links.Contains(x.Id) && (!activeOnly || x.IsActive)).ToListAsync(ct);
        return links.Select(id => groups.FirstOrDefault(x => x.Id == id)).OfType<ModifierGroup>()
            .Select(x => activeOnly ? ActiveOnly(x) : x).Select(ToDto).ToList();
    }

    public async Task<List<ModifierGroupDto>> SetForProductAsync(int productId, List<int> groupIds, CancellationToken ct = default)
    {
        await EnsureProductAsync(productId, ct);
        groupIds ??= [];
        if (groupIds.Count > ModifierRules.MaxGroupsPerProduct || groupIds.Distinct().Count() != groupIds.Count)
            throw new BadRequestException($"Tối đa {ModifierRules.MaxGroupsPerProduct} nhóm tùy chọn, không trùng.");
        var found = await db.Set<ModifierGroup>().Where(x => groupIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);
        if (groupIds.FirstOrDefault(x => !found.Contains(x)) is var missing and not 0)
            throw new NotFoundException($"Không tìm thấy nhóm tùy chọn {missing}.");
        db.RemoveRange(await db.Set<ProductModifierGroup>().Where(x => x.ProductId == productId).ToListAsync(ct));
        db.AddRange(groupIds.Select((id, i) => new ProductModifierGroup { ProductId = productId, ModifierGroupId = id, SortOrder = i }));
        await db.SaveChangesAsync(ct);
        return await GetForProductAsync(productId, activeOnly: false, ct);
    }

    public async Task<Dictionary<int, List<ModifierGroupSnapshot>>> SnapshotsAsync(IReadOnlyCollection<int> productIds, CancellationToken ct = default)
    {
        if (productIds.Count == 0)
            return [];
        var links = await db.Set<ProductModifierGroup>().AsNoTracking().Where(x => productIds.Contains(x.ProductId)).ToListAsync(ct);
        var groupIds = links.Select(x => x.ModifierGroupId).Distinct().ToList();
        var groups = groupIds.Count == 0 ? [] : await Query().Where(x => groupIds.Contains(x.Id) && x.IsActive).ToDictionaryAsync(x => x.Id, ct);
        return links.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.SortOrder)
            .Where(x => groups.ContainsKey(x.ModifierGroupId)).Select(x => ActiveOnly(groups[x.ModifierGroupId]))
            .Where(x => x.Options.Count > 0)
            .Select(x => new ModifierGroupSnapshot(x.Id, x.Name, x.MinSelect, x.MaxSelect, x.Options.OrderBy(o => o.SortOrder)
                .Select(o => new ModifierOptionSnapshot(o.Id, o.Name, o.IsDefault, o.Ingredients.Select(i => (i.IngredientVariantId, i.QuantityDelta)).ToList()))
                .ToList()))
            .ToList());
    }

    // ---------- helpers ----------

    private IQueryable<ModifierGroup> Query() =>
        db.Set<ModifierGroup>().AsNoTracking().Include(x => x.Options).ThenInclude(x => x.Ingredients);

    private async Task<ModifierGroup> LoadAsync(int id, CancellationToken ct, bool tracking)
    {
        var query = db.Set<ModifierGroup>().Include(x => x.Options).ThenInclude(x => x.Ingredients);
        return await (tracking ? query : query.AsNoTracking()).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Không tìm thấy nhóm tùy chọn.");
    }

    private async Task EnsureProductAsync(int productId, CancellationToken ct)
    {
        if (!await db.Set<Product>().AnyAsync(x => x.Id == productId, ct))
            throw new NotFoundException("Không tìm thấy sản phẩm.");
    }

    private async Task ValidateAsync(ModifierGroupUpsertDto dto, ModifierGroup? existing, CancellationToken ct)
    {
        var options = dto.Options ?? [];
        // Lựa chọn cũ không gửi lên sẽ bị tắt: tính cả chúng (tắt) khi kiểm tên trùng / số đang bật
        var kept = existing?.Options.Where(o => options.All(x => x.OptionId != o.Id))
            .Select(o => new ModifierRules.OptionDraft(o.Name, false, false, [])) ?? [];
        var drafts = options.Select(x => new ModifierRules.OptionDraft(x.Name ?? "", x.IsDefault, x.IsActive,
            (x.Ingredients ?? []).Select(i => (i.IngredientVariantId, i.QuantityDelta)).ToList())).Concat(kept).ToList();
        if (ModifierRules.ValidateGroup(dto.Name, dto.MinSelect, dto.MaxSelect, drafts) is { } error)
            throw new BadRequestException(error);
        if (existing != null && options.FirstOrDefault(x => x.OptionId is { } id && existing.Options.All(o => o.Id != id)) is { } foreign)
            throw new BadRequestException($"Lựa chọn {foreign.OptionId} không thuộc nhóm này.");
        var name = dto.Name.Trim();
        if (await db.Set<ModifierGroup>().AnyAsync(x => x.Name == name && x.Id != (existing == null ? 0 : existing.Id), ct))
            throw new ConflictException("Tên nhóm tùy chọn đã có.");
        // Chỉnh định lượng chỉ trỏ vào nguyên liệu (hàng có tồn, không bán)
        var ingredientIds = options.SelectMany(x => x.Ingredients ?? []).Select(x => x.IngredientVariantId).Distinct().ToList();
        var ingredients = await db.Set<ProductVariants>().AsNoTracking().Where(x => ingredientIds.Contains(x.Id))
            .Where(x => x.Product.ProductType == ProductType.Ingredient).Select(x => x.Id).ToListAsync(ct);
        if (ingredientIds.FirstOrDefault(x => !ingredients.Contains(x)) is var notIngredient and not 0)
            throw new BadRequestException($"Hàng {notIngredient} không phải nguyên liệu.");
    }

    private static void Apply(ModifierGroup group, ModifierGroupUpsertDto dto, DateTime now)
    {
        group.Name = dto.Name.Trim();
        group.MinSelect = dto.MinSelect;
        group.MaxSelect = dto.MaxSelect;
        group.UpdatedAt = now;
        var incoming = dto.Options ?? [];
        foreach (var old in group.Options.Where(o => incoming.All(x => x.OptionId != o.Id)))
            (old.IsActive, old.IsDefault) = (false, false);
        for (var i = 0; i < incoming.Count; i++)
        {
            var input = incoming[i];
            var option = input.OptionId is { } id ? group.Options.Single(x => x.Id == id) : new ModifierOption();
            if (input.OptionId == null)
                group.Options.Add(option);
            option.Name = input.Name.Trim();
            option.SortOrder = i;
            option.IsDefault = input.IsDefault;
            option.IsActive = input.IsActive;
            option.Ingredients.Clear();
            option.Ingredients.AddRange((input.Ingredients ?? []).Select(x => new ModifierOptionIngredient
                { IngredientVariantId = x.IngredientVariantId, QuantityDelta = x.QuantityDelta }));
        }
    }

    private static ModifierGroup ActiveOnly(ModifierGroup group) => new()
    {
        Id = group.Id, Name = group.Name, MinSelect = group.MinSelect, MaxSelect = group.MaxSelect, IsActive = group.IsActive,
        CreatedAt = group.CreatedAt, UpdatedAt = group.UpdatedAt, Options = group.Options.Where(x => x.IsActive).ToList()
    };

    private static ModifierGroupDto ToDto(ModifierGroup group) => new()
    {
        ModifierGroupId = group.Id, Name = group.Name, MinSelect = group.MinSelect, MaxSelect = group.MaxSelect, IsActive = group.IsActive,
        Options = group.Options.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Select(o => new ModifierOptionDto
        {
            OptionId = o.Id, Name = o.Name, SortOrder = o.SortOrder, IsDefault = o.IsDefault, IsActive = o.IsActive,
            Ingredients = o.Ingredients.OrderBy(i => i.IngredientVariantId)
                .Select(i => new ModifierIngredientDto { IngredientVariantId = i.IngredientVariantId, QuantityDelta = i.QuantityDelta }).ToList()
        }).ToList()
    };
}

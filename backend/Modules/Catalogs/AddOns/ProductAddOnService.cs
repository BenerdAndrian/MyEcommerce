using ef;
using es;
using Microsoft.EntityFrameworkCore;

// Add-on (s15r phase 1, design/product-addons.md): Admin định nghĩa theo sản phẩm hoặc danh mục, tắt add-on danh mục cho
// một sản phẩm; khách xem add-on chọn được của sản phẩm. Kiểm định nghĩa ở ProductAddOnRules (một luật, một chỗ).
public interface IProductAddOnService
{
    Task<List<ProductAddOnDto>> GetAllAsync(int? productId, int? categoryId, bool includeInactive, CancellationToken ct = default);
    Task<ProductAddOnDto> GetAsync(int id, CancellationToken ct = default);
    Task<ProductAddOnDto> CreateAsync(ProductAddOnUpsertDto dto, CancellationToken ct = default);
    Task<ProductAddOnDto> UpdateAsync(int id, ProductAddOnUpsertDto dto, CancellationToken ct = default);
    Task<ProductAddOnDto> SetActiveAsync(int id, bool isActive, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);

    Task<List<ProductAddOnExclusionDto>> GetExclusionsAsync(int productId, CancellationToken ct = default);
    Task<List<ProductAddOnExclusionDto>> SetExclusionsAsync(int productId, List<int> addOnIds, CancellationToken ct = default);

    // Khách: add-on của sản phẩm + của danh mục (trừ bị loại), đang bật; Available theo tồn vật tư cho `quantity` đơn vị
    Task<List<ProductAddOnOptionDto>> GetForProductAsync(int productId, int quantity, CancellationToken ct = default);
}

public class ProductAddOnService(StoreDbContext db) : IProductAddOnService
{
    public async Task<List<ProductAddOnDto>> GetAllAsync(int? productId, int? categoryId, bool includeInactive, CancellationToken ct = default)
    {
        var addOns = await db.Set<ProductAddOn>().AsNoTracking()
            .Include(x => x.Choices)
            .Where(x => productId == null || x.ProductId == productId)
            .Where(x => categoryId == null || x.CategoryId == categoryId)
            .Where(x => includeInactive || x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .ToListAsync(ct);

        return await ToDtosAsync(addOns, ct);
    }

    public async Task<ProductAddOnDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync([await LoadAsync(id, ct)], ct)).Single();

    public async Task<ProductAddOnDto> CreateAsync(ProductAddOnUpsertDto dto, CancellationToken ct = default)
    {
        await ValidateAsync(dto, ct);
        var now = DateTime.UtcNow;

        var addOn = new ProductAddOn
        {
            SortOrder = dto.SortOrder ?? await db.Set<ProductAddOn>()
                .CountAsync(x => x.ProductId == dto.ProductId && x.CategoryId == dto.CategoryId, ct),
            CreatedAt = now
        };
        Apply(addOn, dto, now);
        addOn.Choices = dto.Choices.Select((c, i) => NewChoice(c, i)).ToList();

        db.Set<ProductAddOn>().Add(addOn);
        await db.SaveChangesAsync(ct);
        return await GetAsync(addOn.Id, ct);
    }

    // Lựa chọn: có ChoiceId → sửa, không có → thêm, lựa chọn cũ không gửi lên → tắt (giữ id cho dữ liệu đã tham chiếu)
    public async Task<ProductAddOnDto> UpdateAsync(int id, ProductAddOnUpsertDto dto, CancellationToken ct = default)
    {
        var addOn = await LoadAsync(id, ct);
        await ValidateAsync(dto, ct);

        var unknown = dto.Choices
            .Where(c => c.ChoiceId != null && addOn.Choices.All(x => x.Id != c.ChoiceId))
            .Select(c => c.ChoiceId)
            .FirstOrDefault();
        if (unknown != null)
            throw new BadRequestException($"Lựa chọn {unknown} không thuộc add-on này.");
        if (dto.Choices.Where(c => c.ChoiceId != null).GroupBy(c => c.ChoiceId).Any(g => g.Count() > 1))
            throw new BadRequestException("Một lựa chọn chỉ được gửi một lần.");

        var now = DateTime.UtcNow;
        Apply(addOn, dto, now);
        if (dto.SortOrder.HasValue)
            addOn.SortOrder = dto.SortOrder.Value;

        var sent = dto.Choices.Where(c => c.ChoiceId != null).ToDictionary(c => c.ChoiceId!.Value);
        foreach (var choice in addOn.Choices)
        {
            if (sent.TryGetValue(choice.Id, out var input))
            {
                choice.Label = input.Label!.Trim();
                choice.Price = input.Price;
                choice.IsActive = input.IsActive;
                choice.SortOrder = input.SortOrder ?? choice.SortOrder;
            }
            else
            {
                choice.IsActive = false;
            }
        }

        var nextSort = addOn.Choices.Count == 0 ? 0 : addOn.Choices.Max(x => x.SortOrder) + 1;
        foreach (var input in dto.Choices.Where(c => c.ChoiceId == null))
            addOn.Choices.Add(NewChoice(input, nextSort++));

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ProductAddOnDto> SetActiveAsync(int id, bool isActive, CancellationToken ct = default)
    {
        var addOn = await LoadAsync(id, ct);
        addOn.IsActive = isActive;
        addOn.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // Xóa hẳn (lựa chọn + loại trừ xóa theo cascade) chỉ khi chưa giỏ / đơn nào dùng; đã dùng → 409, Admin tắt thay vì xóa
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var addOn = await LoadAsync(id, ct);
        if (await db.Set<CartItemAddOn>().AnyAsync(x => x.AddOnId == id, ct) ||
            await db.Set<OrderItemAddOn>().AnyAsync(x => x.AddOnId == id, ct))
            throw new ConflictException("Add-on đã được khách chọn trong giỏ hoặc đơn hàng, hãy tắt thay vì xóa.");
        db.Set<ProductAddOn>().Remove(addOn);
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<ProductAddOnExclusionDto>> GetExclusionsAsync(int productId, CancellationToken ct = default)
    {
        await LoadProductAsync(productId, ct);
        return await ExclusionsAsync(productId, ct);
    }

    // Thay toàn bộ danh sách add-on danh mục bị tắt cho sản phẩm; chỉ nhận add-on của đúng danh mục sản phẩm
    public async Task<List<ProductAddOnExclusionDto>> SetExclusionsAsync(int productId, List<int> addOnIds, CancellationToken ct = default)
    {
        var product = await LoadProductAsync(productId, ct);
        var ids = (addOnIds ?? []).Distinct().ToList();

        var valid = await db.Set<ProductAddOn>().AsNoTracking()
            .Where(x => ids.Contains(x.Id) && x.CategoryId == product.CategoryID)
            .Select(x => x.Id)
            .ToListAsync(ct);
        var invalid = ids.Except(valid).ToList();
        if (invalid.Count > 0)
            throw new BadRequestException(
                $"Add-on {string.Join(", ", invalid)} không phải add-on dùng chung của danh mục sản phẩm này.");

        var current = await db.Set<ProductAddOnExclusion>().Where(x => x.ProductId == productId).ToListAsync(ct);
        db.Set<ProductAddOnExclusion>().RemoveRange(current.Where(x => !ids.Contains(x.AddOnId)));
        db.Set<ProductAddOnExclusion>().AddRange(ids
            .Where(id => current.All(x => x.AddOnId != id))
            .Select(id => new ProductAddOnExclusion { ProductId = productId, AddOnId = id }));
        await db.SaveChangesAsync(ct);

        return await ExclusionsAsync(productId, ct);
    }

    public async Task<List<ProductAddOnOptionDto>> GetForProductAsync(int productId, int quantity, CancellationToken ct = default)
    {
        if (quantity < 1)
            throw new BadRequestException("Số lượng phải từ 1.");

        // Sản phẩm ngừng bán: 404 như không tồn tại (giống chi tiết sản phẩm)
        var product = await db.Set<ef.Product>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId, ct);
        if (product == null || !product.IsActive)
            throw new NotFoundException("Không tìm thấy sản phẩm.");

        var excluded = db.Set<ProductAddOnExclusion>().Where(x => x.ProductId == productId).Select(x => x.AddOnId);
        var addOns = await db.Set<ProductAddOn>().AsNoTracking()
            .Include(x => x.Choices)
            .Where(x => x.IsActive)
            .Where(x => x.ProductId == productId || (x.CategoryId == product.CategoryID && !excluded.Contains(x.Id)))
            .ToListAsync(ct);

        var materialStock = await MaterialStockAsync(addOns, ct);

        return addOns
            // Add-on riêng của sản phẩm trước, rồi add-on danh mục; trong mỗi nhóm theo SortOrder
            .OrderBy(x => x.ProductId == null).ThenBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => new ProductAddOnOptionDto
            {
                AddOnId = x.Id,
                Name = x.Name,
                Description = x.Description,
                Price = x.Price,
                InputType = x.InputType,
                MaxTextLength = x.MaxTextLength,
                PricingBasis = x.PricingBasis,
                IsRefundable = x.IsRefundable,
                IsPersonalised = x.IsPersonalised,
                PackagingEffect = x.PackagingEffect,
                Available = x.MaterialVariantId == null ||
                    materialStock.GetValueOrDefault(x.MaterialVariantId.Value) >=
                    ProductAddOnRules.MaterialNeeded(x.MaterialVariantId, x.MaterialQuantity, x.PricingBasis, quantity),
                Choices = x.Choices.Where(c => c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
                    .Select(c => new ProductAddOnChoiceOptionDto { ChoiceId = c.Id, Label = c.Label, Price = c.Price })
                    .ToList()
            })
            .ToList();
    }

    // ---------- helpers ----------

    private async Task ValidateAsync(ProductAddOnUpsertDto dto, CancellationToken ct)
    {
        var error = ProductAddOnRules.ValidateDefinition(new ProductAddOnRules.Definition(
            dto.Name, dto.Description, dto.Price, dto.InputType, dto.MaxTextLength, dto.PricingBasis,
            dto.ProductId, dto.CategoryId, dto.MaterialVariantId, dto.MaterialQuantity,
            (dto.Choices ?? []).Select(c => (c.Label, c.Price, c.IsActive)).ToList()));
        error ??= dto.PackagingEffect == AddOnPackagingEffect.None && Enum.IsDefined(dto.PackagingEffect) && dto.MaxUnitsPerParcel == null
            ? null
            : AddOnPackagingRules.ValidateDefinition(dto.PackagingEffect, dto.PricingBasis,
                dto.PackagingWeight, dto.PackagingLength, dto.PackagingWidth, dto.PackagingHeight, dto.MaxUnitsPerParcel);
        if (error != null)
            throw new BadRequestException(error);

        if (dto.ProductId is { } productId && !await db.Set<ef.Product>().AnyAsync(x => x.Id == productId, ct))
            throw new NotFoundException("Không tìm thấy sản phẩm.");
        if (dto.CategoryId is { } categoryId && !await db.Set<Category>().AnyAsync(x => x.Id == categoryId, ct))
            throw new NotFoundException("Không tìm thấy danh mục.");
        if (dto.MaterialVariantId is { } materialId && !await db.Set<ProductVariants>().AnyAsync(x => x.Id == materialId, ct))
            throw new NotFoundException("Không tìm thấy vật tư (variant).");
    }

    private static void Apply(ProductAddOn addOn, ProductAddOnUpsertDto dto, DateTime now)
    {
        addOn.ProductId = dto.ProductId;
        addOn.CategoryId = dto.CategoryId;
        addOn.Name = dto.Name!.Trim();
        addOn.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
        addOn.Price = dto.InputType == AddOnInputType.Choice ? 0m : dto.Price;
        addOn.InputType = dto.InputType;
        addOn.MaxTextLength = dto.InputType == AddOnInputType.Text ? dto.MaxTextLength : null;
        addOn.PricingBasis = dto.PricingBasis;
        addOn.IsRefundable = dto.IsRefundable;
        addOn.IsPersonalised = dto.IsPersonalised;
        addOn.MaterialVariantId = dto.MaterialVariantId;
        addOn.MaterialQuantity = dto.MaterialVariantId == null ? 1 : dto.MaterialQuantity;
        var packaging = dto.PackagingEffect != AddOnPackagingEffect.None;
        addOn.PackagingEffect = dto.PackagingEffect;
        addOn.PackagingWeight = packaging ? dto.PackagingWeight : 0m;
        addOn.PackagingLength = packaging ? dto.PackagingLength : 0m;
        addOn.PackagingWidth = packaging ? dto.PackagingWidth : 0m;
        addOn.PackagingHeight = packaging ? dto.PackagingHeight : 0m;
        addOn.MaxUnitsPerParcel = dto.PackagingEffect == AddOnPackagingEffect.Replace ? dto.MaxUnitsPerParcel : null;
        addOn.IsActive = dto.IsActive;
        addOn.UpdatedAt = now;
    }

    private static ProductAddOnChoice NewChoice(ProductAddOnChoiceUpsertDto input, int defaultSort) => new()
    {
        Label = input.Label!.Trim(),
        Price = input.Price,
        IsActive = input.IsActive,
        SortOrder = input.SortOrder ?? defaultSort
    };

    private async Task<ProductAddOn> LoadAsync(int id, CancellationToken ct) =>
        await db.Set<ProductAddOn>().Include(x => x.Choices).FirstOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new NotFoundException("Không tìm thấy add-on.");

    private async Task<ef.Product> LoadProductAsync(int productId, CancellationToken ct) =>
        await db.Set<ef.Product>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId, ct)
        ?? throw new NotFoundException("Không tìm thấy sản phẩm.");

    private async Task<List<ProductAddOnExclusionDto>> ExclusionsAsync(int productId, CancellationToken ct) =>
        await db.Set<ProductAddOnExclusion>().AsNoTracking()
            .Where(x => x.ProductId == productId)
            .Join(db.Set<ProductAddOn>(), e => e.AddOnId, a => a.Id, (e, a) => new ProductAddOnExclusionDto { AddOnId = a.Id, Name = a.Name })
            .OrderBy(x => x.AddOnId)
            .ToListAsync(ct);

    // Tồn khả dụng (OnHand − Reserved) của vật tư, cộng mọi kho — cùng cách tính "còn hàng" của sản phẩm
    private async Task<Dictionary<int, int>> MaterialStockAsync(IEnumerable<ProductAddOn> addOns, CancellationToken ct)
    {
        var ids = addOns.Where(x => x.MaterialVariantId != null).Select(x => x.MaterialVariantId!.Value).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        return await db.Set<Stock>().AsNoTracking()
            .Where(x => ids.Contains(x.ProductVariantID))
            .GroupBy(x => x.ProductVariantID)
            .Select(g => new { g.Key, Available = g.Sum(x => x.OnHand - x.ReservedQuantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Available, ct);
    }

    // Một chỗ map entity → DTO admin (kèm SKU vật tư)
    private async Task<List<ProductAddOnDto>> ToDtosAsync(List<ProductAddOn> addOns, CancellationToken ct)
    {
        var materialIds = addOns.Where(x => x.MaterialVariantId != null).Select(x => x.MaterialVariantId!.Value).Distinct().ToList();
        var skus = materialIds.Count == 0
            ? []
            : await db.Set<ProductVariants>().AsNoTracking()
                .Where(x => materialIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.SKU, ct);
        // Tên sản phẩm của cả danh sách: một truy vấn
        var productIds = addOns.Where(x => x.ProductId != null).Select(x => x.ProductId!.Value).Distinct().ToList();
        var productNames = productIds.Count == 0
            ? []
            : await db.Set<Product>().AsNoTracking()
                .Where(x => productIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.ProductName, ct);

        return addOns.Select(x => new ProductAddOnDto
        {
            AddOnId = x.Id,
            ProductId = x.ProductId,
            ProductName = x.ProductId is int pid && productNames.TryGetValue(pid, out var productName) ? productName : null,
            CategoryId = x.CategoryId,
            Name = x.Name,
            Description = x.Description,
            Price = x.Price,
            InputType = x.InputType,
            MaxTextLength = x.MaxTextLength,
            PricingBasis = x.PricingBasis,
            IsRefundable = x.IsRefundable,
            IsPersonalised = x.IsPersonalised,
            MaterialVariantId = x.MaterialVariantId,
            MaterialSku = x.MaterialVariantId is { } m ? skus.GetValueOrDefault(m) : null,
            MaterialQuantity = x.MaterialQuantity,
            PackagingEffect = x.PackagingEffect,
            PackagingWeight = x.PackagingWeight,
            PackagingLength = x.PackagingLength,
            PackagingWidth = x.PackagingWidth,
            PackagingHeight = x.PackagingHeight,
            MaxUnitsPerParcel = x.MaxUnitsPerParcel,
            IsActive = x.IsActive,
            SortOrder = x.SortOrder,
            Choices = x.Choices.OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
                .Select(c => new ProductAddOnChoiceDto { ChoiceId = c.Id, Label = c.Label, Price = c.Price, IsActive = c.IsActive, SortOrder = c.SortOrder })
                .ToList()
        }).ToList();
    }
}

using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// s15r (user 2026-10-23): quy cách 1 đơn vị ĐẦY ĐỦ của một sản phẩm / variant khi có add-on đóng gói (vd hộp quà premium
// cho đúng variant đó). Không có bản ghi đè → AddOnPackagingRules dùng thông số chung của add-on.
public interface IAddOnPackagingOverrideService
{
    Task<List<AddOnPackagingOverrideDto>> GetAsync(int addOnId, CancellationToken ct = default);
    Task<AddOnPackagingOverrideDto> SetAsync(int addOnId, int? productId, int? productVariantId, AddOnPackagingOverrideInput input, CancellationToken ct = default);
    Task DeleteAsync(int addOnId, int? productId, int? productVariantId, CancellationToken ct = default);
}

public class AddOnPackagingOverrideService(StoreDbContext db) : IAddOnPackagingOverrideService
{
    public async Task<List<AddOnPackagingOverrideDto>> GetAsync(int addOnId, CancellationToken ct = default)
    {
        await LoadAddOnAsync(addOnId, ct);
        return (await db.Set<AddOnPackagingOverride>().AsNoTracking()
                .Where(x => x.AddOnId == addOnId)
                .OrderBy(x => x.ProductId).ThenBy(x => x.ProductVariantId)
                .ToListAsync(ct))
            .Select(ToDto).ToList();
    }

    // Tạo hoặc sửa (mỗi add-on một bản ghi cho mỗi sản phẩm / variant)
    public async Task<AddOnPackagingOverrideDto> SetAsync(int addOnId, int? productId, int? productVariantId, AddOnPackagingOverrideInput input,
        CancellationToken ct = default)
    {
        var addOn = await LoadAddOnAsync(addOnId, ct);
        if (addOn.PackagingEffect == AddOnPackagingEffect.None)
            throw new BadRequestException("Add-on này không đổi quy cách đóng gói; hãy chọn kiểu cộng thêm hoặc thay thế trước.");

        if (AddOnPackagingRules.ValidateOverride(input.Weight, input.Length, input.Width, input.Height) is { } error)
            throw new BadRequestException(error);

        await EnsureTargetAsync(addOn, productId, productVariantId, ct);

        var row = await FindAsync(addOnId, productId, productVariantId, ct);
        if (row == null)
        {
            row = new AddOnPackagingOverride { AddOnId = addOnId, ProductId = productId, ProductVariantId = productVariantId };
            db.Set<AddOnPackagingOverride>().Add(row);
        }

        (row.Weight, row.Length, row.Width, row.Height) = (input.Weight, input.Length, input.Width, input.Height);
        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    public async Task DeleteAsync(int addOnId, int? productId, int? productVariantId, CancellationToken ct = default)
    {
        var row = await FindAsync(addOnId, productId, productVariantId, ct)
            ?? throw new NotFoundException("Không có quy cách ghi đè này.");
        db.Set<AddOnPackagingOverride>().Remove(row);
        await db.SaveChangesAsync(ct);
    }

    private async Task<ProductAddOn> LoadAddOnAsync(int addOnId, CancellationToken ct) =>
        await db.Set<ProductAddOn>().FirstOrDefaultAsync(x => x.Id == addOnId, ct)
        ?? throw new NotFoundException("Không tìm thấy add-on.");

    private Task<AddOnPackagingOverride?> FindAsync(int addOnId, int? productId, int? productVariantId, CancellationToken ct) =>
        db.Set<AddOnPackagingOverride>().FirstOrDefaultAsync(x =>
            x.AddOnId == addOnId &&
            (productVariantId != null ? x.ProductVariantId == productVariantId : x.ProductId == productId && x.ProductVariantId == null), ct);

    // Sản phẩm / variant phải là thứ add-on áp dụng (add-on riêng của sản phẩm, hoặc thuộc danh mục của add-on)
    private async Task EnsureTargetAsync(ProductAddOn addOn, int? productId, int? productVariantId, CancellationToken ct)
    {
        var product = productVariantId is { } variantId
            ? await db.Set<ProductVariants>().AsNoTracking().Where(x => x.Id == variantId)
                .Select(x => new { x.ProductID, x.Product.CategoryID }).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Không tìm thấy variant.")
            : await db.Set<Product>().AsNoTracking().Where(x => x.Id == productId)
                .Select(x => new { ProductID = x.Id, x.CategoryID }).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Không tìm thấy sản phẩm.");

        var applies = addOn.ProductId != null ? addOn.ProductId == product.ProductID : addOn.CategoryId == product.CategoryID;
        if (!applies)
            throw new BadRequestException("Add-on này không áp dụng cho sản phẩm này.");
    }

    private static AddOnPackagingOverrideDto ToDto(AddOnPackagingOverride x) => new()
    {
        OverrideId = x.Id,
        AddOnId = x.AddOnId,
        ProductId = x.ProductId,
        ProductVariantId = x.ProductVariantId,
        Weight = x.Weight,
        Length = x.Length,
        Width = x.Width,
        Height = x.Height
    };
}

[ApiController]
[Authorize(Roles = "Admin")]
public class AddOnPackagingOverrideController(IAddOnPackagingOverrideService overrides) : ControllerBase
{
    [HttpGet("api/admin/addons/{addOnId:int}/packaging-overrides")]
    [ProducesResponseType<List<AddOnPackagingOverrideDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int addOnId, CancellationToken ct) => Ok(await overrides.GetAsync(addOnId, ct));

    [HttpPut("api/admin/addons/{addOnId:int}/packaging-overrides/products/{productId:int}")]
    [ProducesResponseType<AddOnPackagingOverrideDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetForProduct(int addOnId, int productId, AddOnPackagingOverrideInput input, CancellationToken ct) =>
        Ok(await overrides.SetAsync(addOnId, productId, null, input, ct));

    [HttpPut("api/admin/addons/{addOnId:int}/packaging-overrides/variants/{productVariantId:int}")]
    [ProducesResponseType<AddOnPackagingOverrideDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetForVariant(int addOnId, int productVariantId, AddOnPackagingOverrideInput input, CancellationToken ct) =>
        Ok(await overrides.SetAsync(addOnId, null, productVariantId, input, ct));

    [HttpDelete("api/admin/addons/{addOnId:int}/packaging-overrides/products/{productId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteForProduct(int addOnId, int productId, CancellationToken ct)
    {
        await overrides.DeleteAsync(addOnId, productId, null, ct);
        return NoContent();
    }

    [HttpDelete("api/admin/addons/{addOnId:int}/packaging-overrides/variants/{productVariantId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteForVariant(int addOnId, int productVariantId, CancellationToken ct)
    {
        await overrides.DeleteAsync(addOnId, null, productVariantId, ct);
        return NoContent();
    }
}

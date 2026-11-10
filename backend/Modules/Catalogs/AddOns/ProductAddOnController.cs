using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Add-on (s15r phase 1): Admin quản lý; khách / ẩn danh xem add-on chọn được của sản phẩm
[ApiController]
public class ProductAddOnController(IProductAddOnService addOns) : ControllerBase
{
    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/addons")]
    [ProducesResponseType<List<ProductAddOnDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] int? productId, [FromQuery] int? categoryId, [FromQuery] bool includeInactive = true,
        CancellationToken ct = default) =>
        Ok(await addOns.GetAllAsync(productId, categoryId, includeInactive, ct));

    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/addons/{id:int}")]
    [ProducesResponseType<ProductAddOnDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await addOns.GetAsync(id, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/addons")]
    [ProducesResponseType<ProductAddOnDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(ProductAddOnUpsertDto dto, CancellationToken ct) => Ok(await addOns.CreateAsync(dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/addons/{id:int}")]
    [ProducesResponseType<ProductAddOnDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, ProductAddOnUpsertDto dto, CancellationToken ct) => Ok(await addOns.UpdateAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPatch("api/admin/addons/{id:int}/activate")]
    [ProducesResponseType<ProductAddOnDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Activate(int id, CancellationToken ct) => Ok(await addOns.SetActiveAsync(id, true, ct));

    [Authorize(Roles = "Admin")]
    [HttpPatch("api/admin/addons/{id:int}/deactivate")]
    [ProducesResponseType<ProductAddOnDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct) => Ok(await addOns.SetActiveAsync(id, false, ct));

    [Authorize(Roles = "Admin")]
    [HttpDelete("api/admin/addons/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await addOns.DeleteAsync(id, ct);
        return NoContent();
    }

    // Add-on dùng chung của danh mục đang tắt cho sản phẩm; PUT thay cả danh sách (body: [addOnId, ...])
    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/products/{productId:int}/addon-exclusions")]
    [ProducesResponseType<List<ProductAddOnExclusionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExclusions(int productId, CancellationToken ct) => Ok(await addOns.GetExclusionsAsync(productId, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/products/{productId:int}/addon-exclusions")]
    [ProducesResponseType<List<ProductAddOnExclusionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetExclusions(int productId, List<int> addOnIds, CancellationToken ct) =>
        Ok(await addOns.SetExclusionsAsync(productId, addOnIds, ct));

    // Khách: add-on chọn được (quantity = số lượng định mua, để báo vật tư có đủ không)
    [AllowAnonymous]
    [HttpGet("api/products/{productId:int}/addons")]
    [ProducesResponseType<List<ProductAddOnOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForProduct(int productId, [FromQuery] int quantity = 1, CancellationToken ct = default) =>
        Ok(await addOns.GetForProductAsync(productId, quantity, ct));
}

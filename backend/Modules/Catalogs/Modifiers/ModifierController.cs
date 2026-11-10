using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// s15v F&B 1d (FB8): Admin quản lý nhóm tùy chọn chế biến + gắn vào sản phẩm. Quầy đọc nhóm của món qua tra mã (PosLookupDto).
[ApiController]
public class ModifierController(IModifierService modifiers) : ControllerBase
{
    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/modifier-groups")]
    [ProducesResponseType<List<ModifierGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] bool includeInactive = true, CancellationToken ct = default) =>
        Ok(await modifiers.GetAllAsync(includeInactive, ct));

    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/modifier-groups/{id:int}")]
    [ProducesResponseType<ModifierGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await modifiers.GetAsync(id, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/modifier-groups")]
    [ProducesResponseType<ModifierGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(ModifierGroupUpsertDto dto, CancellationToken ct) => Ok(await modifiers.CreateAsync(dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/modifier-groups/{id:int}")]
    [ProducesResponseType<ModifierGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, ModifierGroupUpsertDto dto, CancellationToken ct) => Ok(await modifiers.UpdateAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPatch("api/admin/modifier-groups/{id:int}/activate")]
    [ProducesResponseType<ModifierGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Activate(int id, CancellationToken ct) => Ok(await modifiers.SetActiveAsync(id, true, ct));

    [Authorize(Roles = "Admin")]
    [HttpPatch("api/admin/modifier-groups/{id:int}/deactivate")]
    [ProducesResponseType<ModifierGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct) => Ok(await modifiers.SetActiveAsync(id, false, ct));

    // s15v 1d-online: khách / ẩn danh xem nhóm tùy chọn đang bật của sản phẩm (trang món, giỏ, checkout)
    [AllowAnonymous]
    [HttpGet("api/products/{productId:int}/modifier-groups")]
    [ProducesResponseType<List<ModifierGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActiveForProduct(int productId, CancellationToken ct) =>
        Ok(await modifiers.GetForProductAsync(productId, activeOnly: true, ct));

    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/products/{productId:int}/modifier-groups")]
    [ProducesResponseType<List<ModifierGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForProduct(int productId, CancellationToken ct) =>
        Ok(await modifiers.GetForProductAsync(productId, activeOnly: false, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/products/{productId:int}/modifier-groups")]
    [ProducesResponseType<List<ModifierGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetForProduct(int productId, List<int> groupIds, CancellationToken ct) =>
        Ok(await modifiers.SetForProductAsync(productId, groupIds, ct));
}

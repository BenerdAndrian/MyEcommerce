using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// s15v F&B 1d (FB8): Admin quản lý nhóm tùy chọn chế biến + gắn vào sản phẩm. Quầy đọc nhóm của món qua tra mã (PosLookupDto).
[ApiController]
[Authorize(Roles = "Admin")]
public class ModifierController(IModifierService modifiers) : ControllerBase
{
    [HttpGet("api/admin/modifier-groups")]
    public async Task<IActionResult> GetAll([FromQuery] bool includeInactive = true, CancellationToken ct = default) =>
        Ok(await modifiers.GetAllAsync(includeInactive, ct));

    [HttpGet("api/admin/modifier-groups/{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await modifiers.GetAsync(id, ct));

    [HttpPost("api/admin/modifier-groups")]
    public async Task<IActionResult> Create(ModifierGroupUpsertDto dto, CancellationToken ct) => Ok(await modifiers.CreateAsync(dto, ct));

    [HttpPut("api/admin/modifier-groups/{id:int}")]
    public async Task<IActionResult> Update(int id, ModifierGroupUpsertDto dto, CancellationToken ct) => Ok(await modifiers.UpdateAsync(id, dto, ct));

    [HttpPatch("api/admin/modifier-groups/{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, CancellationToken ct) => Ok(await modifiers.SetActiveAsync(id, true, ct));

    [HttpPatch("api/admin/modifier-groups/{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct) => Ok(await modifiers.SetActiveAsync(id, false, ct));

    [HttpGet("api/admin/products/{productId:int}/modifier-groups")]
    public async Task<IActionResult> GetForProduct(int productId, CancellationToken ct) =>
        Ok(await modifiers.GetForProductAsync(productId, activeOnly: false, ct));

    [HttpPut("api/admin/products/{productId:int}/modifier-groups")]
    public async Task<IActionResult> SetForProduct(int productId, List<int> groupIds, CancellationToken ct) =>
        Ok(await modifiers.SetForProductAsync(productId, groupIds, ct));
}

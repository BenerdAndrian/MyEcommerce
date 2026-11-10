using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Cấu hình checkout/đóng gói cần mà trước đây không có cách nhập (không seed, không API).
[ApiController]
[Route("api/admin/shipping-config")]
[Authorize(Roles = "Admin")]
public class ShippingConfigController : ControllerBase
{
    private readonly IShippingConfigService _shippingConfigService;

    public ShippingConfigController(IShippingConfigService shippingConfigService)
    {
        _shippingConfigService = shippingConfigService;
    }

    [HttpGet("limits")]
    [ProducesResponseType<ShippingLimitsResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLimits()
    {
        return Ok(await _shippingConfigService.GetLimitsAsync());
    }

    [HttpPost("parcel-limits")]
    [ProducesResponseType<ShippingLimitsResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetParcelLimits(
        [FromBody] ParcelLimitsDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _shippingConfigService.SetParcelLimitsAsync(dto, cancellationToken));
    }

    [HttpPost("oversized-limits")]
    [ProducesResponseType<ShippingLimitsResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetOversizedLimits(
        [FromBody] OversizedLimitsDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _shippingConfigService.SetOversizedLimitsAsync(dto, cancellationToken));
    }

    [HttpGet("warehouses/{warehouseId:int}/methods")]
    [ProducesResponseType<List<WarehouseShippingMethodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWarehouseMethods(int warehouseId)
    {
        return Ok(await _shippingConfigService.GetWarehouseMethodsAsync(warehouseId));
    }

    [HttpPut("warehouses/{warehouseId:int}/methods/{shippingMethodId:int}")]
    [ProducesResponseType<WarehouseShippingMethodDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetWarehouseMethod(
        int warehouseId,
        int shippingMethodId,
        [FromBody] SetWarehouseShippingMethodDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _shippingConfigService.SetWarehouseMethodAsync(
            warehouseId,
            shippingMethodId,
            dto.IsActive,
            cancellationToken));
    }

    // Nhà vận chuyển (tích hợp) của kho: danh mục + trạng thái adapter/credentials + bật/tắt theo kho
    [HttpGet("warehouses/{warehouseId:int}/providers")]
    [ProducesResponseType<List<WarehouseShippingProviderDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWarehouseProviders(int warehouseId)
    {
        return Ok(await _shippingConfigService.GetWarehouseProvidersAsync(warehouseId));
    }

    [HttpPut("warehouses/{warehouseId:int}/providers/{providerCode}")]
    [ProducesResponseType<WarehouseShippingProviderDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetWarehouseProvider(
        int warehouseId,
        string providerCode,
        [FromBody] SetWarehouseShippingProviderDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _shippingConfigService.SetWarehouseProviderAsync(
            warehouseId,
            providerCode,
            dto,
            cancellationToken));
    }
}

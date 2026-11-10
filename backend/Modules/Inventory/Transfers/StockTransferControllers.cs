using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// s15v điều chuyển kho + yêu cầu bổ sung hàng + ngưỡng tồn (design/stock-transfers.md). Vai trò được vào; quyền theo kho ở
// service (IStockOperators: nhân viên kho / quản lý cửa hàng của kho đó; Admin duyệt).
[ApiController]
[Authorize(Roles = Roles)]
public class StockTransferController(IStockTransferService transfers, IReplenishmentService replenishment, IStockLevelService levels,
    ITransferShippingService shipping) : ControllerBase
{
    private const string Roles = "Admin,Warehouse," + StaffRoleNames.StoreManager;

    [HttpPost("api/inventory/transfers")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(StockTransferCreateDto dto, CancellationToken ct) => Ok(await transfers.CreateAsync(dto, ct));

    [HttpGet("api/inventory/transfers")]
    [ProducesResponseType<List<StockTransferDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] StockTransferQueryDto query, CancellationToken ct) => Ok(await transfers.QueryAsync(query, ct));

    [HttpGet("api/inventory/transfers/{id:int}")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await transfers.GetAsync(id, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/transfers/{id:int}/approve")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Approve(int id, StockTransferNoteDto dto, CancellationToken ct) => Ok(await transfers.ApproveAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/transfers/{id:int}/reject")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reject(int id, StockTransferNoteDto dto, CancellationToken ct) => Ok(await transfers.RejectAsync(id, dto, ct));

    [HttpPost("api/inventory/transfers/{id:int}/cancel")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(int id, StockTransferNoteDto dto, CancellationToken ct) => Ok(await transfers.CancelAsync(id, dto, ct));

    [HttpPost("api/inventory/transfers/{id:int}/ship")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Ship(int id, StockTransferShipDto dto, CancellationToken ct) => Ok(await transfers.ShipAsync(id, dto, ct));

    [HttpPost("api/inventory/transfers/{id:int}/receive")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Receive(int id, StockTransferReceiveDto dto, CancellationToken ct) => Ok(await transfers.ReceiveAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/transfers/{id:int}/resolve")]
    [ProducesResponseType<StockTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resolve(int id, StockTransferResolveDto dto, CancellationToken ct) => Ok(await transfers.ResolveAsync(id, dto, ct));

    // ---- Vận đơn qua nhà vận chuyển (không mua label = vận chuyển nội bộ) ----
    [HttpGet("api/inventory/transfers/{id:int}/shipping")]
    [ProducesResponseType<TransferShippingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Shipping(int id, CancellationToken ct) => Ok(await shipping.GetAsync(id, ct));

    [HttpPost("api/inventory/transfers/{id:int}/shipping/rates")]
    [ProducesResponseType<TransferShippingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ShippingRates(int id, TransferRatesRequestDto dto, CancellationToken ct) => Ok(await shipping.QuoteAsync(id, dto, ct));

    [HttpPost("api/inventory/transfers/{id:int}/shipping/buy-label")]
    [ProducesResponseType<TransferShippingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BuyLabel(int id, TransferBuyLabelDto dto, CancellationToken ct) => Ok(await shipping.BuyLabelAsync(id, dto, ct));

    [HttpPost("api/inventory/transfers/{id:int}/shipping/reconcile")]
    [ProducesResponseType<TransferShippingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReconcileLabel(int id, CancellationToken ct) => Ok(await shipping.ReconcileAsync(id, ct));

    [HttpPost("api/inventory/transfers/{id:int}/shipping/void-label")]
    [ProducesResponseType<TransferShippingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VoidLabel(int id, CancellationToken ct) => Ok(await shipping.VoidLabelAsync(id, ct));

    // ---- Yêu cầu bổ sung hàng ----
    [HttpPost("api/inventory/replenishment-requests")]
    [ProducesResponseType<ReplenishmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateRequest(ReplenishmentCreateDto dto, CancellationToken ct) => Ok(await replenishment.CreateAsync(dto, ct));

    [HttpGet("api/inventory/replenishment-requests")]
    [ProducesResponseType<List<ReplenishmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Requests([FromQuery] ReplenishmentQueryDto query, CancellationToken ct) => Ok(await replenishment.QueryAsync(query, ct));

    [HttpGet("api/inventory/replenishment-requests/{id:int}")]
    [ProducesResponseType<ReplenishmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRequest(int id, CancellationToken ct) => Ok(await replenishment.GetAsync(id, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/replenishment-requests/{id:int}/approve")]
    [ProducesResponseType<ReplenishmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveRequest(int id, ReplenishmentDecisionDto dto, CancellationToken ct) => Ok(await replenishment.ApproveAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/replenishment-requests/{id:int}/reject")]
    [ProducesResponseType<ReplenishmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectRequest(int id, ReplenishmentDecisionDto dto, CancellationToken ct) => Ok(await replenishment.RejectAsync(id, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/replenishment-requests/{id:int}/close")]
    [ProducesResponseType<ReplenishmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CloseRequest(int id, ReplenishmentDecisionDto dto, CancellationToken ct) => Ok(await replenishment.CloseAsync(id, dto, ct));

    [HttpPost("api/inventory/replenishment-requests/{id:int}/cancel")]
    [ProducesResponseType<ReplenishmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CancelRequest(int id, CancellationToken ct) => Ok(await replenishment.CancelAsync(id, ct));

    [HttpGet("api/inventory/replenishment-suggestions")]
    [ProducesResponseType<List<ReplenishmentSuggestionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Suggestions([FromQuery] int warehouseId, CancellationToken ct) => Ok(await replenishment.SuggestAsync(warehouseId, ct));

    // ---- Ngưỡng tồn + hàng sắp hết + cảnh báo ----
    [HttpGet("api/inventory/reorder-points")]
    [ProducesResponseType<List<ReorderPointDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReorderPoints([FromQuery] int? warehouseId, CancellationToken ct) => Ok(await levels.GetReorderPointsAsync(warehouseId, ct));

    [HttpPut("api/inventory/reorder-points")]
    [ProducesResponseType<ReorderPointDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertReorderPoint(ReorderPointUpsertDto dto, CancellationToken ct) => Ok(await levels.UpsertReorderPointAsync(dto, ct));

    [HttpDelete("api/inventory/reorder-points/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteReorderPoint(int id, CancellationToken ct)
    {
        await levels.DeleteReorderPointAsync(id, ct);
        return NoContent();
    }

    [HttpGet("api/inventory/low-stock")]
    [ProducesResponseType<List<LowStockItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LowStock([FromQuery] int? warehouseId, CancellationToken ct) => Ok(await levels.GetLowStockAsync(warehouseId, ct));

    [HttpGet("api/inventory/low-stock/alerts/me")]
    [ProducesResponseType<LowStockAlertSettingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MyAlerts(CancellationToken ct) => Ok(await levels.GetMyAlertSettingAsync(ct));

    [HttpPut("api/inventory/low-stock/alerts/me")]
    [ProducesResponseType<LowStockAlertSettingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetMyAlerts(LowStockAlertSettingDto dto, CancellationToken ct) => Ok(await levels.SetMyAlertSettingAsync(dto.Enabled, ct));
}

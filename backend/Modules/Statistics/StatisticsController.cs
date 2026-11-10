using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Báo cáo + thống kê cho Admin (s15c). Chỉ đọc. from/to = ngày giờ shop (yyyy-MM-dd), mặc định 30 ngày gần nhất.
[ApiController]
[Route("api/admin/statistics")]
[Authorize(Roles = "Admin")]
public class StatisticsController(IStatisticsService statistics) : ControllerBase
{
    // GET api/admin/statistics/overview?from=&to= : đơn theo trạng thái, doanh thu gộp/hoàn/ròng, AOV, khách mới/khách mua
    [HttpGet("overview")]
    [ProducesResponseType<StatisticsOverviewDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Overview([FromQuery] StatisticsQueryDto query, CancellationToken cancellationToken) =>
        Ok(await statistics.GetOverviewAsync(query, cancellationToken));

    // GET api/admin/statistics/sales?from=&to=&groupBy=day|week|month : chuỗi thời gian cho biểu đồ (đủ mọi kỳ, kỳ trống = 0)
    [HttpGet("sales")]
    [ProducesResponseType<SalesSeriesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sales([FromQuery] SalesQueryDto query, CancellationToken cancellationToken) =>
        Ok(await statistics.GetSalesAsync(query, cancellationToken));

    // GET api/admin/statistics/top-products?from=&to=&sortBy=quantity|revenue&limit=10
    [HttpGet("top-products")]
    [ProducesResponseType<List<TopProductDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TopProducts([FromQuery] TopProductsQueryDto query, CancellationToken cancellationToken) =>
        Ok(await statistics.GetTopProductsAsync(query, cancellationToken));

    // GET api/admin/statistics/profit?from=&to= : doanh thu thuần, giá vốn hàng bán, lợi nhuận gộp, biên %, giá trị tồn (P2)
    [HttpGet("profit")]
    [ProducesResponseType<ProfitReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Profit([FromQuery] StatisticsQueryDto query, CancellationToken cancellationToken) =>
        Ok(await statistics.GetProfitAsync(query, cancellationToken));

    // VX8d GET api/admin/statistics/revenue-breakdown?from=&to=&salesChannel=&storeId= : gộp, giảm giá theo loại, sau bán, hoàn theo lý do,
    // thuần, đơn hủy (đã trả / chưa trả), điều chỉnh (hủy món trước thanh toán, giảm tay, lệch / chi / nộp két)
    [HttpGet("revenue-breakdown")]
    [ProducesResponseType<RevenueBreakdownDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevenueBreakdown([FromQuery] StatisticsQueryDto query, CancellationToken cancellationToken) =>
        Ok(await statistics.GetRevenueBreakdownAsync(query, cancellationToken));

    // GET api/admin/statistics/low-stock?threshold=5&warehouseId=&limit=50
    [HttpGet("low-stock")]
    [ProducesResponseType<List<LowStockItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LowStock([FromQuery] LowStockQueryDto query, CancellationToken cancellationToken) =>
        Ok(await statistics.GetLowStockAsync(query, cancellationToken));
}

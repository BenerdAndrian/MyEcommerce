// Tham số chung: from / to = ngày địa phương (yyyy-MM-dd), bỏ trống = Statistics:DefaultRangeDays ngày gần nhất
public class StatisticsQueryDto
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public class SalesQueryDto : StatisticsQueryDto
{
    // day | week (thứ Hai) | month
    public string? GroupBy { get; set; }
}

public class TopProductsQueryDto : StatisticsQueryDto
{
    // quantity | revenue
    public string? SortBy { get; set; }
    public int Limit { get; set; } = 10;
}

public class LowStockQueryDto
{
    // Còn bán được (OnHand - Reserved) <= Threshold
    public int Threshold { get; set; } = 5;
    public int? WarehouseId { get; set; }
    public int Limit { get; set; } = 50;
}

public class StatisticsOverviewDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string Currency { get; set; } = null!;

    // Đơn tạo trong khoảng
    public int Orders { get; set; }
    public Dictionary<string, int> OrdersByStatus { get; set; } = [];
    public int CancelledOrders { get; set; }

    // Tiền vào / ra trong khoảng
    public int PaidOrders { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal AfterSaleRevenue { get; set; }
    public decimal Refunds { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal AverageOrderValue { get; set; }
    // Của các đơn đã thanh toán trong khoảng
    public decimal ShippingFeesCollected { get; set; }
    public decimal DiscountsGiven { get; set; }

    public int NewCustomers { get; set; }
    public int BuyingCustomers { get; set; }
}

public class SalesPointDto
{
    public DateOnly PeriodStart { get; set; }
    public int Orders { get; set; }
    public int CancelledOrders { get; set; }
    public int PaidOrders { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal AfterSaleRevenue { get; set; }
    public decimal Refunds { get; set; }
    public decimal NetRevenue { get; set; }
}

public class SalesSeriesDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string GroupBy { get; set; } = null!;
    public string Currency { get; set; } = null!;
    public List<SalesPointDto> Points { get; set; } = [];
}

public class TopProductDto
{
    public int ProductVariantId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = null!;
    public string Sku { get; set; } = null!;
    // Đơn vị đã bán (đơn đã thanh toán trong khoảng) và đã trả lại
    public int QuantitySold { get; set; }
    public int QuantityReturned { get; set; }
    // Tiền hàng khách thực trả (sau giảm giá, không gồm phí ship)
    public decimal Revenue { get; set; }
}

public class LowStockItemDto
{
    public int ProductVariantId { get; set; }
    public string ProductName { get; set; } = null!;
    public string Sku { get; set; } = null!;
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = null!;
    public int OnHand { get; set; }
    public int Reserved { get; set; }
    public int Available { get; set; }
}

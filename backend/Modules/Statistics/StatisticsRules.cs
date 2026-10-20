// Báo cáo + thống kê cho Admin (s15c, user duyệt 2026-10-21). Quy tắc thuần (không I/O):
// - Khoảng thời gian tính theo NGÀY ĐỊA PHƯƠNG của shop (Statistics:TimeZoneId, mặc định giờ Việt Nam): from/to là
//   ngày (bao gồm cả 2 đầu), đổi sang [fromUtc, toUtc) để lọc dữ liệu lưu UTC.
// - Doanh thu ghi nhận theo thời điểm TIỀN VÀO (Payment.PaidAt) và tiền hoàn theo lúc hoàn XONG (PaymentRefund.CompletedAt),
//   không theo ngày tạo đơn: đơn đặt hôm qua trả hôm nay là doanh thu hôm nay; hoàn tiền tuần sau trừ vào tuần sau.
// - Đếm đơn theo ngày tạo đơn.
public class StatisticsOptions
{
    public const string SectionName = "Statistics";

    // IANA (Linux/macOS) hoặc Windows id; .NET đổi qua lại được
    public string TimeZoneId { get; set; } = "Asia/Ho_Chi_Minh";
    public int DefaultRangeDays { get; set; } = 30;
    // Giới hạn để một truy vấn không quét toàn bộ lịch sử
    public int MaxRangeDays { get; set; } = 366;
}

public enum StatisticsGroupBy
{
    Day,
    Week,
    Month
}

public sealed record StatisticsPeriod(DateOnly From, DateOnly To, DateTime FromUtc, DateTime ToUtcExclusive, TimeZoneInfo TimeZone)
{
    public DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone));
}

public static class StatisticsRules
{
    public static StatisticsPeriod ResolvePeriod(DateOnly? from, DateOnly? to, DateTime nowUtc, StatisticsOptions options)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone));

        var end = to ?? today;
        var start = from ?? end.AddDays(-(Math.Max(1, options.DefaultRangeDays) - 1));

        if (start > end)
            throw new BadRequestException("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        if (end.DayNumber - start.DayNumber + 1 > options.MaxRangeDays)
            throw new BadRequestException($"Khoảng thời gian tối đa {options.MaxRangeDays} ngày.");

        return new StatisticsPeriod(start, end, ToUtc(start, zone), ToUtc(end.AddDays(1), zone), zone);
    }

    // Nửa đêm giờ địa phương → UTC
    private static DateTime ToUtc(DateOnly localDate, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(localDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);

    // Ngày đầu của nhóm: tuần bắt đầu thứ Hai (ISO), tháng ngày 1
    public static DateOnly BucketStart(DateOnly date, StatisticsGroupBy groupBy) => groupBy switch
    {
        StatisticsGroupBy.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        StatisticsGroupBy.Month => new DateOnly(date.Year, date.Month, 1),
        _ => date
    };

    // Mọi nhóm trong khoảng (kể cả nhóm không có dữ liệu → biểu đồ không bị "nhảy" ngày)
    public static List<DateOnly> Buckets(StatisticsPeriod period, StatisticsGroupBy groupBy)
    {
        var result = new List<DateOnly>();
        for (var bucket = BucketStart(period.From, groupBy); bucket <= period.To; bucket = Next(bucket, groupBy))
            result.Add(bucket);
        return result;
    }

    private static DateOnly Next(DateOnly bucket, StatisticsGroupBy groupBy) => groupBy switch
    {
        StatisticsGroupBy.Week => bucket.AddDays(7),
        StatisticsGroupBy.Month => bucket.AddMonths(1),
        _ => bucket.AddDays(1)
    };

    public static List<SalesPointDto> BuildSalesSeries(
        StatisticsPeriod period,
        StatisticsGroupBy groupBy,
        IEnumerable<(DateTime CreatedAtUtc, bool Cancelled)> orders,
        IEnumerable<(DateTime PaidAtUtc, decimal Amount)> orderPayments,
        IEnumerable<(DateTime PaidAtUtc, decimal Amount)> afterSalePayments,
        IEnumerable<(DateTime CompletedAtUtc, decimal Amount)> refunds)
    {
        var points = Buckets(period, groupBy).ToDictionary(x => x, x => new SalesPointDto { PeriodStart = x });
        SalesPointDto Point(DateTime utc) => points[BucketStart(period.LocalDate(utc), groupBy)];

        foreach (var order in orders)
        {
            var point = Point(order.CreatedAtUtc);
            point.Orders++;
            if (order.Cancelled)
                point.CancelledOrders++;
        }
        foreach (var payment in orderPayments)
        {
            var point = Point(payment.PaidAtUtc);
            point.PaidOrders++;
            point.GrossRevenue += payment.Amount;
        }
        foreach (var payment in afterSalePayments)
            Point(payment.PaidAtUtc).AfterSaleRevenue += payment.Amount;
        foreach (var refund in refunds)
            Point(refund.CompletedAtUtc).Refunds += refund.Amount;

        foreach (var point in points.Values)
            point.NetRevenue = point.GrossRevenue + point.AfterSaleRevenue - point.Refunds;
        return points.Values.OrderBy(x => x.PeriodStart).ToList();
    }

    public static StatisticsGroupBy ParseGroupBy(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "day" => StatisticsGroupBy.Day,
        "week" => StatisticsGroupBy.Week,
        "month" => StatisticsGroupBy.Month,
        _ => throw new BadRequestException("groupBy không hợp lệ (day | week | month).")
    };
}

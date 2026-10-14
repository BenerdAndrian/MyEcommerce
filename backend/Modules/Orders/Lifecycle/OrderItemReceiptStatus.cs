// Vòng đời nhận hàng của từng OrderItem (decision 8)
public enum OrderItemReceiptStatus
{
    // Chưa giao đủ số lượng
    AwaitingDelivery = 0,
    // Đã giao đủ, đang trong hạn after-sale (AfterSalesDeadline)
    Delivered = 1,
    // Khách xác nhận đã nhận và hài lòng: không được yêu cầu after-sale nữa
    Confirmed = 2,
    // Hết hạn after-sale mà không có yêu cầu đang mở: coi như đã nhận và hài lòng
    AutoConfirmed = 3,
    // Toàn bộ số lượng đã được trả (return được kiểm định đạt)
    Returned = 4
}

// Section "AfterSales". Hạn yêu cầu after-sale và hạn bàn giao hàng trả là BusinessSettings
// (AfterSales.RequestWindowDays = 15, AfterSales.ReturnHandoverDays = 6; chốt 2026-10-14),
// không còn đọc từ appsettings.
public class AfterSalesWindowOptions
{
    public const string SectionName = "AfterSales";

    // Chu kỳ worker tự xác nhận item hết hạn và chốt lượt dùng promotion
    public int FinalizationIntervalMinutes { get; set; } = 15;
}

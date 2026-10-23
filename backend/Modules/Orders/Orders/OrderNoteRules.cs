using es;

// Ghi chú của khách (s15r, user-approved 2026-10-23): 1 ghi chú cho cả đơn (tối đa 500) + 1 ghi chú mỗi dòng hàng (tối đa 200),
// nhập ở checkout, lưu trên đơn, Admin + kho xem ở packing; khách sửa được khi đơn còn PendingConfirmation; không in lên hóa đơn.
// Một nơi chuẩn hóa + kiểm tra cho checkout và sửa đơn.
public static class OrderNoteRules
{
    public const int OrderNoteMaxLength = 500;
    public const int ItemNoteMaxLength = 200;

    public static string? NormalizeOrderNote(string? note) =>
        Normalize(note, OrderNoteMaxLength, "Ghi chú đơn hàng");

    public static string? NormalizeItemNote(string? note) =>
        Normalize(note, ItemNoteMaxLength, "Ghi chú sản phẩm");

    // Khách chỉ sửa ghi chú khi Admin chưa xác nhận đơn (sau đó kho có thể đã đọc/đóng gói theo ghi chú)
    public static bool CanEdit(OrderFulfillmentStatus status) =>
        status == OrderFulfillmentStatus.PendingConfirmation;

    // Trim, xuống dòng thống nhất "\n", rỗng → null; từ chối ký tự điều khiển khác (trừ xuống dòng) và quá độ dài
    internal static string? Normalize(string? note, int maxLength, string label)
    {
        if (note == null)
            return null;

        var text = note.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (text.Length == 0)
            return null;

        if (text.Any(c => char.IsControl(c) && c != '\n'))
            throw new BadRequestException($"{label} chứa ký tự không hợp lệ.");

        if (text.Length > maxLength)
            throw new BadRequestException($"{label} tối đa {maxLength} ký tự.");

        return text;
    }
}

public class CustomerNoteRequest
{
    // null hoặc rỗng = xóa ghi chú
    public string? Note { get; set; }
}

// PUT api/Order/me/{orderId}/notes: note thay ghi chú cả đơn (null/rỗng = xóa); items chỉ đổi các dòng được gửi
public class UpdateOrderNotesRequest
{
    public string? Note { get; set; }
    public List<OrderItemNoteRequest> Items { get; set; } = [];
}

public class OrderItemNoteRequest
{
    public int OrderItemId { get; set; }
    public string? Note { get; set; }
}

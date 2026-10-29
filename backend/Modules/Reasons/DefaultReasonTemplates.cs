using ef;
using Microsoft.EntityFrameworkCore;

// s15k (user 2026-10-22: "nên có các mẫu lý do phổ biến sẵn có"): bộ mẫu mặc định, chèn lúc khởi động (mọi môi
// trường) cho nơi dùng / loại đối tượng CHƯA có mẫu nào (kể cả mẫu đã tắt) → không ghi đè, không nhân bản, Admin
// sửa / tắt / thêm tùy ý. Chữ tiếng Việt là nội dung mặc định của sản phẩm, không phải cấu hình nghiệp vụ.
public static class DefaultReasonTemplates
{
    private static readonly (ReasonPurpose Purpose, string Title, string Text)[] Staff =
    [
        (ReasonPurpose.CancelRequestReject, "Đơn đã bàn giao cho đơn vị vận chuyển", "Đơn hàng đã được bàn giao cho đơn vị vận chuyển nên không thể hủy. Bạn có thể từ chối nhận hàng hoặc yêu cầu trả hàng sau khi nhận."),
        (ReasonPurpose.CancelRequestReject, "Đơn đã đóng gói xong", "Đơn hàng đã được đóng gói và chuẩn bị giao, cửa hàng không thể hủy ở bước này."),
        (ReasonPurpose.CancelRequestReject, "Hàng đặt riêng theo yêu cầu", "Sản phẩm được chuẩn bị riêng theo yêu cầu của bạn nên không áp dụng hủy đơn."),
        (ReasonPurpose.CancelRequestReject, "Lý do không phù hợp chính sách", "Lý do hủy không thuộc trường hợp được hủy theo chính sách của cửa hàng."),

        (ReasonPurpose.AfterSaleReject, "Quá thời hạn đổi / trả", "Yêu cầu được gửi sau thời hạn đổi / trả theo chính sách của cửa hàng."),
        (ReasonPurpose.AfterSaleReject, "Sản phẩm đã qua sử dụng", "Sản phẩm có dấu hiệu đã qua sử dụng nên không đủ điều kiện đổi / trả."),
        (ReasonPurpose.AfterSaleReject, "Thiếu hình ảnh / bằng chứng", "Yêu cầu chưa có đủ hình ảnh hoặc bằng chứng về tình trạng sản phẩm. Vui lòng gửi lại kèm hình ảnh rõ ràng."),
        (ReasonPurpose.AfterSaleReject, "Hư hỏng do người dùng", "Hư hỏng phát sinh trong quá trình sử dụng, không thuộc lỗi sản phẩm."),
        (ReasonPurpose.AfterSaleReject, "Sản phẩm không áp dụng đổi / trả", "Sản phẩm thuộc nhóm không áp dụng đổi / trả theo chính sách."),

        (ReasonPurpose.AccountLock, "Đặt đơn ảo / bom hàng", "Tài khoản nhiều lần đặt đơn rồi không nhận hàng."),
        (ReasonPurpose.AccountLock, "Gian lận khuyến mãi", "Tài khoản lạm dụng mã giảm giá hoặc khuyến mãi trái quy định."),
        (ReasonPurpose.AccountLock, "Spam / quấy rối", "Tài khoản đăng nội dung spam hoặc quấy rối người khác."),
        (ReasonPurpose.AccountLock, "Nghi ngờ bị chiếm quyền", "Tạm khóa để bảo vệ tài khoản do có dấu hiệu bị người khác truy cập."),
        (ReasonPurpose.AccountLock, "Theo yêu cầu của chủ tài khoản", "Khóa theo yêu cầu của chủ tài khoản."),

        (ReasonPurpose.InvoiceCancel, "Sai thông tin người mua", "Hủy do sai thông tin người mua trên hóa đơn (tên, mã số thuế, địa chỉ)."),
        (ReasonPurpose.InvoiceCancel, "Sai số tiền / thuế suất", "Hủy do sai số tiền hoặc thuế suất trên hóa đơn."),
        (ReasonPurpose.InvoiceCancel, "Đơn hàng bị hủy / hoàn tiền toàn bộ", "Hủy do giao dịch bán hàng bị hủy hoặc hoàn tiền toàn bộ."),
        (ReasonPurpose.InvoiceCancel, "Lập trùng hóa đơn", "Hủy do hóa đơn bị lập trùng."),

        (ReasonPurpose.InventoryAdjust, "Kiểm kê chênh lệch", "Điều chỉnh theo kết quả kiểm kê"),
        (ReasonPurpose.InventoryAdjust, "Hàng hư hỏng", "Hàng hư hỏng trong kho"),
        (ReasonPurpose.InventoryAdjust, "Hàng thất lạc", "Hàng thất lạc"),
        (ReasonPurpose.InventoryAdjust, "Hàng mẫu / trưng bày", "Xuất làm hàng mẫu / trưng bày"),
        (ReasonPurpose.InventoryAdjust, "Nhập sai trước đó", "Sửa số lượng nhập sai trước đó"),

        (ReasonPurpose.ReceiptLineReject, "Hàng hư hỏng / móp méo", "Hàng hư hỏng hoặc bao bì móp méo khi nhận."),
        (ReasonPurpose.ReceiptLineReject, "Sai mẫu mã / quy cách", "Hàng giao sai mẫu mã hoặc quy cách so với đơn mua."),
        (ReasonPurpose.ReceiptLineReject, "Thiếu tem nhãn / chứng từ", "Hàng thiếu tem nhãn hoặc chứng từ đi kèm."),
        (ReasonPurpose.ReceiptLineReject, "Hết hạn / cận hạn sử dụng", "Hàng hết hạn hoặc cận hạn sử dụng."),

        (ReasonPurpose.LoyaltyAdjust, "Bù điểm đơn hàng bị sót", "Bù điểm cho đơn hàng chưa được cộng điểm."),
        (ReasonPurpose.LoyaltyAdjust, "Tri ân khách hàng", "Tặng điểm tri ân khách hàng."),
        (ReasonPurpose.LoyaltyAdjust, "Bồi thường sự cố", "Tặng điểm bồi thường sự cố đơn hàng."),
        (ReasonPurpose.LoyaltyAdjust, "Thu hồi điểm cộng nhầm", "Thu hồi điểm đã cộng nhầm."),
        (ReasonPurpose.AddOnRefund, "Hàng lỗi", "Hoàn phí add-on vì sản phẩm bị lỗi."),
        (ReasonPurpose.AddOnRefund, "Shop giao sai", "Hoàn phí add-on vì shop giao sai sản phẩm."),
        (ReasonPurpose.AddOnRefund, "Vật tư chưa dùng, đã thu hồi", "Vật tư add-on chưa sử dụng và đã thu hồi được."),
        (ReasonPurpose.AccountDeletion, "Không còn nhu cầu mua sắm", "Tôi không còn nhu cầu mua sắm tại cửa hàng."),
        (ReasonPurpose.AccountDeletion, "Lo ngại về dữ liệu cá nhân", "Tôi muốn xóa dữ liệu cá nhân của mình."),
        (ReasonPurpose.AccountDeletion, "Nhận quá nhiều thông báo", "Tôi nhận quá nhiều email / thông báo."),
        (ReasonPurpose.AccountDeletion, "Đã có tài khoản khác", "Tôi đã có tài khoản khác."),
        (ReasonPurpose.AccountDeletion, "Trải nghiệm chưa tốt", "Trải nghiệm mua sắm chưa như mong đợi."),
        (ReasonPurpose.PosManualDiscount, "Hàng trưng bày", "Giảm giá hàng trưng bày / mẫu."),
        (ReasonPurpose.PosManualDiscount, "Lỗi nhẹ", "Hàng có lỗi nhẹ, khách đồng ý mua."),
        (ReasonPurpose.PosManualDiscount, "Khách thân thiết", "Ưu đãi khách thân thiết theo quyết định của quản lý."),
        (ReasonPurpose.PosManualDiscount, "Bù chênh giá", "Bù chênh lệch giá niêm yết / giá hệ thống."),
        (ReasonPurpose.StockWriteOff, "Hết hạn", "Hàng / nguyên liệu quá hạn sử dụng."),
        (ReasonPurpose.StockWriteOff, "Hư hỏng", "Hàng / nguyên liệu hư, úng, bao bì hỏng."),
        (ReasonPurpose.StockWriteOff, "Đổ vỡ", "Đổ vỡ trong lúc bảo quản / chế biến."),
        (ReasonPurpose.DishCancelByCustomer, "Khách đổi ý", "Khách đổi ý, không dùng món nữa."),
        (ReasonPurpose.DishCancelByCustomer, "Chờ lâu", "Khách không chờ được."),
        (ReasonPurpose.DishCancelByShop, "Order sai", "Nhân viên nhập sai món."),
        (ReasonPurpose.DishCancelByShop, "Nghe nhầm", "Nhân viên nghe nhầm món khách gọi."),
        (ReasonPurpose.DishCancelByShop, "Bếp làm sai", "Bếp / pha chế làm sai món."),
        (ReasonPurpose.DishRemake, "Không đạt chất lượng", "Món không đạt chất lượng, làm lại cho khách."),
        (ReasonPurpose.DishRemake, "Làm đổ", "Món bị đổ / rơi, làm lại cho khách."),
    ];

    private static readonly (ReportTargetType Target, string Title, string Message)[] Reports =
    [
        (ReportTargetType.Comment, "Spam / quảng cáo", "Bình luận chứa quảng cáo, liên kết rác hoặc lặp lại nhiều lần."),
        (ReportTargetType.Comment, "Ngôn từ xúc phạm", "Bình luận có lời lẽ thô tục, xúc phạm hoặc phân biệt đối xử."),
        (ReportTargetType.Comment, "Thông tin sai sự thật", "Bình luận đưa thông tin sai về sản phẩm hoặc cửa hàng."),
        (ReportTargetType.Comment, "Lộ thông tin cá nhân", "Bình luận chứa số điện thoại, địa chỉ hoặc thông tin cá nhân của người khác."),
        (ReportTargetType.Product, "Hàng giả / hàng nhái", "Sản phẩm có dấu hiệu là hàng giả, hàng nhái thương hiệu."),
        (ReportTargetType.Product, "Mô tả không đúng sản phẩm", "Hình ảnh hoặc mô tả không đúng với sản phẩm thực tế."),
        (ReportTargetType.Product, "Sản phẩm cấm / hạn chế kinh doanh", "Sản phẩm thuộc danh mục cấm hoặc cần giấy phép."),
        (ReportTargetType.Product, "Giá không hợp lý", "Giá bán bất thường so với sản phẩm."),
    ];

    // Trả số mẫu đã chèn
    public static async Task<int> SeedAsync(StoreDbContext db, DateTime now, CancellationToken cancellationToken = default)
    {
        var added = 0;

        var purposesWithTemplates = await db.Set<ReasonTemplate>().Select(x => x.Purpose).Distinct().ToListAsync(cancellationToken);
        foreach (var group in Staff.GroupBy(x => x.Purpose).Where(g => !purposesWithTemplates.Contains(g.Key)))
        {
            var order = 0;
            foreach (var (purpose, title, text) in group)
            {
                db.Add(new ReasonTemplate { Purpose = purpose, Title = title, Text = text, SortOrder = ++order, IsActive = true, CreatedAt = now });
                added++;
            }
        }

        var targetsWithTemplates = await db.Set<ReportReasonTemplate>().Select(x => x.ReportTargetId).Distinct().ToListAsync(cancellationToken);
        foreach (var group in Reports.GroupBy(x => x.Target).Where(g => !targetsWithTemplates.Contains((int)g.Key)))
        {
            var order = 0;
            foreach (var (target, title, message) in group)
            {
                db.Add(new ReportReasonTemplate { ReportTargetId = (int)target, ReportTitle = title, Message = message, SortOrder = ++order, IsActive = true });
                added++;
            }
        }

        if (added > 0)
            await db.SaveChangesAsync(cancellationToken);
        return added;
    }
}

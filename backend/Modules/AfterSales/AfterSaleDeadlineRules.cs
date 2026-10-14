// Luật thuần cho các deadline của request after-sale (policy 7.2). Bốn mốc khác nhau:
//   1. Hạn mở yêu cầu: OrderItem.AfterSalesDeadline (giao + RequestWindowDays), snapshot vào request.
//   2. Hạn bàn giao hàng trả cho carrier: ApprovedAt + ReturnHandoverDays (snapshot lúc duyệt).
//   3. Thời gian carrier chở hàng về kho: không có deadline cứng (theo tracking).
//   4. Kiểm định + hoàn tiền: sau khi hàng về kho (InspectionStatus, refund ledger).
public static class AfterSaleDeadlineRules
{
    public static void Approve(AfterSales afterSale, DateTime now, int handoverDays)
    {
        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Pending)
            throw new BadRequestException("Yêu cầu hiện tại không ở trạng thái có thể được chấp nhận.");

        afterSale.AfterSaleRequestStatus = AfterSaleRequestStatus.Approved;
        afterSale.ApprovedAt = now;
        afterSale.ReturnHandoverDaysSnapshot = handoverDays;
        afterSale.ReturnHandoverDeadline = now.AddDays(handoverDays);
    }

    // Đang chờ hàng trả: đã duyệt, chưa kiểm định
    public static bool IsAwaitingReturn(AfterSales afterSale) =>
        afterSale.AfterSaleRequestStatus == AfterSaleRequestStatus.Approved &&
        afterSale.InspectionStatus == InspectionStatus.Pending;

    // Carrier nhận hàng (tracking) hoặc admin xác nhận. Lấy mốc sớm nhất; idempotent.
    // Webhook tới trễ vẫn tính theo giờ sự kiện của carrier nên khách không bị coi là trễ hạn.
    public static bool MarkHandedOver(AfterSales afterSale, DateTime handedOverAt)
    {
        if (afterSale.ReturnHandedOverAt.HasValue && afterSale.ReturnHandedOverAt <= handedOverAt)
            return false;

        afterSale.ReturnHandedOverAt = handedOverAt;
        afterSale.HandoverOverdueAt = null;
        return true;
    }

    public static bool IsHandoverOverdue(AfterSales afterSale, DateTime now) =>
        IsAwaitingReturn(afterSale) &&
        afterSale.ReturnHandedOverAt == null &&
        afterSale.ReturnHandoverDeadline.HasValue &&
        now > afterSale.ReturnHandoverDeadline.Value;

    // Worker: chỉ đánh dấu để admin xử lý, không tự đóng request
    public static bool FlagIfOverdue(AfterSales afterSale, DateTime now)
    {
        if (afterSale.HandoverOverdueAt.HasValue || !IsHandoverOverdue(afterSale, now))
            return false;

        afterSale.HandoverOverdueAt = now;
        return true;
    }

    // Admin gia hạn (carrier tới lấy trễ, khách có lý do chính đáng)
    public static void ExtendHandover(AfterSales afterSale, DateTime now, int extraDays, string note)
    {
        if (!IsAwaitingReturn(afterSale) || afterSale.ReturnHandedOverAt.HasValue)
            throw new BadRequestException("Yêu cầu không còn chờ khách bàn giao hàng trả.");

        if (extraDays is < 1 or > 30)
            throw new BadRequestException("Số ngày gia hạn phải từ 1 đến 30.");

        var from = afterSale.ReturnHandoverDeadline.HasValue && afterSale.ReturnHandoverDeadline.Value > now
            ? afterSale.ReturnHandoverDeadline.Value
            : now;

        afterSale.ReturnHandoverDeadline = from.AddDays(extraDays);
        afterSale.HandoverOverdueAt = null;
        afterSale.ResolutionNote = note;
    }

    // Admin đóng request đã duyệt mà hàng không được gửi trả. Chỉ khi đã quá hạn và chưa có
    // dấu hiệu bàn giao (tránh đóng nhầm khi hàng đang trên đường về).
    public static void CloseNotReturned(AfterSales afterSale, DateTime now, string note)
    {
        if (!IsHandoverOverdue(afterSale, now))
        {
            throw new BadRequestException(
                "Chỉ đóng được yêu cầu đã quá hạn bàn giao và chưa ghi nhận hàng được gửi trả.");
        }

        afterSale.AfterSaleRequestStatus = AfterSaleRequestStatus.ClosedNotReturned;
        afterSale.ResolutionNote = note;
    }
}

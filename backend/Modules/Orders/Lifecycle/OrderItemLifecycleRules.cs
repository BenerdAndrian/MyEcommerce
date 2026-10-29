using es;

public enum PromotionUsageDecision
{
    Keep,
    Consume,
    Release
}

// Luật thuần (không DB) của vòng đời item và lượt dùng promotion (decision 8), để unit test
public static class OrderItemLifecycleRules
{
    public const string MadeToOrderNoReturnMessage =
        "Món làm khi gọi không áp dụng đổi / trả. Món có vấn đề: báo cửa hàng để làm lại món hoặc quản lý hoàn tiền.";

    // Item đã giao đủ số lượng: parcel giao hàng (không tính parcel return/after-sale) đã Delivered
    public static bool IsFullyDelivered(OrderItem item, IEnumerable<(int OrderItemId, int Quantity, bool Delivered)> parcelItems)
    {
        var delivered = parcelItems
            .Where(x => x.OrderItemId == item.Id && x.Delivered)
            .Sum(x => x.Quantity);

        return item.Quantity > 0 && delivered >= item.Quantity;
    }

    public static void MarkDelivered(OrderItem item, DateTime now, int eligibilityDays)
    {
        if (item.ReceiptStatus != OrderItemReceiptStatus.AwaitingDelivery)
            return;

        item.ReceiptStatus = OrderItemReceiptStatus.Delivered;
        item.DeliveredAt = now;
        item.AfterSalesDeadline = now.AddDays(eligibilityDays);
    }

    // s15r (D8): dòng có add-on cá nhân hóa không nhận đổi vì đổi ý (cần Include OrderItem.AddOns)
    public static void EnsureChangeOfMindAllowed(OrderItem item)
    {
        if (item.AddOns.Any(x => x.IsPersonalised))
            throw new BadRequestException(
                "Sản phẩm đã cá nhân hóa (khắc tên…) không đổi được vì đổi ý; hàng lỗi hoặc giao nhầm vẫn được hỗ trợ.");
    }

    // Khách chỉ được yêu cầu trả/đổi khi item đã giao, chưa xác nhận và còn trong hạn
    public static void EnsureAfterSalesAllowed(OrderItem item, DateTime now)
    {
        if (item.IsGift)
            throw new BadRequestException("Quà tặng không áp dụng trả/đổi hàng.");
        // s15r: vật tư đã dùng cho add-on (giấy gói…) đi theo dòng cha, không trả/đổi riêng
        if (item.IsAddOnMaterial)
            throw new BadRequestException("Vật tư đi kèm add-on không áp dụng trả/đổi riêng.");
        // s15v F&B (FB12): món làm khi gọi không đổi trả; phàn nàn chất lượng → cửa hàng làm lại món / quản lý hoàn tiền
        if (item.StockTracking == ProductStockTracking.Recipe)
            throw new BadRequestException(MadeToOrderNoReturnMessage);

        switch (item.ReceiptStatus)
        {
            case OrderItemReceiptStatus.AwaitingDelivery:
                throw new BadRequestException(
                    "Mặt hàng hiện tại chưa được giao tới bạn, bạn không thể yêu cầu trả/đổi hàng.");
            case OrderItemReceiptStatus.Confirmed:
            case OrderItemReceiptStatus.AutoConfirmed:
                throw new BadRequestException(
                    "Bạn đã xác nhận nhận hàng cho sản phẩm này nên không thể yêu cầu trả/đổi hàng.");
            case OrderItemReceiptStatus.Returned:
                throw new BadRequestException("Sản phẩm này đã được trả hết.");
        }

        if (item.AfterSalesDeadline.HasValue && now > item.AfterSalesDeadline.Value)
        {
            throw new BadRequestException(
                "Đã quá thời hạn yêu cầu trả/đổi hàng cho sản phẩm này.");
        }
    }

    public static void ConfirmReceipt(OrderItem item, DateTime now, bool hasOpenAfterSale)
    {
        if (item.ReceiptStatus is OrderItemReceiptStatus.Confirmed or OrderItemReceiptStatus.AutoConfirmed)
            return;

        if (item.ReceiptStatus == OrderItemReceiptStatus.AwaitingDelivery)
            throw new BadRequestException("Sản phẩm chưa được giao, chưa thể xác nhận đã nhận hàng.");

        if (item.ReceiptStatus == OrderItemReceiptStatus.Returned)
            throw new BadRequestException("Sản phẩm này đã được trả hết.");

        if (hasOpenAfterSale)
        {
            throw new BadRequestException(
                "Sản phẩm đang có yêu cầu trả/đổi chưa xử lý xong, chưa thể xác nhận đã nhận hàng.");
        }

        item.ReceiptStatus = OrderItemReceiptStatus.Confirmed;
        item.ReceiptConfirmedAt = now;
    }

    // Hết hạn mà không còn yêu cầu after-sale đang mở -> tự xác nhận.
    // After-sale bị từ chối/kiểm định không đạt: item chốt khi hết hạn hoặc ngay lúc xử lý
    // xong nếu đã quá hạn, tức max(giao + 5 ngày, lúc xử lý) (decision 8).
    public static bool TryAutoConfirm(OrderItem item, DateTime now, bool hasOpenAfterSale)
    {
        if (item.ReceiptStatus != OrderItemReceiptStatus.Delivered ||
            hasOpenAfterSale ||
            !item.AfterSalesDeadline.HasValue ||
            now < item.AfterSalesDeadline.Value)
        {
            return false;
        }

        item.ReceiptStatus = OrderItemReceiptStatus.AutoConfirmed;
        item.ReceiptConfirmedAt = now;
        return true;
    }

    // s15v: số còn yêu cầu đổi / trả được = đã mua − đã hủy tại quầy − đã đổi / trả (đang mở hoặc xong). Một chỗ cho online, quầy, tra đơn.
    public static int ReturnableQuantity(OrderItem item, int afterSalesQuantity) =>
        Math.Max(0, item.Quantity - item.CancelledQuantity - afterSalesQuantity);

    // Return đạt kiểm định: cộng số lượng đã trả, trả hết thì item thành Returned
    public static void RecordReturn(OrderItem item, int quantity)
    {
        if (quantity <= 0)
            throw new BadRequestException("Số lượng trả không hợp lệ.");

        if (item.ReturnedQuantity + quantity > item.Quantity)
            throw new BadRequestException("Số lượng trả vượt quá số lượng đã mua.");

        item.ReturnedQuantity += quantity;

        if (item.ReturnedQuantity == item.Quantity)
            item.ReceiptStatus = OrderItemReceiptStatus.Returned;
    }

    public static bool IsFinal(OrderItem item, bool hasOpenAfterSale)
    {
        return !hasOpenAfterSale &&
            item.ReceiptStatus is OrderItemReceiptStatus.Confirmed
                or OrderItemReceiptStatus.AutoConfirmed
                or OrderItemReceiptStatus.Returned;
    }

    // Lượt dùng promotion chỉ chốt khi mọi item nó áp lên đã chốt: trả hết tất cả -> Release,
    // còn giữ lại ít nhất 1 phần -> Consume (đổi hàng = giữ quyền lợi -> Consume).
    public static PromotionUsageDecision Decide(
        IReadOnlyCollection<OrderItem> coveredItems,
        ISet<int> orderItemIdsWithOpenAfterSale)
    {
        if (coveredItems.Count == 0)
            return PromotionUsageDecision.Keep;

        if (coveredItems.Any(x => !IsFinal(x, orderItemIdsWithOpenAfterSale.Contains(x.Id))))
            return PromotionUsageDecision.Keep;

        return coveredItems.All(x => x.ReturnedQuantity >= x.Quantity)
            ? PromotionUsageDecision.Release
            : PromotionUsageDecision.Consume;
    }
}

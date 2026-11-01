// Giá trị số đã lưu trong DB: chỉ THÊM vào cuối, không đổi thứ tự
public enum NotificationTypes
{
    OrderConfirmed,
    OrderProcessing,
    OrderShipping,
    OrderDelivered,
    OrderReviewed,
    ProductOnSales,
    OrderPlaced,
    OrderPaid,
    OrderCancelled,
    OrderCompleted,
    OrderRefunded,
    OrderNeedsConfirmation,
    PackingTaskAssigned,
    OrderPaymentExpired,
    ReportCreated,
    ReportResolved,
    CommentHidden,
    CancelRequestCreated,
    CancelRequestRejected,
    CancelRequestNeedsResolution,
    ShippingLabelNeedsReplacement,
    AfterSaleRequested,
    AfterSaleApproved,
    AfterSaleDeclined,
    AfterSaleClosed,
    AfterSaleCancelled,
    AfterSaleCompleted,
    AfterSaleReturnIncoming,
    AfterSaleReturnReceived,
    AfterSaleInspected,
    AfterSaleHandoverOverdue,
    AfterSaleHandoverExtended,
    AfterSalePaymentRequired,
    AfterSaleReadyToShip,
    RefundPending,
    RefundProcessing,
    RefundCompleted,
    RefundFailed,
    RefundReviewRequired,
    PaymentReviewRequired,
    CommentReplied,
    // P6 hóa đơn điện tử (thêm cuối: enum lưu dạng int)
    SalesInvoiceIssued,
    SalesInvoiceReviewRequired,
    SalesInvoiceAdjustmentRequired,
    // s15q hạng thành viên
    MembershipRankUpgraded,
    MembershipRankDowngraded,
    MembershipRankExpiring,
    LoyaltyPointsAdjusted,
    LoyaltyPointsExpiring,
    // s15v R3b: phiếu hẹn nhận hàng đổi tại cửa hàng
    ReplacementReadyForPickup,
    ReplacementPickupExpired,
    // s15v điều chuyển kho / bổ sung hàng / ngưỡng tồn
    StockTransferUpdated,
    ReplenishmentUpdated,
    LowStockAlert,
    // s15v CC1b: đơn online nhận tại cửa hàng đã sẵn sàng (kèm mã nhận hàng)
    StorePickupReady,
    // s15v CC1d: sắp hết hạn giữ / phiếu đóng không giao (hết hạn, cửa hàng hủy)
    StorePickupExpiring,
    StorePickupClosed,
    // s15v TD4: chuyển hoàn tự động bị chặn (thiếu số dư / vượt hạn mức)
    RefundPayoutBlocked,
    // s15v O3-2: đơn được cửa hàng đặt hộ (khách kiểm tra, báo sai nếu không phải mình)
    AssistedOrderPlaced,
    // s15v HH2: hàng khách chờ đã về cửa hàng
    BackInStockAvailable,
    // s15v E6e: hộ kinh doanh chạm ngưỡng doanh thu (cập nhật diện hóa đơn)
    InvoiceRevenueThreshold,
    // s15v F&B 1e-2: phiếu mua nhanh vượt hạn mức chờ Admin duyệt / Admin đã quyết định
    QuickPurchaseReviewPending,
    QuickPurchaseReviewed,
    // s15v F&B 1e-3: người ứng được hoàn / chuyển vốn góp / dòng bị đảo; khoản ứng quá hạn chưa hoàn
    ExpenseAdvanceUpdated,
    ExpenseAdvanceOverdue,
    // s15v F&B 1f: món còn ít phần (chạm ngưỡng)
    LowPortionsAlert,
    // s15v F&B 3a-2: lô sắp / đã hết hạn (module StockLots)
    StockLotsExpiryAlert,
    // s15v F&B 3b: phiếu kiểm kê chờ duyệt / đã duyệt hoặc không duyệt
    StocktakeReviewPending,
    StocktakeReviewed,
    // 2026-10-31: hãng báo sự cố với kiện (mất / hỏng / ngoại lệ); label đã mua quá hạn mà hãng chưa lấy hàng
    CarrierShipmentException,
    ShipmentPickupDelayed,
    // Hãng giao không thành công (khách + kho / Admin)
    OrderDeliveryFailed,
    // DF6: giao thất bại chưa ai xử lý
    FailedDeliveryUnhandled,
    ChatMessage,
    // OF1 b: chuyển khoản bán offline quá hạn chưa thấy tiền về (quản lý cửa hàng)
    PosOfflineTransferOverdue
}

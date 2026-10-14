public enum LabelPurchaseStatus
{
    Purchased,
    NotPurchased,
    Voided,
    NeedsReplacement,
    Failed,
    // Đã giành quyền mua và lưu ý định (external shipment/rate) trước khi gọi provider; chưa biết
    // kết quả cuối (đang gọi, provider lỗi mơ hồ, hoặc lưu DB thất bại sau khi provider đã bán label).
    // Chặn mua lại; xử lý bằng đối soát (PackingService.ReconcileLabelPurchaseAsync).
    PurchaseInProgress,
}

public static class LabelPurchaseStatusExtensions
{
    // Provider đã (hoặc có thể đã) bán label: chặn sửa shipment, hủy đơn, đổi địa chỉ, mua lại
    public static bool HoldsCarrierLabel(this LabelPurchaseStatus status) =>
        status is LabelPurchaseStatus.Purchased or LabelPurchaseStatus.PurchaseInProgress;
}

public interface IShippingProvider
{
    public string ShippingCode{get;}

    // Tuyến provider thực sự phục vụ (mã quốc gia ISO-2). Mặc định: không giới hạn.
    // Không suy ra khả năng phục vụ chỉ vì adapter tồn tại: provider phải tự khai báo.
    bool SupportsRoute(string fromCountryCode, string toCountryCode) => true;

    // Đủ cấu hình (credentials...) để gọi được. false → provider bị bỏ qua khi lấy rate.
    bool IsConfigured => true;

    // true: provider tạo shipment lúc báo giá và mua label theo id đó (EasyPost).
    // false: tạo đơn lúc mua label với mã tham chiếu do ta sinh (GHN).
    bool RequiresPreCreatedShipments => true;

    // Mã tham chiếu của 1 lần mua label cho 1 parcel (idempotency key gửi provider, lưu ở bước ý định
    // để đối soát). Mỗi lần mua có attempt riêng: GHN trả lại đơn cũ khi gửi lại mã đã dùng (kể cả đơn
    // đã hủy), nên mua lại sau khi void phải dùng mã mới.
    string BuildParcelReference(int orderWarehouseShipmentId, int parcelId, long attempt) =>
        $"OWS{orderWarehouseShipmentId}P{parcelId}A{attempt}";

    Task<ShippingRateResponse> GetShippingRatesAsync(
    CreateShippingRateDto request);
    Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(
    CreateShippingRateDto request);
    Task<LabelBoughtResult> BuyLabelAsync(
    BuyLabelRequest request,
    CancellationToken cancellationToken);
    Task<LabelBoughtResult> BuyMultiParcelLabelAsync(
    BuyLabelRequest request,
    CancellationToken cancellationToken);
    // Đối soát (chỉ đọc, không mua): parcel nào trong request đã có label ở provider
    Task<LabelBoughtResult> LookupPurchasedLabelsAsync(
    BuyLabelRequest request,
    CancellationToken cancellationToken);
   Task<VoidShippingPurchaseResult> VoidMultiShippingPurchaseAsync(
    ShippingPurchaseVoidRequest request,
    CancellationToken cancellationToken);
    Task<VoidShippingPurchaseResult> VoidSingleShippingPurchaseAsync(
    ShippingPurchaseVoidRequest request,
    CancellationToken cancellationToken);
}

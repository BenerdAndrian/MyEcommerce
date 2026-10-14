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

    // Mã tham chiếu ổn định của 1 parcel (idempotency key gửi provider, dùng để đối soát)
    string BuildParcelReference(int orderWarehouseShipmentId, int parcelId) =>
        $"OWS{orderWarehouseShipmentId}P{parcelId}";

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

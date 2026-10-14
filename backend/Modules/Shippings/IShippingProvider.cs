public interface IShippingProvider
{
    public string ShippingCode{get;}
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
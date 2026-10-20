// Provider từ chối báo giá vì địa chỉ người nhận không hợp lệ (vd. GHN TO_ADDRESS_CONFLICT: tên đường không thuộc
// phường/xã đã chọn). Không phụ thuộc provider: mỗi adapter tự ánh xạ mã lỗi của mình sang exception này;
// ShippingRateService chỉ báo lỗi riêng cho khách khi KHÔNG còn rate nào (provider khác vẫn báo giá được thì dùng tiếp).
public class ShippingAddressRejectedException(string providerCode, string providerReason)
    : InvalidOperationException($"{providerCode} từ chối địa chỉ người nhận: {providerReason}")
{
    public const string CustomerMessage =
        "Địa chỉ giao hàng không khớp với phường/xã đã chọn, vui lòng kiểm tra lại số nhà, tên đường và phường/xã.";

    public string ProviderCode { get; } = providerCode;
    public string ProviderReason { get; } = providerReason;
}

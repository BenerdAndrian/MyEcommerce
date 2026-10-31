// DF1 (design/failed-delivery.md): thao tác với hãng khi giao thất bại. Adapter nào hỗ trợ thì cài thêm interface này
// (mở rộng bằng cách thêm, không sửa IShippingProvider); hãng chưa hỗ trợ → service báo làm tại cổng hãng (fail closed).
public interface ICarrierFailedDeliveryActions
{
    string ProviderCode { get; }

    // Yêu cầu giao lại (GHN: switch-status/storing). Kết quả theo từng mã, best effort
    Task<IReadOnlyList<CarrierActionResult>> RequestRedeliveryAsync(IReadOnlyList<string> trackingCodes, string? providerShopId, CancellationToken cancellationToken);

    // Cho hoàn về người gửi (GHN: switch-status/return)
    Task<IReadOnlyList<CarrierActionResult>> RequestReturnAsync(IReadOnlyList<string> trackingCodes, string? providerShopId, CancellationToken cancellationToken);
}

public sealed record CarrierActionResult(string TrackingCode, bool Accepted, string? Message);

// s15v: điểm mở rộng cho cập nhật tracking của hãng (webhook EasyPost / GHN, đối soát) không thuộc kiện của đơn hàng.
// Mỗi loại vận đơn khác (điều chuyển kho, …) tự nhận diện mã vận đơn của mình; trả false = không phải của mình.
public interface ICarrierTrackingTarget
{
    Task<bool> TryApplyAsync(CarrierTrackingUpdate update, CancellationToken cancellationToken = default);
}

// Đối soát tracking (TrackingReconcileService) hỏi trạng thái đơn Lalamove (CHỈ ĐỌC); cùng cách ghi nhận với webhook
public sealed class LalamoveTrackingSource(LalamoveProvider lalamove) : ICarrierTrackingSource
{
    public string ProviderCode => LalamoveProvider.Code;

    public async Task<CarrierTrackingUpdate?> GetLatestAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
    {
        if (!lalamove.IsConfigured)
            return null;

        var order = await lalamove.GetOrderAsync(trackingNumber, cancellationToken);
        return order != null && LalamoveStatusMapper.Map(order) is { } status
            ? LalamoveStatusMapper.ToUpdate(trackingNumber, order, status, null)
            : null;
    }
}

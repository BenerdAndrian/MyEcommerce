// Đối soát tracking (TrackingReconcileService) hỏi trạng thái đơn GHN (CHỈ ĐỌC) bằng shop của kho; cùng cách ghi nhận với webhook
public sealed class GhnTrackingSource(GhnProvider ghn, ICarrierShopAccounts shops, ILogger<GhnTrackingSource> logger) : ICarrierTrackingSource
{
    public string ProviderCode => GhnProvider.Code;

    public async Task<CarrierTrackingUpdate?> GetLatestAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
    {
        if (!ghn.IsConfigured)
            return null;

        // Shop GHN của kho (nếu có), không thì shop mặc định GHN:ShopId
        var shopId = await shops.ShopIdForWarehouseAsync(GhnProvider.Code, warehouseId, cancellationToken);
        var detail = await ghn.GetOrderDetailAsync(trackingNumber, shopId, cancellationToken);
        if (detail?.Status == null)
            return null;

        var status = GhnStatusMapper.Map(detail.Status);
        if (status == null)
            return null;
        if (GhnStatusMapper.NeedsManualHandling(detail.Status))
            logger.LogWarning("GHN: đơn {OrderCode} ở trạng thái {Status}, cần xử lý thủ công.", trackingNumber, detail.Status);

        return GhnStatusMapper.ToUpdate(trackingNumber, detail.Status, status.Value, detail.UpdatedDate);
    }
}

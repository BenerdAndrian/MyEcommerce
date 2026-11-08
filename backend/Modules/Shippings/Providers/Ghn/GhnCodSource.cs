// Đối soát tiền thu hộ (CodReconcileService) đọc chi tiết đơn GHN (CHỈ ĐỌC): số tiền, đã thu / đã chuyển về shop + ngày
public sealed class GhnCodSource(GhnProvider ghn, ICarrierShopAccounts shops) : ICarrierCodSource
{
    public string ProviderCode => GhnProvider.Code;

    public async Task<CarrierCodStatus?> GetAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
    {
        if (!ghn.IsConfigured)
            return null;
        var shopId = await shops.ShopIdForWarehouseAsync(GhnProvider.Code, warehouseId, cancellationToken);
        var detail = await ghn.GetOrderDetailAsync(trackingNumber, shopId, cancellationToken);
        return detail == null
            ? null
            : new CarrierCodStatus(detail.CodAmount, detail.IsCodCollected, CodReconcileRules.CarrierDate(detail.CodCollectDate),
                detail.IsCodTransferred, CodReconcileRules.CarrierDate(detail.CodTransferDate));
    }
}

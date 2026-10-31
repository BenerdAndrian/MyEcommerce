// Trả hàng do khách (CM7): nhãn trả hàng chỉ mua khi tiền hoàn + phần khách đã trả đủ phí thật (shop không bù)
public sealed class CustomerPaidReturnLabelGuard(IAfterSaleLogisticsService logistics) : IAfterSaleLabelPurchaseGuard
{
    public Task EnsureCanBuyAsync(OrderWarehouseShipment shipment, decimal rate, string currency, CancellationToken cancellationToken) =>
        shipment is { AftersaleId: { } afterSaleId, AfterSalePurpose: AfterSaleShipmentPurpose.Return }
            ? logistics.EnsureReturnLabelCoveredAsync(afterSaleId, rate, currency, cancellationToken)
            : Task.CompletedTask;
}

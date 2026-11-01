// Phí ship do khách chịu (trả hàng CM7, đổi hàng vì đổi ý — ExchangeShippingRules): nhãn chỉ mua khi phần của khách đã trả đủ (shop không bù)
public sealed class CustomerPaidReturnLabelGuard(IAfterSaleLogisticsService logistics) : IAfterSaleLabelPurchaseGuard
{
    public Task EnsureCanBuyAsync(OrderWarehouseShipment shipment, ShippingRateResultClassified rate, CancellationToken cancellationToken) =>
        shipment switch
        {
            { AftersaleId: { } id, AfterSalePurpose: AfterSaleShipmentPurpose.Return } =>
                logistics.EnsureReturnLabelCoveredAsync(id, rate.Rate, rate.Currency, cancellationToken),
            { AftersaleId: { } id, AfterSalePurpose: AfterSaleShipmentPurpose.Replacement } =>
                logistics.EnsureReplacementLabelCoveredAsync(id, shipment.Id, rate, cancellationToken),
            _ => Task.CompletedTask
        };
}

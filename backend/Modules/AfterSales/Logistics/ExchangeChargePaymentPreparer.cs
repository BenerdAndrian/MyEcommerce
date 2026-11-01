// Khách mở link trả khoản thu gộp đổi hàng → báo phí quá hạn thì báo lại theo giá hãng hiện tại (AfterSales.ExchangeQuoteValidHours)
public sealed class ExchangeChargePaymentPreparer(IAfterSaleLogisticsService logistics) : IAfterSalePaymentPreparer
{
    public Task PrepareAsync(int afterSaleId, CancellationToken cancellationToken) =>
        logistics.RefreshExchangeChargeIfStaleAsync(afterSaleId, cancellationToken);
}

public interface IShippingProvider
{
    public string ShippingCode{get;}
    Task<List<ShippingRateResult>> GetShippingRatesAsync(CreateShippingRateDto dto);
    Task<List<ShippingRateResult>> GetMultiParcelShippingRatesAsync(
    CreateShippingRateDto request);
}
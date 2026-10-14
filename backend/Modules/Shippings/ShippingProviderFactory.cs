public interface IShippingProviderFactory
{
    IShippingProvider Get(string shippingCode);
}

public class ShippingProviderFactory : IShippingProviderFactory
{
    private readonly IEnumerable<IShippingProvider> _providers;

    public ShippingProviderFactory(
        IEnumerable<IShippingProvider> providers)
    {
        _providers = providers;
    }

    public IShippingProvider Get(string shippingCode)
    {
        var provider = _providers.FirstOrDefault(
            x => x.ShippingCode == shippingCode);

        if (provider == null)
            throw new Exception(
                $"Shipping provider '{shippingCode}' not found.");

        return provider;
    }
}

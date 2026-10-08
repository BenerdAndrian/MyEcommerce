public class GeoCodingProviderFactory
{
    private readonly IEnumerable<IGeoCodingProvider> _providers;

    public GeoCodingProviderFactory(
        IEnumerable<IGeoCodingProvider> providers)
    {
        _providers = providers;
    }


    public IGeoCodingProvider Get(string providerCode)
    {
        var provider = _providers.FirstOrDefault(
            x => x.GeoCodingProviderCode.Equals(
                providerCode,
                StringComparison.OrdinalIgnoreCase));

        if (provider == null)
            throw new InvalidOperationException(
                $"Geocoding provider '{providerCode}' not found.");

        return provider;
    }
}
using Microsoft.Extensions.Options;

// Section "Payments:Cod" (decision 11): COD chỉ bật cho thị trường + đơn vị vận chuyển được
// cấu hình là hỗ trợ thu hộ (và có quy trình đối soát tiền thu hộ). Không cấu hình provider
// nào -> COD tắt, không mặc định cho mọi nước. Điều kiện đầy đủ của một đơn (hãng từng kiện, hạn mức,
// khách bom hàng) ở ICodEligibility (design/cod.md).
public class CodOptions
{
    public const string SectionName = "Payments:Cod";

    // Mã quốc gia ISO 3166-1 alpha-2 của địa chỉ giao
    public List<string> Countries { get; set; } = ["VN"];

    // Mã provider vận chuyển (IShippingProvider.ProviderCode) có thu hộ + đối soát
    public List<string> ShippingProviders { get; set; } = [];
}

public interface ICodAvailabilityPolicy
{
    // Thị trường của địa chỉ giao có COD và có ít nhất một hãng thu hộ được cấu hình
    bool IsAvailable(string? countryCode);

    // Hãng này thu hộ được (kiện của đơn COD phải đi hãng đó)
    bool SupportsProvider(string? providerCode);
}

public class CodAvailabilityPolicy(IOptions<CodOptions> options) : ICodAvailabilityPolicy
{
    private readonly CodOptions _options = options.Value;

    public bool IsAvailable(string? countryCode)
    {
        var country = (countryCode ?? string.Empty).Trim();
        return country.Length > 0 &&
            _options.Countries.Any(x => string.Equals(x.Trim(), country, StringComparison.OrdinalIgnoreCase)) &&
            _options.ShippingProviders.Any(x => !string.IsNullOrWhiteSpace(x));
    }

    public bool SupportsProvider(string? providerCode) =>
        !string.IsNullOrWhiteSpace(providerCode) &&
        _options.ShippingProviders.Any(x => string.Equals(x.Trim(), providerCode.Trim(), StringComparison.OrdinalIgnoreCase));
}

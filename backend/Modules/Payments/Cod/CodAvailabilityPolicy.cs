using es;
using Microsoft.Extensions.Options;

// Section "Payments:Cod" (decision 11): COD chỉ bật cho thị trường + đơn vị vận chuyển được
// cấu hình là hỗ trợ thu hộ (và có quy trình đối soát tiền thu hộ). Không cấu hình provider
// nào -> COD tắt, không mặc định cho mọi nước.
public class CodOptions
{
    public const string SectionName = "Payments:Cod";

    // Mã quốc gia ISO 3166-1 alpha-2 của địa chỉ giao
    public List<string> Countries { get; set; } = ["VN"];

    // Mã provider vận chuyển (ShippingProviderFactory) có thu hộ + đối soát
    public List<string> ShippingProviders { get; set; } = [];
}

public interface ICodAvailabilityPolicy
{
    bool IsAvailable(string? countryCode, string shippingProvider = CodAvailabilityPolicy.DefaultShippingProvider);

    // Ném BadRequest nếu phương thức là COD mà địa chỉ/provider không hỗ trợ
    void EnsureAllowed(PaymentMethods paymentMethod, string? countryCode, string shippingProvider = CodAvailabilityPolicy.DefaultShippingProvider);
}

public class CodAvailabilityPolicy : ICodAvailabilityPolicy
{
    // Hiện mọi rate/label đều qua EasyPost (ShippingRateService)
    public const string DefaultShippingProvider = "EasyPost";

    private readonly CodOptions _options;

    public CodAvailabilityPolicy(IOptions<CodOptions> options)
    {
        _options = options.Value;
    }

    public bool IsAvailable(string? countryCode, string shippingProvider = DefaultShippingProvider)
    {
        var country = (countryCode ?? string.Empty).Trim();

        return country.Length > 0 &&
            _options.Countries.Any(x => string.Equals(x.Trim(), country, StringComparison.OrdinalIgnoreCase)) &&
            _options.ShippingProviders.Any(x => string.Equals(x.Trim(), shippingProvider, StringComparison.OrdinalIgnoreCase));
    }

    public void EnsureAllowed(PaymentMethods paymentMethod, string? countryCode, string shippingProvider = DefaultShippingProvider)
    {
        if (paymentMethod.PaymentMethodType == PaymentMethodType.Cod &&
            !IsAvailable(countryCode, shippingProvider))
        {
            throw new BadRequestException(
                "Thanh toán khi nhận hàng (COD) không hỗ trợ cho địa chỉ giao này, vui lòng chọn thanh toán online.");
        }
    }
}

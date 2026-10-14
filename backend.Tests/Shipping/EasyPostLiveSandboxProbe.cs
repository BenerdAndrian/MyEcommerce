using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Xunit.Abstractions;

namespace backend.Tests.Shipping;

// GỌI API EASYPOST THẬT (test mode). Chỉ chạy khi EASYPOST_LIVE_TEST=1. Chỉ lấy rate (tạo shipment test,
// miễn phí); KHÔNG mua label. Key đọc từ user-secrets của backend, bắt buộc là test key (EZTK...),
// không in ra. Dùng để kiểm tra kết nối, deserialize response thật và độ phủ tuyến VN nội địa.
public class EasyPostLiveSandboxProbe(ITestOutputHelper output)
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";

    private sealed class CaptureHandler : DelegatingHandler
    {
        public string? LastError { get; private set; }

        public CaptureHandler() : base(new HttpClientHandler()) { }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                LastError = $"{(int)response.StatusCode} {body[..Math.Min(400, body.Length)]}";
            }
            return response;
        }
    }

    public static IEnumerable<object[]> Routes() =>
    [
        // Địa chỉ ví dụ trong tài liệu EasyPost (doanh nghiệp, công khai)
        ["US domestic",
            new Address { Street = "417 Montgomery Street", FirstUnitLocation = "CA", SecondUnitLocation = "San Francisco", Zip = "94104", Country = "US" },
            new Address { Street = "179 N Harbor Dr", FirstUnitLocation = "CA", SecondUnitLocation = "Redondo Beach", Zip = "90277", Country = "US" }],
        // Địa chỉ kho/khách trong seed demo
        ["VN domestic (seed warehouse → seed customer)",
            new Address { Street = "Quận 7", FirstUnitLocation = "Ho Chi Minh", SecondUnitLocation = "Quận 7", Zip = "700000", Country = "VN" },
            new Address { Street = "Cầu Giấy", FirstUnitLocation = "Ha Noi", SecondUnitLocation = "Cầu Giấy", Zip = "100000", Country = "VN" }],
    ];

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Test_mode_rates(string route, Address from, Address to)
    {
        if (Environment.GetEnvironmentVariable("EASYPOST_LIVE_TEST") != "1")
            return;

        var key = new ConfigurationBuilder()
            .AddUserSecrets(BackendUserSecretsId)
            .Build()["EasyPost:ApiKey"];

        Assert.False(string.IsNullOrWhiteSpace(key), "EasyPost:ApiKey missing in user-secrets");
        Assert.True(key!.StartsWith("EZTK", StringComparison.Ordinal), "Refusing to call EasyPost with a non-test key");

        var handler = new CaptureHandler();
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.easypost.com/v2/"),
            Timeout = TimeSpan.FromSeconds(30)
        };
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(key + ":")));

        var provider = new EasyPostProvider(client);
        try
        {
            var response = await provider.GetShippingRatesAsync(new CreateShippingRateDto
            {
                FromAddress = from,
                ToAddress = to,
                ParcelSpec = [new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m }]
            });

            output.WriteLine($"{route}: shipment={(response.Shipments.FirstOrDefault()?.ShipmentId?.Length > 0 ? "created" : "none")} rates={response.Rates.Count}");
            foreach (var rate in response.Rates.OrderBy(x => x.Rate))
                output.WriteLine($"  {rate.Carrier} {rate.Service}: {rate.Rate} {rate.Currency} days={rate.DeliveryDays?.ToString() ?? "-"}");
        }
        catch (Exception ex)
        {
            output.WriteLine($"{route}: FAILED {ex.GetType().Name}: {ex.Message} | provider: {handler.LastError ?? "-"}");
            throw;
        }
    }
}

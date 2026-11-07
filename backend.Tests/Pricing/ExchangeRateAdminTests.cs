using System.Net;
using System.Text;
using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Pricing;

// s15j: tỷ giá Admin nhập tay (api/admin/exchange-rates: chỉ thêm, lịch sử giữ nguyên) và adapter ExchangeRate-API
// (open.er-api.com) với HttpMessageHandler giả — KHÔNG gọi mạng. JSON theo tài liệu "Open Access" của nhà cung cấp.
public class ExchangeRateAdminTests
{
    private static IExchangeRateService Rates(IServiceProvider sp) => sp.GetRequiredService<IExchangeRateService>();

    private static CreateExchangeRateDto Dto(string from = "usd", string to = "vnd", decimal rate = 25_000m, string source = "Ngân hàng (test)") =>
        new() { FromCurrency = from, ToCurrency = to, Rate = rate, Source = source };

    [Fact]
    public async Task Admin_appends_rates_with_validated_codes_and_reads_the_history_newest_first()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        var first = await app.RunAsync(sp => Rates(sp).CreateAsync(Dto()));
        Assert.Equal(("USD", "VND", 1), (first.FromCurrency, first.ToCurrency, first.CreatedByUserId));
        var adminName = await TestFixtures.UserNameAsync(app, 1);
        Assert.Equal(adminName, first.CreatedByUserName);
        await app.RunAsync(sp => Rates(sp).CreateAsync(Dto(rate: 25_100m)));

        foreach (var bad in new[] { Dto(from: "US"), Dto(to: "V1D"), Dto(to: "usd"), Dto(rate: 0), Dto(source: " ") })
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Rates(sp).CreateAsync(bad)));

        var history = await app.RunAsync(sp => Rates(sp).GetHistoryAsync("usd", "vnd", 0));
        Assert.Single(history);   // take kẹp tối thiểu 1
        Assert.Equal(adminName, history[0].CreatedByUserName);   // màn hình hiện tên người nhập, không chỉ #id
        Assert.Equal(2, (await app.RunAsync(sp => Rates(sp).GetHistoryAsync(null, null, 50))).Count);
    }

    private sealed class StubHandler(HttpStatusCode status, string json) : HttpMessageHandler
    {
        public string? Path { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private static (OpenErApiExchangeRateProvider Provider, StubHandler Handler) Provider(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new StubHandler(status, json);
        return (new OpenErApiExchangeRateProvider(new HttpClient(handler) { BaseAddress = new Uri("https://open.er-api.test/v6/") }), handler);
    }

    [Fact]
    public async Task Provider_reads_the_pair_and_the_update_time()
    {
        var (provider, handler) = Provider("""{ "result": "success", "base_code": "USD", "time_last_update_unix": 1760918400, "rates": { "USD": 1, "VND": 26350.5 } }""");

        var rate = await provider.FetchAsync("USD", "VND", default);

        Assert.Equal(("USD", "VND", 26350.5m), (rate.FromCurrency, rate.ToCurrency, rate.Rate));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1760918400).UtcDateTime, rate.EffectiveAt);
        Assert.Equal("/v6/latest/USD", handler.Path);
    }

    [Theory]
    [InlineData("""{ "result": "error", "error-type": "unsupported-code" }""")]
    [InlineData("""{ "result": "success", "base_code": "EUR", "time_last_update_unix": 1, "rates": { "VND": 1 } }""")]
    [InlineData("""{ "result": "success", "base_code": "USD", "time_last_update_unix": 1, "rates": { "EUR": 1 } }""")]
    public async Task Invalid_responses_are_refused(string json)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Provider(json).Provider.FetchAsync("USD", "VND", default));
    }

    [Fact]
    public async Task Http_errors_surface_to_the_refresh_service()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => Provider("{}", HttpStatusCode.ServiceUnavailable).Provider.FetchAsync("USD", "VND", default));
    }
}

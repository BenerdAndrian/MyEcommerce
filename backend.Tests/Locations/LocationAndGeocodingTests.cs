using System.Net;
using Application.Common.Geocoding;
using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using Infrastructure.Geocoding.Mapbox;
using Infrastructure.Geocoding.Preview;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Locations;

// Locations (coverage s15f, 41.5 % trước): adapter Mapbox (URL, đọc kết quả, độ tin cậy, lỗi), preview địa chỉ (gợi ý,
// không chặn khách khi provider lỗi), Haversine, danh sách tỉnh / phường theo quốc gia.
public class LocationAndGeocodingTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }

    private static MapboxGeocodingService Mapbox(Handler handler, string? token = "pk.test") =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.mapbox.com/") },
            Options.Create(new MapboxOptions { AccessToken = token!, Limit = 50, Autocomplete = false, Permanent = true }));

    private static string Feature(double lon, double lat, string? confidence, string? accuracy)
    {
        static string Json(string? value) => value == null ? "null" : "\"" + value + "\"";
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return "{\"features\":[{\"type\":\"Feature\",\"geometry\":{\"coordinates\":[" + lon.ToString(inv) + "," + lat.ToString(inv) + "]},"
            + "\"properties\":{\"coordinates\":{\"accuracy\":" + Json(accuracy) + "},\"match_code\":{\"confidence\":" + Json(confidence) + "}}}]}";
    }

    private static readonly GeoCodingAddress Address = new()
        { CountryCode = "VN", AddressNumber = "12", Street = "Lê Lợi & Hai Bà", Ward = "Phường Bến Nghé", Province = "Hồ Chí Minh" };

    [Fact]
    public async Task Mapbox_builds_an_encoded_structured_query_and_reads_lon_lat_order()
    {
        var handler = new Handler(HttpStatusCode.OK, Feature(106.7, 10.77, "exact", "rooftop"));
        var location = await Mapbox(handler).GeocodeAsync(Address);

        var query = handler.RequestUri!.Query;
        Assert.StartsWith("https://api.mapbox.com/search/geocode/v6/forward?", handler.RequestUri.ToString());
        Assert.Contains("country=VN", query);
        Assert.Contains("street=" + Uri.EscapeDataString("Lê Lợi & Hai Bà"), query);   // & không cắt query
        Assert.Contains("limit=10", query);                                               // kẹp 1..10
        Assert.Contains("access_token=pk.test", query);
        Assert.DoesNotContain("district=", query);                                        // trường trống không gửi

        Assert.NotNull(location);
        Assert.Equal((10.77, 106.7, GeoCodingProvider.Mapbox, true), (location!.Latitude, location.Longitude, location.Provider, location.IsReliable));
    }

    [Theory]
    [InlineData("high", "parcel", true)]
    [InlineData("medium", "rooftop", false)]
    [InlineData("exact", "interpolated", false)]
    [InlineData("exact", "approximate", false)]
    [InlineData(null, null, false)]
    public async Task Mapbox_reliability_needs_good_confidence_and_accuracy(string? confidence, string? accuracy, bool reliable) =>
        Assert.Equal(reliable, (await Mapbox(new Handler(HttpStatusCode.OK, Feature(1, 2, confidence, accuracy))).GeocodeAsync(Address))!.IsReliable);

    [Fact]
    public async Task Mapbox_no_result_and_errors()
    {
        Assert.Null(await Mapbox(new Handler(HttpStatusCode.NotFound, "{}")).GeocodeAsync(Address));
        Assert.Null(await Mapbox(new Handler(HttpStatusCode.OK, """{"features":[]}""")).GeocodeAsync(Address));
        Assert.Null(await Mapbox(new Handler(HttpStatusCode.OK, """{"features":[{"geometry":{"coordinates":[1]},"properties":{}}]}""")).GeocodeAsync(Address));
        await Assert.ThrowsAsync<HttpRequestException>(() => Mapbox(new Handler(HttpStatusCode.InternalServerError, "{}")).GeocodeAsync(Address));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Mapbox(new Handler(HttpStatusCode.OK, "{}"), token: " ").GeocodeAsync(Address));
        await Assert.ThrowsAsync<ArgumentException>(() => Mapbox(new Handler(HttpStatusCode.OK, "{}")).GeocodeAsync(new GeoCodingAddress { CountryCode = "" }));
    }

    private sealed class FakeProvider(Func<GeoCodingAddress, GeoLocation?> result) : IGeoCodingProvider
    {
        public string GeoCodingProviderCode => GeocodingProviderCodes.Mapbox;
        public GeoCodingAddress? Last { get; private set; }

        public Task<GeoLocation?> GeocodeAsync(GeoCodingAddress address, CancellationToken cancellationToken = default)
        {
            Last = address;
            return Task.FromResult(result(address));
        }
    }

    private static AddressGeocodingService Service(IServiceProvider sp, IGeoCodingProvider provider, InMemoryRedisService redis) =>
        new(new GeoCodingProviderFactory([provider]), new RedisGeocodingPreviewStore(redis), Options.Create(new GeocodingOptions()),
            sp.GetRequiredService<IBaseRepository<es.Countries>>(), sp.GetRequiredService<IProvinceRepository>(), sp.GetRequiredService<IWardRepository>(),
            NullLogger<AddressGeocodingService>.Instance);

    private static async Task<(int ProvinceId, int WardId)> AddLocationsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        var province = new es.Province { CountryId = 243, FullName = "Thành phố Hồ Chí Minh" };
        var other = new es.Province { CountryId = 1, FullName = "Oranjestad" };
        db.AddRange(province, other);
        await db.SaveChangesAsync();
        var ward = new es.Ward { ProvinceId = province.Id, FullName = "Phường Sài Gòn" };
        db.AddRange(ward, new es.Ward { ProvinceId = province.Id, FullName = "Phường Bến Thành" }, new es.Ward { ProvinceId = other.Id, FullName = "Noord" });
        await db.SaveChangesAsync();
        return (province.Id, ward.Id);
    }

    [Fact]
    public async Task Preview_maps_ids_to_names_stores_a_token_and_asks_for_confirmation_when_unreliable()
    {
        await using var app = new AppHarness();
        var (provinceId, wardId) = await AddLocationsAsync(app);
        var provider = new FakeProvider(a => new GeoLocation { Latitude = 10.77, Longitude = 106.7, Provider = GeoCodingProvider.Mapbox, IsReliable = a.Street == "Lê Lợi" });

        var preview = await app.RunAsync(sp => Service(sp, provider, app.Redis).PreviewAsync(new PreviewAddressDto
            { CountryId = 243, ProvinceId = provinceId, WardId = wardId, Street = "Lê Lợi", AddressNumber = "12" }));
        Assert.Equal(("VN", "Thành phố Hồ Chí Minh", "Phường Sài Gòn"), (provider.Last!.CountryCode, provider.Last.Province, provider.Last.Ward));
        Assert.Equal((false, GeoCodingProvider.Mapbox, 10.77), (preview.NeedsConfirmation, preview.Provider!.Value, preview.Latitude!.Value));
        var stored = await app.RunAsync(sp => Service(sp, provider, app.Redis).GetAsync(preview.PreviewToken));
        Assert.Equal((10.77, true), (stored!.Latitude!.Value, stored.IsReliable));
        await app.RunAsync(sp => Service(sp, provider, app.Redis).DeleteAsync(preview.PreviewToken));
        Assert.Null(await app.RunAsync(sp => Service(sp, provider, app.Redis).GetAsync(preview.PreviewToken)));

        var unsure = await app.RunAsync(sp => Service(sp, provider, app.Redis).PreviewAsync(new PreviewAddressDto { CountryId = 243, Street = "Hẻm không tên" }));
        Assert.True(unsure.NeedsConfirmation);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Service(sp, provider, app.Redis).PreviewAsync(new PreviewAddressDto { CountryId = 999999 })));
    }

    [Fact]
    public async Task Preview_never_blocks_the_customer_when_the_provider_fails()
    {
        await using var app = new AppHarness();
        // Provider thật của harness: Mapbox chưa có token → trước đây 500, nay "cần xác nhận" (khách chọn trên bản đồ)
        var preview = await app.RunAsync(sp => sp.GetRequiredService<IAddressGeoCodingService>().PreviewAsync(new PreviewAddressDto { CountryId = 243, Street = "Lê Lợi" }));
        Assert.True(preview.NeedsConfirmation);
        Assert.Null(preview.Latitude);
        Assert.NotEqual(Guid.Empty, preview.PreviewToken);

        var down = new FakeProvider(_ => throw new HttpRequestException("mapbox down"));
        Assert.True((await app.RunAsync(sp => Service(sp, down, app.Redis).PreviewAsync(new PreviewAddressDto { CountryId = 243 }))).NeedsConfirmation);
    }

    [Fact]
    public void Haversine_distance()
    {
        // Hà Nội ↔ TP.HCM ≈ 1 140 km đường chim bay
        var km = GeoDistanceCalculator.HaversineDistanceKm(21.0285, 105.8542, 10.7769, 106.7009)!.Value;
        Assert.InRange(km, 1130, 1150);
        Assert.Equal(0, GeoDistanceCalculator.HaversineDistanceKm(10, 106, 10, 106)!.Value, 6);
        Assert.Null(GeoDistanceCalculator.HaversineDistanceKm(null, 106, 10, 106));
    }

    [Fact]
    public async Task Provinces_and_wards_are_listed_per_country_in_name_order()
    {
        await using var app = new AppHarness();
        var (provinceId, _) = await AddLocationsAsync(app);
        var locations = (IServiceProvider sp) => sp.GetRequiredService<ILocationService>();

        Assert.Contains(await app.RunAsync(sp => locations(sp).GetAllCountriesAsync()), c => c.CountryId == 243 && c.FullName == "Vietnam");
        Assert.Equal(["Thành phố Hồ Chí Minh"], (await app.RunAsync(sp => locations(sp).Get1stLocations(243))).Select(x => x.FirstUnitLocationName));
        var wards = await app.RunAsync(sp => locations(sp).Get2ndLocations(243, provinceId));
        Assert.Equal(["Phường Bến Thành", "Phường Sài Gòn"], wards.Select(x => x.SecondUnitLocationName));
        Assert.Empty(await app.RunAsync(sp => locations(sp).Get2ndLocations(1, provinceId)));   // tỉnh không thuộc quốc gia trên route
    }
}

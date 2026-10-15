using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace backend.Tests.Shipping;

// GỌI API GHN STAGING THẬT. Chỉ chạy khi GHN_LIVE_TEST=1. CHỈ ĐỌC: master data địa chỉ 2 cấp + Preview
// Order (dry-run, GHN không tạo đơn). KHÔNG tạo/hủy đơn. Token/ShopId đọc từ user-secrets của backend,
// không in ra; từ chối chạy nếu BaseUrl không phải staging (dev-online-gateway.ghn.vn).
public class GhnLiveStagingProbe(ITestOutputHelper output)
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";
    private const string StagingBase = "https://dev-online-gateway.ghn.vn/shiip/public-api/";

    private static GhnOptions? LoadOptions()
    {
        var config = new ConfigurationBuilder().AddUserSecrets(BackendUserSecretsId).Build();
        var options = config.GetSection(GhnOptions.SectionName).Get<GhnOptions>() ?? new GhnOptions();
        return options.IsConfigured ? options : null;
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, GhnOptions options, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Token", options.TokenApi);
        request.Headers.TryAddWithoutValidation("ShopId", options.ShopId);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{path}: HTTP {(int)response.StatusCode}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    [Fact]
    public async Task Staging_master_data_and_preview_quote_for_a_new_address_route()
    {
        if (Environment.GetEnvironmentVariable("GHN_LIVE_TEST") != "1")
            return;

        var options = LoadOptions();
        Assert.True(options != null, "GHN:TokenApi / GHN:ShopId missing in user-secrets");
        options!.BaseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? StagingBase : options.BaseUrl;
        Assert.True(options.BaseUrl.StartsWith("https://dev-online-gateway.ghn.vn/", StringComparison.Ordinal),
            "Refusing to call a non-staging GHN endpoint");

        using var client = new HttpClient { BaseAddress = new Uri(options.BaseUrl), Timeout = TimeSpan.FromSeconds(30) };

        // 1. Tỉnh/thành mô hình 2 cấp
        var provinces = (await GetAsync(client, options, "v3/master-data/province/all?offset=0&limit=200"))
            .GetProperty("data").EnumerateArray().ToList();
        output.WriteLine($"provinces (new model): {provinces.Count}");
        Assert.True(provinces.Count >= 30);

        JsonElement Province(string name) => provinces.First(p =>
            p.GetProperty("name").GetString() == name ||
            p.GetProperty("extension_names").EnumerateArray().Any(x => x.GetString() == name.ToLowerInvariant()));

        var hcm = Province("Hồ Chí Minh");
        var hn = Province("Hà Nội");

        async Task<JsonElement> FirstActiveWardAsync(JsonElement province)
        {
            var wards = (await GetAsync(client, options, $"v3/master-data/ward/all-by-province-id?province_id={province.GetProperty("_id").GetInt32()}&offset=0&limit=200"))
                .GetProperty("data").EnumerateArray().ToList();
            output.WriteLine($"{province.GetProperty("name").GetString()}: {wards.Count} wards");
            return wards.First(w => w.GetProperty("status").GetInt32() == 1);
        }

        var fromWard = await FirstActiveWardAsync(hcm);
        var toWard = await FirstActiveWardAsync(hn);

        // 2. Báo giá qua adapter thật (Preview Order, không tạo đơn)
        var provider = new GhnProvider(client, Options.Create(options), TimeProvider.System, NullLogger<GhnProvider>.Instance);

        var response = await provider.GetShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = new Address
            {
                Street = "Kho test",
                SecondUnitLocation = fromWard.GetProperty("name").GetString()!,
                FirstUnitLocation = hcm.GetProperty("name").GetString()!,
                Country = "VN",
                ContactName = "Kho test"
            },
            ToAddress = new Address
            {
                Street = "Địa chỉ test",
                SecondUnitLocation = toWard.GetProperty("name").GetString()!,
                FirstUnitLocation = hn.GetProperty("name").GetString()!,
                Country = "VN",
                ContactName = "Khach test",
                ContactPhone = "0987654321"
            },
            ParcelSpec = [new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m }]
        });

        var rate = Assert.Single(response.Rates);
        output.WriteLine($"preview HCM→HN 500g: {rate.Rate} {rate.Currency}, {rate.DeliveryDays} day(s), {rate.Service}");
        Assert.True(rate.Rate > 0);
        Assert.Equal("VND", rate.Currency);
    }

    // Chẩn đoán TO_ADDRESS_CONFLICT: cùng phường/tỉnh, đổi phần chữ của địa chỉ (Preview Order, không tạo đơn)
    [Fact]
    public async Task Preview_address_text_variants()
    {
        if (Environment.GetEnvironmentVariable("GHN_LIVE_TEST") != "1" || Environment.GetEnvironmentVariable("GHN_PROBE_ADDRESS") != "1")
            return;

        var options = LoadOptions()!;
        options.BaseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? StagingBase : options.BaseUrl;
        Assert.StartsWith("https://dev-online-gateway.ghn.vn/", options.BaseUrl);
        using var client = new HttpClient { BaseAddress = new Uri(options.BaseUrl), Timeout = TimeSpan.FromSeconds(30) };
        var provider = new GhnProvider(client, Options.Create(options), TimeProvider.System, NullLogger<GhnProvider>.Instance);
        var from = new Address { Street = Environment.GetEnvironmentVariable("GHN_PROBE_FROM") ?? "Quận 7, TP. Hồ Chí Minh", SecondUnitLocation = "Phường Tân Hưng", FirstUnitLocation = "Thành phố Hồ Chí Minh", Country = "VN", ContactName = "Kho" };

        var cases = new (string Street, string Ward, string Province)[]
        {
            ("8 Hàng Bài", "Phường Hoàn Kiếm", "Thành phố Hà Nội"),
            ("8 Hang Bai", "Phường Hoàn Kiếm", "Thành phố Hà Nội"),
            ("Số 8", "Phường Hoàn Kiếm", "Thành phố Hà Nội"),
            ("8 Hàng Bài", "Phường Cửa Nam", "Thành phố Hà Nội"),
            ("12 Lê Lợi", "Phường Bến Thành", "Thành phố Hồ Chí Minh"),
            ("45 Bạch Đằng", "Phường Hải Châu", "Thành phố Đà Nẵng"),
        };
        foreach (var (street, ward, province) in cases)
        {
            try
            {
                var r = await provider.GetShippingRatesAsync(new CreateShippingRateDto
                {
                    FromAddress = from,
                    ToAddress = new Address { Street = street, SecondUnitLocation = ward, FirstUnitLocation = province, Country = "VN", ContactName = "Khach", ContactPhone = "0987654321" },
                    ParcelSpec = [new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m }]
                });
                output.WriteLine($"{street} | {ward} | {province}: {r.Rates.FirstOrDefault()?.Rate}");
            }
            catch (Exception e)
            {
                output.WriteLine($"{street} | {ward} | {province}: {e.GetType().Name} {e.Message}");
            }
        }
    }

    // Bảng Provinces/Wards của ta (vietnam_locations.json) có khớp tên chuẩn GHN (mô hình mới) không:
    // GhnProvider gửi tên tỉnh đã bỏ tiền tố + tên phường như lưu. Chỉ đọc master data staging.
    [Fact]
    public async Task Stored_location_names_match_ghn_new_model_names()
    {
        if (Environment.GetEnvironmentVariable("GHN_LIVE_TEST") != "1")
            return;

        var options = LoadOptions()!;
        options.BaseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? StagingBase : options.BaseUrl;
        Assert.StartsWith("https://dev-online-gateway.ghn.vn/", options.BaseUrl);
        using var client = new HttpClient { BaseAddress = new Uri(options.BaseUrl), Timeout = TimeSpan.FromSeconds(30) };

        var ours = JsonDocument.Parse(await File.ReadAllTextAsync(
                Path.Combine(AppContext.BaseDirectory, "Data", "Seed", "SeedDatas", "vietnam_locations.json")))
            .RootElement.EnumerateArray().ToList();

        var provinces = (await GetAsync(client, options, "v3/master-data/province/all?offset=0&limit=200"))
            .GetProperty("data").EnumerateArray().ToList();

        static string Key(string s) => GhnLocationCatalog.Key(s);

        int wardTotal = 0, wardMatched = 0, provinceMatched = 0;
        var missing = new List<string>();

        foreach (var province in ours)
        {
            var ghnName = GhnProvider.GhnProvinceName(province.GetProperty("FullName").GetString()!);
            var ghn = provinces.FirstOrDefault(p => p.GetProperty("name").GetString() == ghnName);
            if (ghn.ValueKind == JsonValueKind.Undefined)
            {
                missing.Add("province " + ghnName);
                continue;
            }
            provinceMatched++;

            var wards = (await GetAsync(client, options, $"v3/master-data/ward/all-by-province-id?province_id={ghn.GetProperty("_id").GetInt32()}&offset=0&limit=200"))
                .GetProperty("data").EnumerateArray()
                .SelectMany(w => w.GetProperty("extension_names").EnumerateArray().Select(x => Key(x.GetString()!)).Append(Key(w.GetProperty("name").GetString()!)))
                .ToHashSet();

            foreach (var ward in province.GetProperty("Wards").EnumerateArray())
            {
                wardTotal++;
                var name = ward.GetProperty("FullName").GetString()!;
                if (wards.Contains(Key(GhnProvider.GhnWardName(name)))) wardMatched++;
                else if (missing.Count < 15) missing.Add($"{ghnName}/{name}");
            }
        }

        output.WriteLine($"provinces matched {provinceMatched}/{ours.Count}; wards matched {wardMatched}/{wardTotal}");
        foreach (var m in missing) output.WriteLine("unmatched: " + m);

        Assert.Equal(ours.Count, provinceMatched);
    }
}

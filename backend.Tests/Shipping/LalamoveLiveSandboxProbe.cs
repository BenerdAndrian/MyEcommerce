using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace backend.Tests.Shipping;

// GỌI API LALAMOVE SANDBOX THẬT. Chỉ chạy khi LALAMOVE_LIVE_TEST=1. CHỈ ĐỌC: danh mục thành phố / loại xe (Market VN) + một báo giá
// trong TP.HCM qua adapter thật (báo giá không tạo đơn, không trừ tiền). KHÔNG đặt / hủy đơn. Khóa đọc từ user-secrets của backend,
// không in ra; từ chối chạy nếu BaseUrl không phải sandbox hoặc khóa không phải khóa test.
public class LalamoveLiveSandboxProbe(ITestOutputHelper output)
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";
    private const string SandboxBase = "https://rest.sandbox.lalamove.com";

    [Fact]
    public async Task Sandbox_cities_and_a_quote_inside_ho_chi_minh_city()
    {
        if (Environment.GetEnvironmentVariable("LALAMOVE_LIVE_TEST") != "1")
            return;

        var config = new ConfigurationBuilder().AddUserSecrets(BackendUserSecretsId).Build();
        var options = config.GetSection(LalamoveOptions.SectionName).Get<LalamoveOptions>() ?? new LalamoveOptions();
        Assert.True(options.IsConfigured, "Lalamove:ApiKey / Lalamove:ApiSecret missing in user-secrets");
        options.BaseUrl = SandboxBase;
        Assert.True(options.ApiKey.StartsWith("pk_test", StringComparison.Ordinal) && options.ApiSecret.StartsWith("sk_test", StringComparison.Ordinal),
            "Refusing to use non-sandbox Lalamove keys");

        using var client = new HttpClient { BaseAddress = new Uri(SandboxBase + "/"), Timeout = TimeSpan.FromSeconds(30) };
        var provider = new LalamoveProvider(client, Options.Create(options), TimeProvider.System, NullLogger<LalamoveProvider>.Instance);

        foreach (var city in await provider.GetCitiesAsync(default))
            output.WriteLine($"city {city.Locode} {city.Name}: " + string.Join(", ", city.Services.Select(x =>
                $"{x.Key} {x.Load?.Value}{x.Load?.Unit} {x.Dimensions?.Length?.Value}x{x.Dimensions?.Width?.Value}x{x.Dimensions?.Height?.Value}{x.Dimensions?.Length?.Unit}")));

        // 1. Loại xe nhỏ nhất cho kiện 2 kg 30×20×10 cm (đọc GET /v3/cities)
        var service = await provider.PickServiceAsync(2000, 30, 20, 10, default);
        Assert.NotNull(service);
        output.WriteLine($"smallest vehicle: {service!.Key} ({service.Description})");

        // 2. Báo giá: chợ Bến Thành → Nhà thờ Đức Bà (khoảng 1,5 km)
        var rates = await provider.GetShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = new Address
            {
                Street = "Chợ Bến Thành, Lê Lợi", SecondUnitLocation = "Phường Bến Thành", FirstUnitLocation = "Thành phố Hồ Chí Minh",
                Country = "VN", Latitude = 10.7725, Longitude = 106.6980
            },
            ToAddress = new Address
            {
                Street = "01 Công xã Paris", SecondUnitLocation = "Phường Sài Gòn", FirstUnitLocation = "Thành phố Hồ Chí Minh",
                Country = "VN", Latitude = 10.7798, Longitude = 106.6990
            },
            ParcelSpec = [new ParcelSpecDto { TotalWeight = 2000, Length = 30, Width = 20, Height = 10 }]
        });

        var rate = Assert.Single(rates.Rates);
        output.WriteLine($"quote: {rate.Rate} {rate.Currency} ({rate.ServiceCode})");
        Assert.True(rate.Rate > 0);
        Assert.Equal("VND", rate.Currency);
    }

    // ĐẶT MỘT ĐƠN SANDBOX RỒI HỦY NGAY (user duyệt 2026-11-09). Chỉ chạy khi LALAMOVE_LIVE_ORDER=1, khóa test, base sandbox.
    // Hủy luôn chạy trong finally (kể cả khi kiểm tra giữa chừng hỏng). Số điện thoại là số mẫu; sandbox không gửi SMS cho người nhận.
    [Fact]
    public async Task Sandbox_order_is_placed_read_back_and_cancelled()
    {
        if (Environment.GetEnvironmentVariable("LALAMOVE_LIVE_ORDER") != "1")
            return;

        var config = new ConfigurationBuilder().AddUserSecrets(BackendUserSecretsId).Build();
        var options = config.GetSection(LalamoveOptions.SectionName).Get<LalamoveOptions>() ?? new LalamoveOptions();
        options.BaseUrl = SandboxBase;
        Assert.True(options.IsConfigured && options.ApiKey.StartsWith("pk_test", StringComparison.Ordinal) && options.ApiSecret.StartsWith("sk_test", StringComparison.Ordinal),
            "Sandbox Lalamove keys required");

        using var client = new HttpClient { BaseAddress = new Uri(SandboxBase + "/"), Timeout = TimeSpan.FromSeconds(30) };
        var provider = new LalamoveProvider(client, Options.Create(options), TimeProvider.System, NullLogger<LalamoveProvider>.Instance);

        var reference = $"PROBE{DateTime.UtcNow:yyyyMMddHHmmss}";
        var bought = await provider.BuyLabelAsync(new BuyLabelRequest
        {
            Details = new LabelShipmentDetails
            {
                FromAddress = new Address
                {
                    Street = "Chợ Bến Thành, Lê Lợi", SecondUnitLocation = "Phường Bến Thành", FirstUnitLocation = "Thành phố Hồ Chí Minh",
                    Country = "VN", ContactName = "Kho thử nghiệm", ContactPhone = "0901234567", Latitude = 10.7725, Longitude = 106.6980
                },
                ToAddress = new Address
                {
                    Street = "01 Công xã Paris", SecondUnitLocation = "Phường Sài Gòn", FirstUnitLocation = "Thành phố Hồ Chí Minh",
                    Country = "VN", ContactName = "Người nhận thử nghiệm", ContactPhone = "0907654321", Latitude = 10.7798, Longitude = 106.6990
                },
                Parcels = [new LabelParcelDetails { ParcelId = 1, Weight = 2000, Length = 30, Width = 20, Height = 10 }]
            },
            Parcels = [new ParcelBuyLabelRequest { ParcelId = 1, ExternalShipmentId = reference, ExternalRateId = "MOTORCYCLE" }]
        }, default);

        var shipment = Assert.Single(bought.ExternalShipments);
        output.WriteLine($"placed: order {shipment.TrackingCode}, {shipment.Rate} {shipment.Currency}, share link {(string.IsNullOrEmpty(shipment.TrackingUrl) ? "none" : "yes")}");

        try
        {
            var placed = await provider.GetOrderAsync(shipment.TrackingCode, default);
            output.WriteLine($"after place: status {placed?.Status}, stops {placed?.Stops.Count}, mapped {(placed == null ? null : LalamoveStatusMapper.Map(placed))}");
            Assert.NotNull(placed);
        }
        finally
        {
            var cancel = await provider.VoidSingleShippingPurchaseAsync(new ShippingPurchaseVoidRequest
            {
                Carrier = "Lalamove",
                Parcels = [new ParcelShipmentVoidRequest { ParcelId = 1, TrackingCode = shipment.TrackingCode, ExternalShipmentId = reference, ExternalRateId = "MOTORCYCLE" }]
            }, default);
            var refund = Assert.Single(cancel.ExternalRefunds);
            output.WriteLine($"cancel: success {refund.Success} {refund.Status}");
        }

        var cancelled = await provider.GetOrderAsync(shipment.TrackingCode, default);
        output.WriteLine($"after cancel: status {cancelled?.Status}, mapped {(cancelled == null ? null : LalamoveStatusMapper.Map(cancelled))}");
        Assert.True(cancelled?.Status is "CANCELED" or "CANCELLED");
    }
}

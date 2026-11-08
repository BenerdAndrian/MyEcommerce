using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Shipping;

// GhnProvider thật với HttpMessageHandler giả (KHÔNG gọi mạng). JSON theo ví dụ trong tài liệu chính thức
// developer.ghn.vn (Preview/Create/Detail/Cancel/Print, 2026-10-14). Kiểm tra mapping và xử lý lỗi,
// không chứng minh API thật trả đúng như vậy (xem GhnLiveStagingProbe).
public class GhnProviderTests
{
    // Giá trị test, không phải credentials thật
    private const string TestToken = "test-token-not-real";
    private const string DefaultShop = "111";

    private sealed class StubHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Path, string? Body, string? Token, string? ShopId)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((
                request.RequestUri!.PathAndQuery,
                body,
                request.Headers.TryGetValues("Token", out var t) ? t.Single() : null,
                request.Headers.TryGetValues("ShopId", out var s) ? s.Single() : null));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static readonly DateTime Now = new(2026, 10, 14, 1, 0, 0, DateTimeKind.Utc);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (GhnProvider Provider, StubHandler Handler) Create(Func<HttpRequestMessage, string?, HttpResponseMessage> respond)
    {
        // BaseUrl riêng mỗi test: danh mục địa chỉ GHN được cache theo BaseUrl
        var baseUrl = $"https://t{Guid.NewGuid():N}.test/shiip/public-api/";
        var handler = new StubHandler(respond);
        var client = new HttpClient(handler) { BaseAddress = new Uri(baseUrl) };
        var options = Options.Create(new GhnOptions { TokenApi = TestToken, ShopId = DefaultShop, BaseUrl = baseUrl });
        return (new GhnProvider(client, options, new FixedTime(), NullLogger<GhnProvider>.Instance), handler);
    }

    private static Address To() => new()
    {
        Street = "72 Lê Thánh Tôn",
        SecondUnitLocation = "Phường Sài Gòn",
        FirstUnitLocation = "Hồ Chí Minh",
        Country = "VN",
        ContactName = "Người nhận",
        ContactPhone = "0900000001"
    };

    private static Address From() => new()
    {
        Street = "1 Kho",
        SecondUnitLocation = "Phường Tân Định",
        FirstUnitLocation = "Hồ Chí Minh",
        Country = "VN",
        ContactName = "Kho 1"
    };

    private const string PreviewOk = """
    { "code": 200, "message": "Success", "data": { "order_code": "", "total_fee": 20900, "expected_delivery_time": "2026-10-16T16:59:59Z" } }
    """;

    [Fact]
    public void Ghn_serves_only_vietnam_domestic_and_easypost_does_not()
    {
        var (ghn, _) = Create((_, _) => Json(PreviewOk));
        Assert.True(ghn.SupportsRoute("VN", "VN"));
        Assert.False(ghn.SupportsRoute("VN", "US"));

        var easyPost = new EasyPostProvider(new HttpClient());
        Assert.False(easyPost.SupportsRoute("VN", "VN"));
        Assert.True(easyPost.SupportsRoute("VN", "US"));
        Assert.True(easyPost.SupportsRoute("US", "US"));
    }

    [Fact]
    public async Task Rates_use_preview_with_the_new_two_level_address_and_warehouse_shop()
    {
        var (ghn, handler) = Create((_, _) => Json(PreviewOk));

        var response = await ghn.GetMultiParcelShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = From(),
            ToAddress = To(),
            ProviderShopId = "222",
            ParcelSpec =
            [
                new ParcelSpecDto { TotalWeight = 499.2m, Length = 20.1m, Width = 15m, Height = 10m },
                new ParcelSpecDto { TotalWeight = 20_000m, Length = 60m, Width = 40m, Height = 40m }
            ]
        });

        // 1 preview / kiện (mỗi kiện 1 đơn GHN), không tạo đơn
        var previews = handler.Calls.Where(x => x.Path.Contains("/shipping-order/")).ToList();
        Assert.Equal(2, previews.Count);
        Assert.All(previews, x => Assert.Equal("/shiip/public-api/v2/shipping-order/preview", x.Path));
        Assert.All(handler.Calls, x => Assert.Equal((TestToken, "222"), (x.Token, x.ShopId)));

        using var first = JsonDocument.Parse(previews[0].Body!);
        var b = first.RootElement;
        Assert.True(b.GetProperty("is_new_to_address").GetBoolean());
        Assert.Equal("Phường Sài Gòn", b.GetProperty("to_ward_name").GetString());
        Assert.Equal("Hồ Chí Minh", b.GetProperty("to_province_name").GetString());
        Assert.True(b.GetProperty("is_new_from_address").GetBoolean());
        Assert.Equal(500, b.GetProperty("weight").GetInt32());   // gram, làm tròn lên
        Assert.Equal(21, b.GetProperty("length").GetInt32());    // cm, làm tròn lên
        Assert.Equal(2, b.GetProperty("service_type_id").GetInt32());
        Assert.False(b.TryGetProperty("client_order_code", out _));

        using var second = JsonDocument.Parse(previews[1].Body!);
        Assert.Equal(5, second.RootElement.GetProperty("service_type_id").GetInt32()); // >= 20 kg

        var rate = Assert.Single(response.Rates);
        Assert.Equal((41_800m, "VND", "GHN"), (rate.Rate, rate.Currency, rate.Carrier));
        Assert.Equal(3, rate.DeliveryDays); // 14/10 01:00 → 16/10 16:59
        // Tên hiển thị không lộ mã kỹ thuật; mã dịch vụ ổn định làm khóa báo phí (kiện ≥ 20 kg → dịch vụ hàng nặng)
        Assert.Equal(("Hàng nặng", "heavy", "GHN:heavy"), (rate.Service, rate.ServiceCode, rate.RateId));
        Assert.Empty(response.Shipments);    // GHN không tạo shipment lúc báo giá
    }

    // s13: báo giá phải khai báo cùng giá trị bảo hiểm với label (khách chọn bảo hiểm), từng kiện riêng
    [Fact]
    public async Task Preview_sends_each_parcels_own_declared_value_and_none_when_uninsured()
    {
        var (ghn, handler) = Create((_, _) => Json(PreviewOk));

        await ghn.GetMultiParcelShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = From(),
            ToAddress = To(),
            ParcelSpec =
            [
                new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m, DeclaredValue = 1_200_000m },
                new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m, DeclaredValue = 300_000m },
                new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m }
            ]
        });

        var insurance = handler.Calls
            .Where(x => x.Path.EndsWith("/shipping-order/preview"))
            .Select(x => JsonDocument.Parse(x.Body!).RootElement.GetProperty("insurance_value").GetInt64())
            .ToList();
        Assert.Equal([1_200_000L, 300_000L, 0L], insurance);
    }

    [Theory]
    [InlineData(50_001, 10, 10, 10)]
    [InlineData(1_000, 201, 10, 10)]
    [InlineData(0, 10, 10, 10)]
    public async Task Parcels_outside_documented_ghn_limits_get_no_rate_without_calling_ghn(decimal weight, decimal length, decimal width, decimal height)
    {
        var (ghn, handler) = Create((_, _) => Json(PreviewOk));

        var response = await ghn.GetShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = From(),
            ToAddress = To(),
            ParcelSpec = [new ParcelSpecDto { TotalWeight = weight, Length = length, Width = width, Height = height }]
        });

        Assert.Empty(response.Rates);
        Assert.Empty(handler.Calls);
    }

    // s15: GHN đối chiếu tên đường với phường/xã → lỗi địa chỉ riêng (không phụ thuộc provider), lỗi khác giữ nguyên
    [Fact]
    public async Task Address_conflict_on_preview_becomes_a_provider_neutral_address_rejection()
    {
        var (ghn, _) = Create((request, _) => request.RequestUri!.PathAndQuery.Contains("/shipping-order/preview")
            ? Json("""{ "code": 400, "message": "Địa chỉ không hợp lệ", "data": null, "code_message": "TO_ADDRESS_CONFLICT" }""", HttpStatusCode.BadRequest)
            : Json(PreviewOk));
        var rateRequest = new CreateShippingRateDto
        {
            FromAddress = From(),
            ToAddress = To(),
            ParcelSpec = [new ParcelSpecDto { TotalWeight = 200m, Length = 18m, Width = 10m, Height = 3m }]
        };

        var rejected = await Assert.ThrowsAsync<ShippingAddressRejectedException>(() => ghn.GetShippingRatesAsync(rateRequest));
        Assert.Equal("GHN", rejected.ProviderCode);
        Assert.Equal("TO_ADDRESS_CONFLICT", rejected.ProviderReason);

        var (other, _) = Create((_, _) =>
            Json("""{ "code": 400, "message": "Sai thông tin Required Note", "data": null, "code_message": "USER_ERR_COMMON" }""", HttpStatusCode.BadRequest));
        var error = await Assert.ThrowsAsync<GhnApiException>(() => other.GetShippingRatesAsync(rateRequest));
        Assert.False(error.IsAddressRejected);
    }

    private static BuyLabelRequest BuyRequest(params int[] parcelIds) => new()
    {
        OrderWarehouseShipmentId = 7,
        ProviderShopId = null,
        Details = new LabelShipmentDetails
        {
            FromAddress = From(),
            ToAddress = To(),
            Parcels = parcelIds.Select(id => new LabelParcelDetails
            {
                ParcelId = id,
                Weight = 600m,
                Length = 25m,
                Width = 20m,
                Height = 8m,
                DeclaredValue = 285_000m,
                Items = [new LabelItemDetails { Name = "Áo thun", Code = "SKU-1", Quantity = 2, UnitPrice = 142_500m }]
            }).ToList()
        },
        Parcels = parcelIds.Select(id => new ParcelBuyLabelRequest
        {
            ParcelId = id,
            ExternalShipmentId = $"OWS7P{id}",
            ExternalRateId = "GHN:standard",
            RequestBody = new LabelBuyRequestBody { Carrier = "GHN", Service = "Hàng nhẹ" }
        }).ToList()
    };

    [Fact]
    public async Task Create_sends_the_parcel_reference_as_client_order_code_and_maps_the_tracking_code()
    {
        var (ghn, handler) = Create((request, body) => request.RequestUri!.AbsolutePath.EndsWith("gen-token")
            ? Json("""{ "code": 200, "message": "Success", "data": { "token": "print-token-1" } }""")
            : Json("""{ "code": 200, "message": "Success", "data": { "order_code": "LADFYR", "total_fee": 20900, "expected_delivery_time": "2026-10-16T16:59:59Z" } }"""));

        var result = await ghn.BuyLabelAsync(BuyRequest(31), default);

        var create = handler.Calls.First(x => x.Path.EndsWith("/v2/shipping-order/create"));
        using var doc = JsonDocument.Parse(create.Body!);
        var b = doc.RootElement;
        Assert.Equal("OWS7P31", b.GetProperty("client_order_code").GetString());
        Assert.Equal(DefaultShop, create.ShopId); // kho không có shop riêng → shop mặc định
        Assert.Equal(1, b.GetProperty("payment_type_id").GetInt32());
        Assert.Equal(0, b.GetProperty("cod_amount").GetInt32());
        Assert.Equal(285_000, b.GetProperty("insurance_value").GetInt64());
        Assert.Equal("Áo thun", b.GetProperty("items")[0].GetProperty("name").GetString());

        var shipment = Assert.Single(result.ExternalShipments);
        Assert.Equal((31, "OWS7P31", "LADFYR", 20_900m), (shipment.ParcelId, shipment.ExternalShipmentId, shipment.TrackingCode, shipment.Rate));
        Assert.EndsWith("/a5/public-api/printA5?token=print-token-1", shipment.LabelUrl);
    }

    [Fact]
    public async Task Definite_ghn_rejection_is_a_4xx_and_server_errors_are_ambiguous()
    {
        var (rejected, _) = Create((_, _) => Json(
            """{ "code": 400, "message": "Sai thông tin Required Note", "data": null, "code_message": "USER_ERR_COMMON" }""",
            HttpStatusCode.BadRequest));
        var ex = await Assert.ThrowsAsync<GhnApiException>(() => rejected.BuyLabelAsync(BuyRequest(1), default));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.DoesNotContain(TestToken, ex.Message);

        var (broken, _) = Create((_, _) => Json("<html>gateway</html>", HttpStatusCode.BadGateway));
        var server = await Assert.ThrowsAsync<HttpRequestException>(() => broken.BuyLabelAsync(BuyRequest(1), default));
        Assert.True((int?)server.StatusCode >= 500);
    }

    [Fact]
    public async Task Failure_after_one_parcel_was_created_is_not_reported_as_not_purchased()
    {
        var created = 0;
        var (ghn, _) = Create((request, _) =>
        {
            if (!request.RequestUri!.AbsolutePath.EndsWith("/create"))
                return Json("""{ "code": 200, "data": { "token": "t" } }""");

            return ++created == 1
                ? Json("""{ "code": 200, "data": { "order_code": "A1", "total_fee": 1 } }""")
                : Json("""{ "code": 400, "message": "route not found service", "data": null }""", HttpStatusCode.BadRequest);
        });

        // Packing coi InvalidOperationException là mơ hồ → giữ PurchaseInProgress → đối soát
        await Assert.ThrowsAsync<InvalidOperationException>(() => ghn.BuyLabelAsync(BuyRequest(1, 2), default));
    }

    [Fact]
    public async Task Reconciliation_looks_up_by_client_order_code()
    {
        var (ghn, handler) = Create((request, _) =>
        {
            var query = request.RequestUri!.Query;
            if (query.Contains("OWS7P1"))
                return Json("""{ "code": 200, "data": { "order_code": "LADH94", "client_order_code": "OWS7P1", "status": "ready_to_pick" } }""");
            if (query.Contains("OWS7P2"))
                return Json("""{ "code": 400, "message": "Lỗi gọi API: corev2_tenant_order_detail - Đơn hàng không tồn tại", "data": null }""", HttpStatusCode.BadRequest);
            return Json("""{ "code": 200, "data": { "token": "t" } }""");
        });

        var found = await ghn.LookupPurchasedLabelsAsync(BuyRequest(1, 2), default);

        Assert.All(handler.Calls.Where(x => x.Path.Contains("detail")), x => Assert.Contains("detail-by-client-code", x.Path));
        var shipment = Assert.Single(found.ExternalShipments);
        Assert.Equal((1, "LADH94"), (shipment.ParcelId, shipment.TrackingCode));
    }

    [Fact]
    public async Task Cancel_maps_each_order_result()
    {
        var (ghn, handler) = Create((_, _) => Json("""
        { "code": 200, "message": "Success", "data": [ { "order_code": "A1", "result": true, "message": "OK" }, { "order_code": "A2", "result": false, "message": "Không thể hủy" } ] }
        """));

        var result = await ghn.VoidMultiShippingPurchaseAsync(new ShippingPurchaseVoidRequest
        {
            Carrier = "GHN",
            Parcels =
            [
                new ParcelShipmentVoidRequest { ParcelId = 1, TrackingCode = "A1", ExternalShipmentId = "OWS7P1" },
                new ParcelShipmentVoidRequest { ParcelId = 2, TrackingCode = "A2", ExternalShipmentId = "OWS7P2" }
            ]
        }, default);

        Assert.Equal("/shiip/public-api/v2/switch-status/cancel", handler.Calls.Single(x => x.Path.Contains("switch-status")).Path);
        Assert.Equal([true, false], result.ExternalRefunds.Select(x => x.Success).ToArray());
    }

    // DF1 (2026-11-01): giao lại = switch-status/storing, cho hoàn = switch-status/return; HTTP 200 nhưng đọc result từng mã;
    // mã GHN không trả về = không chấp nhận; shop của kho gửi qua header ShopId
    [Theory]
    [InlineData(true, "/shiip/public-api/v2/switch-status/storing")]
    [InlineData(false, "/shiip/public-api/v2/switch-status/return")]
    public async Task Failed_delivery_actions_map_each_order_result(bool redeliver, string path)
    {
        var (ghn, handler) = Create((_, _) => Json("""
        { "code": 200, "message": "Success", "data": [ { "order_code": "A1", "result": true, "message": "OK" }, { "order_code": "A2", "result": false, "message": "Trạng thái đơn hàng không hợp lệ" } ] }
        """));

        var results = redeliver
            ? await ghn.RequestRedeliveryAsync(["A1", "A2", "A3"], "999", default)
            : await ghn.RequestReturnAsync(["A1", "A2", "A3"], "999", default);

        var call = Assert.Single(handler.Calls);
        Assert.Equal((path, "999"), (call.Path, call.ShopId));
        Assert.Contains("\"order_codes\":[\"A1\",\"A2\",\"A3\"]", call.Body);
        Assert.Equal([true, false, false], results.Select(x => x.Accepted).ToArray());
        Assert.Equal("Trạng thái đơn hàng không hợp lệ", results[1].Message);
        Assert.Empty(await ghn.RequestReturnAsync([], null, default));
    }

    [Theory]
    [InlineData("ready_to_pick", ShipmentStatus.PickUpScheduled)]
    [InlineData("picked", ShipmentStatus.InTransit)]
    [InlineData("transporting", ShipmentStatus.InTransit)]
    [InlineData("delivering", ShipmentStatus.OutForDelivery)]
    [InlineData("delivered", ShipmentStatus.Delivered)]
    [InlineData("delivery_fail", ShipmentStatus.DeliveryFailed)]
    [InlineData("returning", ShipmentStatus.DeliveryFailed)]
    [InlineData("returned", ShipmentStatus.Returned)]
    [InlineData("cancel", ShipmentStatus.Cancelled)]
    public void Ghn_statuses_map_to_internal_carrier_statuses(string ghnStatus, ShipmentStatus expected)
    {
        Assert.Equal(expected, GhnStatusMapper.Map(ghnStatus));
    }

    // 2026-10-31: sự cố → Exception (hành trình + báo Admin / kho; ShipmentTrackingService không đổi kiện); trạng thái lạ → bỏ qua
    [Theory]
    [InlineData("lost", ShipmentStatus.Exception)]
    [InlineData("damage", ShipmentStatus.Exception)]
    [InlineData("exception", ShipmentStatus.Exception)]
    [InlineData("scrap", ShipmentStatus.Exception)]
    [InlineData("unknown_new_status", null)]
    public void Incident_statuses_map_to_exception_and_unknown_ones_are_ignored(string ghnStatus, ShipmentStatus? expected)
    {
        Assert.Equal(expected, GhnStatusMapper.Map(ghnStatus));
        Assert.Equal(expected == ShipmentStatus.Exception, GhnStatusMapper.NeedsManualHandling(ghnStatus));
    }

    [Fact]
    public void Webhook_token_comparison_is_exact()
    {
        Assert.True(GhnWebhookController.TokenMatches("s3cret", "s3cret"));
        Assert.False(GhnWebhookController.TokenMatches("s3cre", "s3cret"));
        Assert.False(GhnWebhookController.TokenMatches("", "s3cret"));
    }

    [Fact]
    public async Task Missing_warehouse_ward_or_province_is_refused_before_calling_ghn()
    {
        // Bỏ trống from_* thì GHN dùng địa chỉ đăng ký của shop (sai kho; staging: FROM_ADDRESS_CONVERT_FAIL)
        var (ghn, handler) = Create((_, _) => Json(PreviewOk));
        var from = From();
        from.SecondUnitLocation = null;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ghn.GetShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = from,
            ToAddress = To(),
            ParcelSpec = [new ParcelSpecDto { TotalWeight = 200m, Length = 18m, Width = 10m, Height = 3m }]
        }));

        Assert.DoesNotContain(handler.Calls, x => x.Path.Contains("/shipping-order/"));
    }

    // s14: đối soát tracking định kỳ dùng Order Detail (chỉ đọc) và cùng ánh xạ trạng thái với webhook
    [Theory]
    [InlineData("delivered", ShipmentStatus.Delivered)]
    [InlineData("transporting", ShipmentStatus.InTransit)]
    [InlineData("lost", ShipmentStatus.Exception)]
    [InlineData("some_new_status", null)]
    public async Task Tracking_source_maps_the_current_order_detail_like_the_webhook(string ghnStatus, ShipmentStatus? expected)
    {
        var (provider, handler) = Create((_, _) => Json(
            $$"""{ "code": 200, "message": "Success", "data": { "order_code": "L8TEST", "status": "{{ghnStatus}}", "shop_id": 111, "updated_date": "2026-10-14T03:00:00Z" } }"""));
        using var sqlite = new backend.Tests.Infrastructure.SqliteTestDb();
        await using var db = sqlite.CreateContext();
        var source = new GhnTrackingSource(provider, new CarrierShopAccounts(db), NullLogger<GhnTrackingSource>.Instance);

        var update = await source.GetLatestAsync("L8TEST", 1, default);

        Assert.Equal(expected, update?.Status);
        if (update != null)
        {
            Assert.Equal(("L8TEST", new DateTime(2026, 10, 14, 3, 0, 0, DateTimeKind.Utc)), (update.TrackingCode, update.OccurredAt));
        }
        var call = Assert.Single(handler.Calls);
        Assert.Contains("v2/shipping-order/detail?order_code=L8TEST", call.Path);
        Assert.Equal(DefaultShop, call.ShopId);   // kho không có shop GHN riêng → shop mặc định
    }

    [Fact]
    public async Task Tracking_source_returns_nothing_for_an_unknown_order()
    {
        var (provider, _) = Create((_, _) => Json(
            """{ "code": 400, "message": "Lỗi gọi API: corev2_tenant_order_detail - Đơn hàng không tồn tại", "data": null }""", HttpStatusCode.BadRequest));
        using var sqlite = new backend.Tests.Infrastructure.SqliteTestDb();
        await using var db = sqlite.CreateContext();

        Assert.Null(await new GhnTrackingSource(provider, new CarrierShopAccounts(db), NullLogger<GhnTrackingSource>.Instance).GetLatestAsync("NOPE", 1, default));
    }

    // Đối soát thu hộ đọc chi tiết đơn GHN (chỉ đọc): số tiền, đã thu / đã chuyển + ngày; GHN ghi "chưa có" bằng 0001-01-01
    [Theory]
    [InlineData(true, "2026-11-06T08:00:00Z", "2026-11-09T02:00:00Z")]
    [InlineData(false, "0001-01-01T00:00:00Z", "0001-01-01T00:00:00Z")]
    public async Task Cod_source_maps_the_order_detail_and_treats_year_one_dates_as_missing(bool transferred, string collect, string transfer)
    {
        var (provider, handler) = Create((_, _) => Json(
            $$"""{ "code": 200, "message": "Success", "data": { "order_code": "LYCOD1", "status": "delivered", "shop_id": 111, "cod_amount": 1192810, "is_cod_collected": {{(transferred ? "true" : "false")}}, "cod_collect_date": "{{collect}}", "is_cod_transferred": {{(transferred ? "true" : "false")}}, "cod_transfer_date": "{{transfer}}" } }"""));
        using var sqlite = new backend.Tests.Infrastructure.SqliteTestDb();
        await using var db = sqlite.CreateContext();

        var status = await new GhnCodSource(provider, new CarrierShopAccounts(db)).GetAsync("LYCOD1", 1, default);

        Assert.NotNull(status);
        Assert.Equal((1_192_810m, transferred, transferred), (status.Amount, status.Collected, status.Transferred));
        Assert.Equal(transferred ? new DateTime(2026, 11, 9, 2, 0, 0, DateTimeKind.Utc) : null, status.TransferredAt?.ToUniversalTime());
        Assert.Equal(transferred, status.CollectedAt != null);
        var call = Assert.Single(handler.Calls);
        Assert.Contains("v2/shipping-order/detail?order_code=LYCOD1", call.Path);
        Assert.Equal(DefaultShop, call.ShopId);
    }

    [Fact]
    public async Task Cod_source_returns_nothing_for_an_unknown_order_or_without_configuration()
    {
        var (provider, _) = Create((_, _) => Json(
            """{ "code": 400, "message": "Lỗi gọi API: corev2_tenant_order_detail - Đơn hàng không tồn tại", "data": null }""", HttpStatusCode.BadRequest));
        using var sqlite = new backend.Tests.Infrastructure.SqliteTestDb();
        await using var db = sqlite.CreateContext();
        Assert.Null(await new GhnCodSource(provider, new CarrierShopAccounts(db)).GetAsync("NOPE", 1, default));

        // Thiếu token GHN: không gọi hãng, coi như chưa hỏi được (kiện được hỏi lại sau)
        var unconfigured = new GhnProvider(new HttpClient(new StubHandler((_, _) => throw new InvalidOperationException("không được gọi"))),
            Options.Create(new GhnOptions()), new FixedTime(), NullLogger<GhnProvider>.Instance);
        Assert.Null(await new GhnCodSource(unconfigured, new CarrierShopAccounts(db)).GetAsync("LYCOD1", 1, default));
    }
}

public class GhnAddressResolutionTests
{
    [Fact]
    public async Task Stored_names_are_sent_as_the_exact_ghn_catalogue_names()
    {
        var baseUrl = $"https://t{Guid.NewGuid():N}.test/shiip/public-api/";
        var bodies = new List<string>();
        var handler = new Handler((request, body) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            if (path.Contains("province/all"))
                return """{ "code": 200, "data": [ { "_id": 1000001, "name": "Hồ Chí Minh", "extension_names": ["thành phố hồ chí minh"], "status": 1 }, { "_id": 1000002, "name": "Tuyên Quang", "extension_names": [], "status": 1 } ] }""";
            if (path.Contains("province_id=1000001"))
                return """{ "code": 200, "data": [ { "_id": 1, "name": "Phường Tân Hưng", "extension_names": [], "status": 1 } ] }""";
            if (path.Contains("province_id=1000002"))
                return """{ "code": 200, "data": [ { "_id": 2, "name": "Xã Chiêm Hoá", "extension_names": [], "status": 1 } ] }""";
            bodies.Add(body!);
            return """{ "code": 200, "data": { "order_code": "", "total_fee": 30000, "expected_delivery_time": null } }""";
        });

        var provider = new GhnProvider(
            new HttpClient(handler) { BaseAddress = new Uri(baseUrl) },
            Options.Create(new GhnOptions { TokenApi = "t", ShopId = "1", BaseUrl = baseUrl }),
            TimeProvider.System,
            NullLogger<GhnProvider>.Instance);

        await provider.GetShippingRatesAsync(new CreateShippingRateDto
        {
            // Ta lưu "Thành phố ..." và "Hòa" kiểu mới; GHN giữ "Hoá" kiểu cũ cho phường này
            FromAddress = new Address { Street = "Kho", FirstUnitLocation = "Thành phố Hồ Chí Minh", SecondUnitLocation = "Phường Tân Hưng", Country = "VN", ContactName = "Kho" },
            ToAddress = new Address { Street = "Nhà", FirstUnitLocation = "Tỉnh Tuyên Quang", SecondUnitLocation = "Xã Chiêm Hóa", Country = "VN", ContactName = "A", ContactPhone = "0900000001" },
            ParcelSpec = [new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m }]
        });

        using var doc = JsonDocument.Parse(Assert.Single(bodies));
        var b = doc.RootElement;
        Assert.Equal("Hồ Chí Minh", b.GetProperty("from_province_name").GetString());
        Assert.Equal("Phường Tân Hưng", b.GetProperty("from_ward_name").GetString());
        Assert.Equal("Tuyên Quang", b.GetProperty("to_province_name").GetString());
        Assert.Equal("Xã Chiêm Hoá", b.GetProperty("to_ward_name").GetString());
    }

    private sealed class Handler(Func<HttpRequestMessage, string?, string> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(respond(request, body), Encoding.UTF8, "application/json") };
        }
    }
}

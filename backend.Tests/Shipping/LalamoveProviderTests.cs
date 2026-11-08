using System.Net;
using System.Text;
using System.Text.Json;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Shipping;

// LalamoveProvider thật với HttpMessageHandler giả (KHÔNG gọi mạng). JSON theo tài liệu v3 + tài liệu webhook (04/2026).
// Kiểm chữ ký, chọn loại xe, báo giá, đặt đơn (báo lại giá, số điện thoại E.164, mã tham chiếu), hủy, đối soát fail-closed,
// ánh xạ trạng thái, webhook (chữ ký, đọc lại đơn, ORDER_REPLACED). Khóa ở đây là giá trị test.
public class LalamoveProviderTests
{
    private const string Key = "pk_test_unit_not_real";
    private const string Secret = "sk_test_unit_not_real";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Call(string Method, string Path, string Body, string? Authorization, string? Market, string? RequestId);

    private sealed class StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Call> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add(new Call(request.Method.Method, request.RequestUri!.AbsolutePath, body,
                request.Headers.TryGetValues("Authorization", out var a) ? a.Single() : null,
                request.Headers.TryGetValues("Market", out var m) ? m.Single() : null,
                request.Headers.TryGetValues("Request-ID", out var r) ? r.Single() : null));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    // Danh mục: xe máy 30 kg / 0,5 × 0,4 × 0,5 m, xe tải nhỏ 500 kg; cùng loại ở thành phố khác có giới hạn lớn hơn (lấy nhỏ nhất)
    private const string Cities = """
        {"data":[
          {"locode":"VN SGN","name":"Ho Chi Minh","services":[
            {"key":"MOTORCYCLE","description":"Xe máy","load":{"value":"30","unit":"kg"},
             "dimensions":{"length":{"value":"0.5","unit":"m"},"width":{"value":"0.4","unit":"m"},"height":{"value":"0.5","unit":"m"}}},
            {"key":"VAN","description":"Xe van","load":{"value":"500","unit":"kg"},
             "dimensions":{"length":{"value":"1.7","unit":"m"},"width":{"value":"1.2","unit":"m"},"height":{"value":"1.2","unit":"m"}}}]},
          {"locode":"VN HAN","name":"Ha Noi","services":[
            {"key":"MOTORCYCLE","description":"Xe máy","load":{"value":"50","unit":"kg"}}]}]}
        """;

    private static string Quotation(string service = "MOTORCYCLE", string total = "45000") =>
        """{"data":{"quotationId":"Q1","serviceType":"SERVICE","expiresAt":"2023-11-14T22:18:20Z","stops":[{"stopId":"S0","coordinates":{"lat":"10.77","lng":"106.70"},"address":"A"},{"stopId":"S1","coordinates":{"lat":"10.78","lng":"106.71"},"address":"B"}],"priceBreakdown":{"base":"40000","total":"TOTAL","currency":"VND"}}}"""
            .Replace("SERVICE", service).Replace("TOTAL", total);

    private const string PlacedOrder = """
        {"data":{"orderId":"3463513590991397204","quotationId":"Q1","status":"ASSIGNING_DRIVER","driverId":"",
          "shareLink":"https://share.sandbox.lalamove.com/?VN1","priceBreakdown":{"total":"46000","currency":"VND"},"stops":[]}}
        """;

    private static HttpResponseMessage Default(HttpRequestMessage request, string _) => request.RequestUri!.AbsolutePath switch
    {
        "/v3/cities" => Json(Cities),
        "/v3/quotations" => Json(Quotation(), HttpStatusCode.Created),
        "/v3/orders" => Json(PlacedOrder, HttpStatusCode.Created),
        _ => Json("""{"message":"ERR_ORDER_NOT_FOUND"}""", HttpStatusCode.NotFound)
    };

    private static (LalamoveProvider Provider, StubHandler Handler, LalamoveOptions Options) Create(
        Func<HttpRequestMessage, string, HttpResponseMessage>? respond = null)
    {
        // BaseUrl riêng mỗi test: danh mục thành phố được cache theo BaseUrl + Market
        var options = new LalamoveOptions { ApiKey = Key, ApiSecret = Secret, BaseUrl = $"https://t{Guid.NewGuid():N}.test" };
        var handler = new StubHandler(respond ?? Default);
        var client = new HttpClient(handler) { BaseAddress = new Uri(options.BaseUrl + "/") };
        return (new LalamoveProvider(client, Options.Create(options), new FixedTime(), NullLogger<LalamoveProvider>.Instance), handler, options);
    }

    private static Address Warehouse(bool coordinates = true) => new()
    {
        Street = "72 Lê Thánh Tôn", SecondUnitLocation = "Phường Sài Gòn", FirstUnitLocation = "Thành phố Hồ Chí Minh", Country = "VN",
        ContactName = "Kho HCM", ContactPhone = "028 3822 1111",
        Latitude = coordinates ? 10.7769 : null, Longitude = coordinates ? 106.7009 : null
    };

    private static Address Customer(string? phone = "0912345678") => new()
    {
        Street = "1 Nguyễn Huệ", SecondUnitLocation = "Phường Sài Gòn", FirstUnitLocation = "Thành phố Hồ Chí Minh", Country = "VN",
        ContactName = "Khách", ContactPhone = phone, Latitude = 10.7740, Longitude = 106.7039
    };

    private static CreateShippingRateDto RateRequest(params decimal[] weightsGrams) => new()
    {
        FromAddress = Warehouse(),
        ToAddress = Customer(),
        ParcelSpec = weightsGrams.Select(w => new ParcelSpecDto { TotalWeight = w, Length = 30, Width = 20, Height = 10 }).ToList()
    };

    private static BuyLabelRequest BuyRequest(Address? to = null) => new()
    {
        OrderWarehouseShipmentId = 7,
        Details = new LabelShipmentDetails
        {
            FromAddress = Warehouse(),
            ToAddress = to ?? Customer(),
            Parcels = [new LabelParcelDetails { ParcelId = 70, Weight = 2000, Length = 30, Width = 20, Height = 10 }]
        },
        Parcels = [new ParcelBuyLabelRequest { ParcelId = 70, ExternalShipmentId = "OWS7P70A1", ExternalRateId = "MOTORCYCLE" }]
    };

    [Fact]
    public void Signature_matches_an_independent_hmac_sha256_hex_computation()
    {
        // Giá trị tính độc lập bằng Python hmac (CRLF, hex chữ thường, body UTF-8 có dấu tiếng Việt)
        Assert.Equal("1279901b80c0b17764d2b630761603e5d43722bc0efa03c05b124fd0554571cf",
            LalamoveSignature.Sign(Secret, 1_700_000_000_000, "POST", "/v3/quotations", """{"data":{"x":"Phường Sài Gòn"}}"""));
        Assert.Equal("80310a0245a28b51a8bfe8118fe8dbfc7ac13d5912373318533afbd5f756f140",
            LalamoveSignature.Sign(Secret, 1_700_000_000_000, "GET", "/v3/cities", ""));
        Assert.True(LalamoveSignature.Matches("ab12", "AB12"));
        Assert.False(LalamoveSignature.Matches("ab12", null));
    }

    [Fact]
    public async Task Every_request_is_signed_over_the_exact_body_with_market_and_request_id()
    {
        var (provider, handler, _) = Create();

        await provider.GetShippingRatesAsync(RateRequest(2000));

        Assert.Equal(["/v3/cities", "/v3/quotations"], handler.Calls.Select(x => x.Path));
        foreach (var call in handler.Calls)
        {
            var expected = LalamoveSignature.Sign(Secret, Now.ToUnixTimeMilliseconds(), call.Method, call.Path, call.Body);
            Assert.Equal($"hmac {Key}:{Now.ToUnixTimeMilliseconds()}:{expected}", call.Authorization);
            Assert.Equal("VN", call.Market);
            Assert.True(Guid.TryParse(call.RequestId, out _));
        }
        using var body = JsonDocument.Parse(handler.Calls[1].Body);
        var data = body.RootElement.GetProperty("data");
        Assert.Equal(("MOTORCYCLE", "vi_VN"), (data.GetProperty("serviceType").GetString(), data.GetProperty("language").GetString()));
        var stops = data.GetProperty("stops");
        Assert.Equal("10.7769", stops[0].GetProperty("coordinates").GetProperty("lat").GetString());
        Assert.Equal("72 Lê Thánh Tôn, Phường Sài Gòn, Thành phố Hồ Chí Minh", stops[0].GetProperty("address").GetString());
    }

    [Fact]
    public async Task Rate_uses_the_smallest_vehicle_that_fits_with_the_quoted_total()
    {
        var (provider, handler, _) = Create();

        var rate = Assert.Single((await provider.GetShippingRatesAsync(RateRequest(2000))).Rates);
        Assert.Equal(("MOTORCYCLE", "MOTORCYCLE", 45000m, "VND", 1), (rate.RateId, rate.ServiceCode, rate.Rate, rate.Currency, rate.DeliveryDays!.Value));

        // 40 kg: quá xe máy (30 kg — giới hạn nhỏ nhất giữa các thành phố) → xe van; danh mục cache, không gọi lại
        await provider.GetShippingRatesAsync(RateRequest(40_000));
        Assert.Contains("\"VAN\"", handler.Calls[^1].Body);
        Assert.Single(handler.Calls, x => x.Path == "/v3/cities");
    }

    [Fact]
    public async Task No_rate_for_multi_parcel_lots_missing_coordinates_oversized_parcels_or_out_of_area_routes()
    {
        var (provider, handler, _) = Create();
        Assert.Empty((await provider.GetShippingRatesAsync(RateRequest(1000, 1000))).Rates);   // một chuyến xe = một kiện
        var noCoordinates = RateRequest(1000);
        noCoordinates.FromAddress = Warehouse(coordinates: false);
        Assert.Empty((await provider.GetShippingRatesAsync(noCoordinates)).Rates);
        Assert.Empty(handler.Calls);
        Assert.Empty((await provider.GetShippingRatesAsync(RateRequest(600_000))).Rates);      // quá mọi loại xe
        Assert.DoesNotContain(handler.Calls, x => x.Path == "/v3/quotations");

        var (outside, _, _) = Create((request, body) => request.RequestUri!.AbsolutePath == "/v3/quotations"
            ? Json("""{"errors":[{"id":"ERR_OUT_OF_SERVICE_AREA","message":"out"}]}""", HttpStatusCode.UnprocessableEntity)
            : Default(request, body));
        Assert.Empty((await outside.GetShippingRatesAsync(RateRequest(1000))).Rates);
    }

    [Fact]
    public async Task Placing_an_order_requotes_then_books_with_e164_phones_and_the_parcel_reference()
    {
        var (provider, handler, _) = Create();

        var shipment = Assert.Single((await provider.BuyLabelAsync(BuyRequest(), default)).ExternalShipments);

        Assert.Equal(["/v3/quotations", "/v3/orders"], handler.Calls.Select(x => x.Path));   // đặt đơn không cần danh mục
        using var body = JsonDocument.Parse(handler.Calls[^1].Body);
        var data = body.RootElement.GetProperty("data");
        Assert.Equal("Q1", data.GetProperty("quotationId").GetString());
        Assert.Equal(("S0", "+842838221111"), (data.GetProperty("sender").GetProperty("stopId").GetString(), data.GetProperty("sender").GetProperty("phone").GetString()));
        var recipient = data.GetProperty("recipients")[0];
        Assert.Equal(("S1", "+84912345678"), (recipient.GetProperty("stopId").GetString(), recipient.GetProperty("phone").GetString()));
        Assert.Equal("OWS7P70A1", data.GetProperty("metadata").GetProperty("reference").GetString());
        Assert.True(data.GetProperty("isPODEnabled").GetBoolean());

        Assert.Equal(("3463513590991397204", "3463513590991397204", "https://share.sandbox.lalamove.com/?VN1", ""),
            (shipment.TrackingCode, shipment.TrackingId, shipment.TrackingUrl, shipment.LabelUrl));
        Assert.Equal((70, "OWS7P70A1", 46000m, "VND"), (shipment.ParcelId, shipment.ExternalShipmentId, shipment.Rate, shipment.Currency));
    }

    [Fact]
    public async Task Problems_known_before_calling_are_clear_refusals_and_server_errors_stay_ambiguous()
    {
        var (provider, handler, _) = Create();
        var noPhone = await Assert.ThrowsAsync<HttpRequestException>(() => provider.BuyLabelAsync(BuyRequest(Customer(phone: null)), default));
        Assert.Equal(HttpStatusCode.BadRequest, noPhone.StatusCode);
        var twoParcels = BuyRequest();
        twoParcels.Parcels.Add(new ParcelBuyLabelRequest { ParcelId = 71, ExternalShipmentId = "OWS7P71A1", ExternalRateId = "MOTORCYCLE" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<HttpRequestException>(() => provider.BuyLabelAsync(twoParcels, default))).StatusCode);
        Assert.Empty(handler.Calls);

        // Lalamove từ chối (4xx) = chắc chắn chưa đặt; lỗi máy chủ = chưa rõ (pipeline giữ chờ đối soát)
        var (rejecting, _, _) = Create((request, body) => request.RequestUri!.AbsolutePath == "/v3/orders"
            ? Json("""{"message":"ERR_INSUFFICIENT_CREDIT"}""", HttpStatusCode.PaymentRequired) : Default(request, body));
        var refused = await Assert.ThrowsAsync<LalamoveApiException>(() => rejecting.BuyLabelAsync(BuyRequest(), default));
        Assert.Equal(("ERR_INSUFFICIENT_CREDIT", HttpStatusCode.PaymentRequired), (refused.Code, refused.StatusCode));

        var (failing, _, _) = Create((request, body) => request.RequestUri!.AbsolutePath == "/v3/orders"
            ? new HttpResponseMessage(HttpStatusCode.BadGateway) : Default(request, body));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Assert.ThrowsAsync<HttpRequestException>(() => failing.BuyLabelAsync(BuyRequest(), default))).StatusCode);
    }

    [Fact]
    public async Task Reconcile_lookup_fails_closed_because_lalamove_cannot_search_by_our_reference()
    {
        var (provider, handler, _) = Create();
        var ex = await Assert.ThrowsAsync<ConflictException>(() => provider.LookupPurchasedLabelsAsync(BuyRequest(), default));
        Assert.Contains("OWS7P70A1", ex.Message);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Cancel_succeeds_on_204_and_reports_a_refusal_once_the_driver_is_on_the_way()
    {
        var (provider, handler, _) = Create((request, _) => request.RequestUri!.AbsolutePath.EndsWith("/1")
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : Json("""{"message":"ERR_CANCELLATION_FORBIDDEN"}""", HttpStatusCode.Conflict));

        var result = await provider.VoidMultiShippingPurchaseAsync(new ShippingPurchaseVoidRequest
        {
            Carrier = "Lalamove",
            Parcels =
            [
                new ParcelShipmentVoidRequest { ParcelId = 1, TrackingCode = "1", ExternalShipmentId = "R1", ExternalRateId = "MOTORCYCLE" },
                new ParcelShipmentVoidRequest { ParcelId = 2, TrackingCode = "2", ExternalShipmentId = "R2", ExternalRateId = "MOTORCYCLE" }
            ]
        }, default);

        Assert.Equal(["DELETE", "DELETE"], handler.Calls.Select(x => x.Method));
        Assert.Equal([(1, true, (string?)null), (2, false, "ERR_CANCELLATION_FORBIDDEN")],
            result.ExternalRefunds.Select(x => (x.ParcelId, x.Success, x.Status)));
    }

    [Theory]
    [InlineData("ASSIGNING_DRIVER", null, ShipmentStatus.PickUpScheduled)]
    [InlineData("ON_GOING", null, ShipmentStatus.PickUpScheduled)]
    [InlineData("PICKED_UP", null, ShipmentStatus.OutForDelivery)]
    [InlineData("COMPLETED", "DELIVERED", ShipmentStatus.Delivered)]
    [InlineData("COMPLETED", "FAILED", ShipmentStatus.DeliveryFailed)]
    [InlineData("PICKED_UP", "FAILED", ShipmentStatus.DeliveryFailed)]
    [InlineData("CANCELED", null, ShipmentStatus.Exception)]   // hãng tự hủy / hết tài xế: người xử lý, không tự hủy kiện
    [InlineData("EXPIRED", null, ShipmentStatus.Exception)]
    [InlineData("REJECTED", null, ShipmentStatus.Exception)]
    public void Status_mapping(string status, string? dropOffPod, ShipmentStatus expected)
    {
        var order = new LalamoveOrder
        {
            Status = status,
            Stops = [new LalamoveStop(), new LalamoveStop { Pod = dropOffPod == null ? null : new LalamovePod { Status = dropOffPod } }]
        };
        Assert.Equal(expected, LalamoveStatusMapper.Map(order));
        Assert.Null(LalamoveStatusMapper.Map(new LalamoveOrder { Status = "SOMETHING_NEW" }));
    }

    // ---------------------------------------------------------------------------------------------
    // WEBHOOK
    // ---------------------------------------------------------------------------------------------

    private sealed class RecordingTracking : IShipmentTrackingService
    {
        public List<CarrierTrackingUpdate> Applied { get; } = [];
        public Task<List<ShipmentTrackingEvent>> GetAllShippingTrackingEventsAsync(int shipmentId) => throw new NotSupportedException();
        public Task<List<ShipmentTrackingEvent>> GetOrderTrackingEventsAsync(int orderId) => throw new NotSupportedException();

        public Task<bool> ApplyCarrierTrackingUpdateAsync(CarrierTrackingUpdate update, CancellationToken cancellationToken)
        {
            Applied.Add(update);
            return Task.FromResult(true);
        }
    }

    private sealed class RecordingCodes : ICarrierTrackingCodes
    {
        public List<(string Old, string New)> Replaced { get; } = [];

        public Task<bool> ReplaceAsync(string oldCode, string newCode, CancellationToken cancellationToken)
        {
            Replaced.Add((oldCode, newCode));
            return Task.FromResult(true);
        }
    }

    private const string WebhookPath = "/api/webhooks/lalamove";

    // Body như Lalamove gửi (có xuống dòng / thụt lề); chữ ký tính trên JSON gọn của "data" (JSON.stringify)
    private static string SignedEvent(string eventType, string compactData, string? secret = null, string apiKey = Key, long timestamp = 1_775_027_867)
    {
        var signature = LalamoveSignature.Sign(secret ?? Secret, timestamp, "POST", WebhookPath, compactData);
        var pretty = JsonSerializer.Serialize(JsonDocument.Parse(compactData).RootElement, new JsonSerializerOptions { WriteIndented = true });
        return $$"""
            {
              "apiKey": "{{apiKey}}",
              "timestamp": {{timestamp}},
              "signature": "{{signature}}",
              "eventId": "A784FE12",
              "eventType": "{{eventType}}",
              "eventVersion": "v3",
              "data": {{pretty}}
            }
            """;
    }

    private static async Task<(int? Status, RecordingTracking Tracking, RecordingCodes Codes, StubHandler Handler)> PostAsync(
        string body, Func<HttpRequestMessage, string, HttpResponseMessage>? respond = null)
    {
        var (provider, handler, options) = Create(respond ?? ((_, _) => Json(
            """{"data":{"orderId":"3463513590991397204","status":"COMPLETED","stops":[{"stopId":"S0"},{"stopId":"S1","POD":{"status":"DELIVERED"}}]}}""")));
        var tracking = new RecordingTracking();
        var codes = new RecordingCodes();
        var controller = new LalamoveWebhookController(tracking, codes, provider, Options.Create(options), NullLogger<LalamoveWebhookController>.Instance);
        var http = new DefaultHttpContext();
        http.Request.Path = WebhookPath;
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        var result = await controller.ReceiveAsync(default);
        return ((result as IStatusCodeActionResult)?.StatusCode, tracking, codes, handler);
    }

    [Fact]
    public async Task Signed_status_event_is_verified_then_the_order_is_read_back_instead_of_trusting_the_payload()
    {
        // Payload nói PICKED_UP, đơn thật đã COMPLETED → áp Delivered theo trạng thái đọc lại
        var (status, tracking, _, handler) = await PostAsync(SignedEvent("ORDER_STATUS_CHANGED",
            """{"order":{"orderId":"3463513590991397204","market":"VN_SGN","previousStatus":"ON_GOING","status":"PICKED_UP"},"updatedAt":"2026-04-01T15:17.00Z"}"""));

        Assert.Equal(200, status);
        Assert.Equal("/v3/orders/3463513590991397204", Assert.Single(handler.Calls).Path);
        var update = Assert.Single(tracking.Applied);
        Assert.Equal(("3463513590991397204", ShipmentStatus.Delivered), (update.TrackingCode, update.Status));
    }

    [Fact]
    public async Task Wrong_signature_or_key_is_rejected_and_empty_or_unknown_events_are_acknowledged()
    {
        const string data = """{"order":{"orderId":"1","status":"COMPLETED"}}""";
        Assert.Equal(401, (await PostAsync(SignedEvent("ORDER_STATUS_CHANGED", data, secret: "sk_test_other"))).Status);
        Assert.Equal(401, (await PostAsync(SignedEvent("ORDER_STATUS_CHANGED", data, apiKey: "pk_test_other"))).Status);

        // Lalamove thử kết nối bằng body rỗng khi đăng ký URL; sự kiện chưa dùng (ví): 200, không gọi API
        var empty = await PostAsync("");
        Assert.Equal((200, 0), (empty.Status, empty.Handler.Calls.Count));
        var wallet = await PostAsync(SignedEvent("WALLET_BALANCE_CHANGED", """{"balance":{"amount":"100"}}"""));
        Assert.Equal((200, 0, 0), (wallet.Status, wallet.Handler.Calls.Count, wallet.Tracking.Applied.Count));
    }

    [Fact]
    public async Task Replaced_order_moves_the_parcel_to_the_new_order_id_then_applies_its_status()
    {
        var (status, tracking, codes, _) = await PostAsync(SignedEvent("ORDER_REPLACED",
            """{"order":{"orderId":"3463513590991397328"},"prevOrderId":"3463513590991397305","updatedAt":"2026-04-01T15:39.00Z"}"""));

        Assert.Equal(200, status);
        Assert.Equal(("3463513590991397305", "3463513590991397328"), Assert.Single(codes.Replaced));
        Assert.Equal("3463513590991397328", Assert.Single(tracking.Applied).TrackingCode);
    }

    [Fact]
    public async Task Order_read_back_failure_asks_lalamove_to_retry()
    {
        var (status, tracking, _, _) = await PostAsync(SignedEvent("ORDER_STATUS_CHANGED", """{"order":{"orderId":"9","status":"PICKED_UP"}}"""),
            (_, _) => new HttpResponseMessage(HttpStatusCode.BadGateway));
        Assert.Equal(503, status);
        Assert.Empty(tracking.Applied);
    }

    [Fact]
    public void Phone_numbers_are_normalised_to_e164_for_vietnam()
    {
        var (provider, _, _) = Create();
        Assert.Equal("+84912345678", provider.E164("0912 345 678"));
        Assert.Equal("+84912345678", provider.E164("84912345678"));
        Assert.Equal("+84912345678", provider.E164("+84 912-345-678"));
        Assert.Null(provider.E164("12345"));
        Assert.Null(provider.E164(" "));
    }

    // Mã vận đơn được thay (cancel-and-clone): kiện + vận đơn đi theo mã mới; gọi lại không đổi gì; mã lạ → false
    [Fact]
    public async Task Tracking_code_replacement_moves_parcels_and_is_idempotent()
    {
        var (app, orderId, oldCode) = await Workflows.OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        Task<bool> Replace(string from, string to) => app.RunAsync(sp => sp.GetRequiredService<ICarrierTrackingCodes>().ReplaceAsync(from, to, default));

        Assert.True(await Replace(oldCode, "NEW-1"));
        Assert.True(await Replace(oldCode, "NEW-1"));   // gửi lại: đã ở mã mới
        Assert.False(await Replace("UNKNOWN", "NEW-2"));

        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<OrderWarehouseShipmentParcelProvider>().AnyAsync(x => x.TrackingNumber == oldCode));
        Assert.True(await db.Set<OrderWarehouseShipmentParcelProvider>().AnyAsync(x => x.TrackingNumber == "NEW-1"));
        Assert.True(await db.Set<OrderWarehouseShipment>().AnyAsync(x => x.OrderWarehouse.OrderId == orderId && x.TrackingCode == "NEW-1"));
        Assert.False(await db.Set<OrderWarehouseShipment>().AnyAsync(x => x.TrackingCode == oldCode));
    }
}

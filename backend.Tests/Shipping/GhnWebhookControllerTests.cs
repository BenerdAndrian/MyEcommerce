using System.Net;
using System.Text;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Shipping;

// Webhook GHN thật (controller + GhnProvider thật với HttpMessageHandler giả, KHÔNG gọi mạng).
// Kiểm thứ tự xác thực: cấu hình → header bí mật → payload → loại sự kiện → shop của hệ thống → đọc lại trạng thái từ GHN.
// Token/shop ở đây là giá trị test.
public class GhnWebhookControllerTests
{
    private const string Header = "X-Test-Webhook";
    private const string Token = "webhook-token-test";
    private const string DefaultShop = "111";

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add(request.RequestUri!.PathAndQuery + " shop=" + request.Headers.GetValues("ShopId").Single());
            return Task.FromResult(respond(request));
        }
    }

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

    private static HttpResponseMessage Detail(string status) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            $$"""{ "code": 200, "message": "Success", "data": { "order_code": "L8TEST", "status": "{{status}}", "shop_id": 111, "updated_date": "2026-10-14T03:00:00Z" } }""",
            Encoding.UTF8,
            "application/json")
    };

    private sealed class Run : IDisposable
    {
        public SqliteTestDb Sqlite { get; } = new();
        public RecordingTracking Tracking { get; } = new();
        public StubHandler Handler { get; }
        public GhnOptions Options { get; }

        public Run(Func<HttpRequestMessage, HttpResponseMessage> respond, string webhookToken = Token)
        {
            var baseUrl = $"https://t{Guid.NewGuid():N}.test/shiip/public-api/";
            Handler = new StubHandler(respond);
            Options = new GhnOptions
            {
                TokenApi = "test-token-not-real",
                ShopId = DefaultShop,
                BaseUrl = baseUrl,
                WebhookHeaderName = Header,
                WebhookToken = webhookToken
            };
        }

        public async Task<IActionResult> PostAsync(string body, string? token = Token)
        {
            var options = Microsoft.Extensions.Options.Options.Create(Options);
            var provider = new GhnProvider(
                new HttpClient(Handler) { BaseAddress = new Uri(Options.BaseUrl) },
                options,
                TimeProvider.System,
                NullLogger<GhnProvider>.Instance);
            await using var db = Sqlite.CreateContext();
            var controller = new GhnWebhookController(Tracking, provider, new CarrierShopAccounts(db), options, NullLogger<GhnWebhookController>.Instance);

            var http = new DefaultHttpContext();
            http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            if (token != null)
                http.Request.Headers[Header] = token;
            controller.ControllerContext = new ControllerContext { HttpContext = http };

            return await controller.ReceiveAsync(default);
        }

        public void Dispose() => Sqlite.Dispose();
    }

    private static string Payload(string type = "switch_status", long shopId = 111, string status = "cancel", string orderCode = "L8TEST") =>
        $$"""{ "ShopID": {{shopId}}, "OrderCode": "{{orderCode}}", "Type": "{{type}}", "Status": "{{status}}", "Time": "2026-10-14T02:00:00Z" }""";

    private static int? Code(IActionResult result) => (result as IStatusCodeActionResult)?.StatusCode;

    [Fact]
    public async Task Status_is_read_back_from_ghn_and_the_payload_status_is_not_trusted()
    {
        using var run = new Run(_ => Detail("delivered"));

        Assert.Equal(200, Code(await run.PostAsync(Payload(status: "cancel"))));

        var update = Assert.Single(run.Tracking.Applied);
        Assert.Equal(("L8TEST", ShipmentStatus.Delivered, "GHN: delivered"), (update.TrackingCode, update.Status, update.Description));
        Assert.Equal(new DateTime(2026, 10, 14, 3, 0, 0, DateTimeKind.Utc), update.OccurredAt);
        Assert.Equal("/shiip/public-api/v2/shipping-order/detail?order_code=L8TEST shop=111", Assert.Single(run.Handler.Calls));
    }

    [Fact]
    public async Task Missing_configuration_answers_503_and_a_wrong_or_missing_header_401_before_reading_the_body()
    {
        using (var unconfigured = new Run(_ => Detail("delivered"), webhookToken: ""))
            Assert.Equal(503, Code(await unconfigured.PostAsync(Payload())));

        using var run = new Run(_ => Detail("delivered"));
        Assert.Equal(401, Code(await run.PostAsync("not json", token: "wrong")));
        Assert.Equal(401, Code(await run.PostAsync(Payload(), token: null)));
        Assert.Empty(run.Handler.Calls);
        Assert.Empty(run.Tracking.Applied);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "ShopID": 111, "Type": "switch_status" }""")]
    [InlineData("null")]
    public async Task Malformed_payload_or_missing_order_code_is_400(string body)
    {
        using var run = new Run(_ => Detail("delivered"));

        Assert.Equal(400, Code(await run.PostAsync(body)));
        Assert.Empty(run.Handler.Calls);
    }

    [Fact]
    public async Task Non_status_events_are_acknowledged_without_calling_ghn()
    {
        using var run = new Run(_ => Detail("delivered"));

        Assert.Equal(200, Code(await run.PostAsync(Payload(type: "update_weight"))));
        Assert.Empty(run.Handler.Calls);
        Assert.Empty(run.Tracking.Applied);
    }

    [Fact]
    public async Task Foreign_shop_is_rejected_but_a_warehouse_shop_of_the_system_is_accepted()
    {
        using var run = new Run(_ => Detail("transporting"));

        Assert.Equal(401, Code(await run.PostAsync(Payload(shopId: 999))));
        Assert.Empty(run.Handler.Calls);

        // Kho 1 có shop GHN riêng (GHN = Id 1 trong danh mục)
        await using (var db = run.Sqlite.CreateContext())
        {
            db.Set<WarehouseShippingProvider>().Add(new WarehouseShippingProvider
                { WarehouseId = 1, ShipmentProviderId = 1, IsEnabled = true, ExternalShopId = "999", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        Assert.Equal(200, Code(await run.PostAsync(Payload(shopId: 999))));
        Assert.EndsWith("shop=999", Assert.Single(run.Handler.Calls));
        Assert.Equal(ShipmentStatus.InTransit, Assert.Single(run.Tracking.Applied).Status);
    }

    // Sự cố (mất / hỏng) đọc lại từ GHN → chuyển cho tracking dưới dạng Exception (hành trình + báo Admin / kho, kiện không đổi)
    [Fact]
    public async Task Incident_status_is_forwarded_as_an_exception()
    {
        using var run = new Run(_ => Detail("lost"));
        Assert.Equal(200, Code(await run.PostAsync(Payload())));
        Assert.Equal(ShipmentStatus.Exception, Assert.Single(run.Tracking.Applied).Status);
    }

    // GHN lỗi 5xx → 503 để GHN gửi lại; đơn không có ở GHN / trạng thái lạ → 200, không đổi parcel
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, null, 503)]
    [InlineData(HttpStatusCode.BadRequest, null, 200)]
    [InlineData(HttpStatusCode.OK, "some_new_status", 200)]
    public async Task Unverifiable_or_unmapped_states_change_nothing(HttpStatusCode carrierStatus, string? ghnStatus, int expected)
    {
        using var run = new Run(_ => carrierStatus == HttpStatusCode.OK
            ? Detail(ghnStatus!)
            : new HttpResponseMessage(carrierStatus)
            {
                Content = new StringContent(
                    carrierStatus == HttpStatusCode.BadRequest
                        ? """{ "code": 400, "message": "Lỗi gọi API: corev2_tenant_order_detail - Đơn hàng không tồn tại", "data": null }"""
                        : """{ "code": 500, "message": "Internal error", "data": null }""",
                    Encoding.UTF8,
                    "application/json")
            });

        Assert.Equal(expected, Code(await run.PostAsync(Payload())));
        Assert.Single(run.Handler.Calls);
        Assert.Empty(run.Tracking.Applied);
    }
}

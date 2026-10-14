using System.Net;
using System.Text;

namespace backend.Tests.Shipping;

// EasyPostProvider thật với HttpMessageHandler giả (KHÔNG gọi mạng). JSON theo cấu trúc Shipment/Order/
// PostageLabel/Tracker trong tài liệu API EasyPost (snake_case, rate là chuỗi, label_resolution là số).
// Kiểm tra mapping, không chứng minh API thật trả đúng như vậy.
public class EasyPostProviderMappingTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path)> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request.Method, request.RequestUri!.AbsolutePath));
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (EasyPostProvider Provider, StubHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.easypost.com/v2/") };
        return (new EasyPostProvider(client), handler);
    }

    private static string Shipment(string id, bool purchased, string tracking = "9400100208303109498216") => $$"""
    {
      "id": "{{id}}",
      "object": "Shipment",
      "mode": "test",
      "created_at": "2026-10-14T03:00:00Z",
      "status": "{{(purchased ? "unknown" : "unknown")}}",
      "tracking_code": {{(purchased ? $"\"{tracking}\"" : "null")}},
      "selected_rate": {{(purchased ? """{ "id": "rate_1", "object": "Rate", "service": "GroundAdvantage", "carrier": "USPS", "rate": "5.93", "currency": "USD", "delivery_days": 3, "delivery_date_guaranteed": false }""" : "null")}},
      "postage_label": {{(purchased ? """{ "id": "pl_1", "object": "PostageLabel", "created_at": "2026-10-14T03:00:01Z", "label_date": "2026-10-14T03:00:01Z", "label_resolution": 300, "label_size": "4x6", "label_type": "default", "label_file_type": "image/png", "label_url": "https://easypost-files.s3.amazonaws.com/files/postage_label/test.png", "label_pdf_url": null, "label_zpl_url": null, "label_epl2_url": null }""" : "null")}},
      "tracker": {{(purchased ? $$"""{ "id": "trk_1", "object": "Tracker", "tracking_code": "{{tracking}}", "status": "pre_transit", "carrier": "USPS", "public_url": "https://track.easypost.com/test" }""" : "null")}}
    }
    """;

    private static BuyLabelRequest Request(params string[] externalShipmentIds) => new()
    {
        ExternalOrderId = null,
        Parcels = externalShipmentIds
            .Select((id, i) => new ParcelBuyLabelRequest
            {
                ParcelId = 100 + i,
                ExternalShipmentId = id,
                ExternalRateId = "rate_1",
                RequestBody = new LabelBuyRequestBody { Carrier = "USPS", Service = "GroundAdvantage" }
            })
            .ToList()
    };

    [Fact]
    public async Task Single_parcel_purchase_maps_tracking_label_rate_and_currency()
    {
        var (provider, handler) = Create(_ => Json(Shipment("shp_1", purchased: true)));

        var result = await provider.BuyLabelAsync(Request("shp_1"), default);

        var label = Assert.Single(result.ExternalShipments);
        Assert.Equal(100, label.ParcelId);
        Assert.Equal("9400100208303109498216", label.TrackingCode);
        Assert.Equal("https://easypost-files.s3.amazonaws.com/files/postage_label/test.png", label.LabelUrl);
        Assert.Equal("https://track.easypost.com/test", label.TrackingUrl);
        Assert.Equal(5.93m, label.Rate);
        Assert.Equal("USD", label.Currency);
        Assert.Equal("USPS", label.Carrier);
        Assert.Equal("GroundAdvantage", label.Service);
        Assert.Equal((HttpMethod.Post, "/v2/shipments/shp_1/buy"), Assert.Single(handler.Calls));
    }

    [Fact]
    public async Task Multi_parcel_purchase_buys_the_order_once_and_maps_shipments_in_parcel_order()
    {
        var order = $$"""
        { "id": "order_1", "object": "Order", "created_at": "2026-10-14T03:00:00Z",
          "shipments": [ {{Shipment("shp_a", true, "TRACKA")}}, {{Shipment("shp_b", true, "TRACKB")}} ] }
        """;
        var (provider, handler) = Create(_ => Json(order));
        var request = Request("shp_a", "shp_b");
        request.ExternalOrderId = "order_1";

        var result = await provider.BuyMultiParcelLabelAsync(request, default);

        Assert.Equal((HttpMethod.Post, "/v2/orders/order_1/buy"), Assert.Single(handler.Calls));
        Assert.Equal(["TRACKA", "TRACKB"], result.ExternalShipments.Select(x => x.TrackingCode));
        Assert.Equal([100, 101], result.ExternalShipments.Select(x => x.ParcelId));
    }

    [Fact]
    public async Task Lookup_reads_shipments_without_buying_and_returns_only_purchased_ones()
    {
        var (provider, handler) = Create(req => Json(req.RequestUri!.AbsolutePath.EndsWith("shp_bought")
            ? Shipment("shp_bought", purchased: true)
            : Shipment("shp_open", purchased: false)));

        var bought = await provider.LookupPurchasedLabelsAsync(Request("shp_bought"), default);
        var open = await provider.LookupPurchasedLabelsAsync(Request("shp_open"), default);

        Assert.Single(bought.ExternalShipments);
        Assert.Empty(open.ExternalShipments);
        Assert.All(handler.Calls, c => Assert.Equal(HttpMethod.Get, c.Method));
    }

    [Fact]
    public async Task Carrier_rejection_surfaces_as_http_status_so_packing_can_release_the_claim()
    {
        var (provider, _) = Create(_ => Json("""{ "error": { "code": "SHIPMENT.POSTAGE.FAILURE", "message": "rate expired" } }""", HttpStatusCode.UnprocessableEntity));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => provider.BuyLabelAsync(Request("shp_1"), default));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex.StatusCode);
    }

    [Fact]
    public async Task Rate_request_converts_grams_and_centimeters_to_ounces_and_inches()
    {
        string? body = null;
        var (provider, _) = Create(req =>
        {
            body = req.Content!.ReadAsStringAsync().Result;
            return Json("""{ "id": "shp_1", "rates": [ { "id": "rate_1", "service": "GroundAdvantage", "carrier": "USPS", "rate": "5.93", "currency": "USD", "delivery_days": null } ] }""");
        });

        var response = await provider.GetShippingRatesAsync(new CreateShippingRateDto
        {
            FromAddress = new Address { Street = "417 Montgomery Street", FirstUnitLocation = "CA", SecondUnitLocation = "San Francisco", Zip = "94104", Country = "US" },
            ToAddress = new Address { Street = "179 N Harbor Dr", FirstUnitLocation = "CA", SecondUnitLocation = "Redondo Beach", Zip = "90277", Country = "US" },
            // 500 g, 20 x 15 x 10 cm
            ParcelSpec = [new ParcelSpecDto { TotalWeight = 500m, Length = 20m, Width = 15m, Height = 10m }]
        });

        using var json = System.Text.Json.JsonDocument.Parse(body!);
        var parcel = json.RootElement.GetProperty("shipment").GetProperty("parcel");
        Assert.Equal(17.7m, parcel.GetProperty("weight").GetDecimal());  // 17.637 oz → lên 17.7
        Assert.Equal(7.9m, parcel.GetProperty("length").GetDecimal());   // 7.874 in
        Assert.Equal(6.0m, parcel.GetProperty("width").GetDecimal());    // 5.906 in
        Assert.Equal(4.0m, parcel.GetProperty("height").GetDecimal());   // 3.937 in

        var rate = Assert.Single(response.Rates);
        Assert.Equal(5.93m, rate.Rate);
        Assert.Null(rate.DeliveryDays);
    }
}

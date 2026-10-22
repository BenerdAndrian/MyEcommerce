using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Shipping;

// s15h: một lượt của TrackingReconcileWorker (con trỏ xoay vòng, lỗi 1 kiện không chặn kiện khác) và
// EasyPostWebhookController.ReceiveAsync thật (secret / chữ ký / payload / áp tracking). Không gọi mạng.
public class TrackingReconcileWorkerTests
{
    private sealed class FakeReconcile : ITrackingReconcileService
    {
        public List<TrackingReconcileCandidate> All { get; } = [];
        public HashSet<string> Failing { get; } = [];
        public List<string> Reconciled { get; } = [];
        public List<(int After, int Take)> Queries { get; } = [];

        public Task<List<TrackingReconcileCandidate>> GetDueAsync(int afterParcelProviderId, DateTime now, int take, CancellationToken cancellationToken)
        {
            Queries.Add((afterParcelProviderId, take));
            return Task.FromResult(All.Where(x => x.ParcelProviderId > afterParcelProviderId).OrderBy(x => x.ParcelProviderId).Take(take).ToList());
        }

        public Task<bool> ReconcileAsync(TrackingReconcileCandidate candidate, CancellationToken cancellationToken)
        {
            if (Failing.Contains(candidate.TrackingNumber))
                throw new HttpRequestException("carrier timeout");
            Reconciled.Add(candidate.TrackingNumber);
            return Task.FromResult(true);
        }
    }

    private static (TrackingReconcileWorker Worker, FakeReconcile Fake) Worker(int batchSize)
    {
        var fake = new FakeReconcile();
        for (var i = 1; i <= 5; i++)
            fake.All.Add(new TrackingReconcileCandidate(i * 10, $"TRK{i}", "GHN", 1));

        var services = new ServiceCollection().AddSingleton<ITrackingReconcileService>(fake).BuildServiceProvider();
        var worker = new TrackingReconcileWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new TrackingReconcileOptions { Enabled = true, BatchSize = batchSize }),
            TimeProvider.System,
            NullLogger<TrackingReconcileWorker>.Instance);
        return (worker, fake);
    }

    [Fact]
    public async Task Each_pass_continues_after_the_cursor_and_wraps_to_the_start_when_the_list_ends()
    {
        var (worker, fake) = Worker(batchSize: 2);

        var cursor = await worker.RunOnceAsync(0, default);
        Assert.Equal(20, cursor);
        cursor = await worker.RunOnceAsync(cursor, default);
        Assert.Equal(40, cursor);
        cursor = await worker.RunOnceAsync(cursor, default);
        Assert.Equal(0, cursor);   // lượt cuối không đầy → quét lại từ đầu

        Assert.Equal(["TRK1", "TRK2", "TRK3", "TRK4", "TRK5"], fake.Reconciled);
        Assert.Equal([(0, 2), (20, 2), (40, 2)], fake.Queries);
    }

    [Fact]
    public async Task A_failing_parcel_is_logged_and_does_not_stop_the_others()
    {
        var (worker, fake) = Worker(batchSize: 50);
        fake.Failing.Add("TRK2");

        Assert.Equal(0, await worker.RunOnceAsync(0, default));
        Assert.Equal(["TRK1", "TRK3", "TRK4", "TRK5"], fake.Reconciled);
    }

    [Fact]
    public async Task Cancellation_stops_the_pass()
    {
        var (worker, fake) = Worker(batchSize: 50);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => worker.RunOnceAsync(0, cts.Token));
        Assert.Empty(fake.Reconciled);
    }

    // ---- EasyPost webhook (controller thật)
    private const string Secret = "whsec_test_only";

    private sealed class RecordingTracking(bool result = true) : IShipmentTrackingService
    {
        public List<CarrierTrackingUpdate> Applied { get; } = [];
        public Task<List<ShipmentTrackingEvent>> GetAllShippingTrackingEventsAsync(int shipmentId) => throw new NotSupportedException();
        public Task<List<ShipmentTrackingEvent>> GetOrderTrackingEventsAsync(int orderId) => throw new NotSupportedException();

        public Task<bool> ApplyCarrierTrackingUpdateAsync(CarrierTrackingUpdate update, CancellationToken cancellationToken)
        {
            Applied.Add(update);
            return Task.FromResult(result);
        }
    }

    private static string Sign(string body) =>
        "hmac-sha256-hex=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

    private static async Task<int?> PostAsync(RecordingTracking tracking, string body, string? signature, string? secret = Secret)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["EasyPost:WebhookSecret"] = secret })
            .Build();
        var controller = new EasyPostWebhookController(tracking, configuration, NullLogger<EasyPostWebhookController>.Instance);
        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        if (signature != null)
            http.Request.Headers["X-Hmac-Signature"] = signature;
        controller.ControllerContext = new ControllerContext { HttpContext = http };

        return (await controller.ReceiveAsync(default) as IStatusCodeActionResult)?.StatusCode;
    }

    private const string Delivered = """
    { "description": "tracker.updated", "result": { "tracking_code": "EZ1", "status": "delivered",
      "tracking_details": [ { "message": "Delivered", "datetime": "2026-10-12T09:30:00Z" } ] } }
    """;

    [Fact]
    public async Task Signed_tracker_event_is_applied_and_unknown_parcels_still_answer_200()
    {
        var tracking = new RecordingTracking(result: false);

        Assert.Equal(200, await PostAsync(tracking, Delivered, Sign(Delivered)));

        var update = Assert.Single(tracking.Applied);
        Assert.Equal(("EZ1", ShipmentStatus.Delivered, "Delivered"), (update.TrackingCode, update.Status, update.Description));
    }

    [Fact]
    public async Task Missing_secret_bad_signature_ignored_events_and_malformed_payloads()
    {
        var tracking = new RecordingTracking();

        Assert.Equal(503, await PostAsync(tracking, Delivered, Sign(Delivered), secret: ""));
        Assert.Equal(401, await PostAsync(tracking, Delivered, null));
        Assert.Equal(401, await PostAsync(tracking, Delivered, Sign(Delivered + " ")));

        const string other = """{ "description": "batch.created", "result": {} }""";
        Assert.Equal(200, await PostAsync(tracking, other, Sign(other)));

        // Chữ ký đúng nhưng nội dung hỏng: 400, không phải 500 (EasyPost sẽ gửi lại mãi)
        foreach (var bad in new[] { "not json", """{ "description": "tracker.updated", "result": "x" }""" })
            Assert.Equal(400, await PostAsync(tracking, bad, Sign(bad)));

        Assert.Empty(tracking.Applied);
    }
}

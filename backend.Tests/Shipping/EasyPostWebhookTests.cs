using System.Security.Cryptography;
using System.Text;

namespace backend.Tests.Shipping;

public class EasyPostWebhookTests
{
    private const string Secret = "whsec_tést";

    private static string Sign(byte[] body, string secret)
    {
        var key = Encoding.UTF8.GetBytes(secret.Normalize(NormalizationForm.FormKD));
        return "hmac-sha256-hex=" + Convert.ToHexString(HMACSHA256.HashData(key, body)).ToLowerInvariant();
    }

    private static byte[] Body(string description, string status, string trackingCode = "EZ1000")
    {
        return Encoding.UTF8.GetBytes($$"""
        {
          "description": "{{description}}",
          "result": {
            "tracking_code": "{{trackingCode}}",
            "status": "{{status}}",
            "tracking_details": [
              { "message": "Picked up", "datetime": "2026-10-10T08:00:00Z" },
              { "message": "Delivered to front door", "datetime": "2026-10-12T09:30:00Z" }
            ]
          }
        }
        """);
    }

    [Fact]
    public void Valid_signature_is_accepted_case_insensitively()
    {
        var body = Body("tracker.updated", "delivered");
        var header = Sign(body, Secret);

        Assert.True(EasyPostWebhookController.IsValidSignature(body, header, Secret));
        Assert.True(EasyPostWebhookController.IsValidSignature(body, header.ToUpperInvariant(), Secret));
    }

    [Fact]
    public void Tampered_body_wrong_secret_or_missing_prefix_is_rejected()
    {
        var body = Body("tracker.updated", "delivered");
        var header = Sign(body, Secret);

        Assert.False(EasyPostWebhookController.IsValidSignature(Body("tracker.updated", "in_transit"), header, Secret));
        Assert.False(EasyPostWebhookController.IsValidSignature(body, header, "other"));
        Assert.False(EasyPostWebhookController.IsValidSignature(body, header["hmac-sha256-hex=".Length..], Secret));
        Assert.False(EasyPostWebhookController.IsValidSignature(body, "", Secret));
    }

    [Fact]
    public void Tracker_event_is_parsed_with_latest_detail()
    {
        var update = EasyPostWebhookController.ParseTrackerEvent(Body("tracker.updated", "delivered"));

        Assert.NotNull(update);
        Assert.Equal("EZ1000", update!.TrackingCode);
        Assert.Equal(ShipmentStatus.Delivered, update.Status);
        Assert.Equal("Delivered to front door", update.Description);
        Assert.Equal(new DateTime(2026, 10, 12, 9, 30, 0, DateTimeKind.Utc), update.OccurredAt);
    }

    [Theory]
    [InlineData("batch.created", "delivered")]
    [InlineData("tracker.updated", "unknown")]
    public void Other_events_and_unknown_statuses_are_ignored(string description, string status)
    {
        Assert.Null(EasyPostWebhookController.ParseTrackerEvent(Body(description, status)));
    }

    [Theory]
    [InlineData(ParcelStatus.LabelPurchased, ParcelStatus.InTransit, true)]
    [InlineData(ParcelStatus.InTransit, ParcelStatus.Delivered, true)]
    [InlineData(ParcelStatus.Delivered, ParcelStatus.InTransit, false)]   // out-of-order event
    [InlineData(ParcelStatus.InTransit, ParcelStatus.InTransit, false)]   // duplicate event
    [InlineData(ParcelStatus.DeliveryFailed, ParcelStatus.OutForDelivery, true)] // redelivery
    [InlineData(ParcelStatus.Packing, ParcelStatus.InTransit, false)]     // no label yet
    [InlineData(ParcelStatus.Cancelled, ParcelStatus.Delivered, false)]
    [InlineData(ParcelStatus.Delivered, ParcelStatus.Returned, true)]
    public void Parcel_status_only_moves_forward(ParcelStatus current, ParcelStatus next, bool allowed)
    {
        Assert.Equal(allowed, ShipmentTrackingService.CanMoveTo(current, next));
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Giao thất bại (design/failed-delivery.md DF1–DF6, user duyệt 2026-11-01): mọi thao tác của shop ghi một dòng (ai / lúc nào / lý do /
// kết quả của hãng) — money trail, không sửa / xóa. Kho nhận lại hàng một lần mỗi shipment, Admin chốt tiền một lần mỗi đơn (unique có lọc).
public enum FailedDeliveryActionType
{
    // DF1: yêu cầu hãng giao lại (GHN switch-status/storing)
    Redeliver = 0,
    // DF1: cho hoàn về shop (GHN switch-status/return)
    ReturnToSender = 1,
    // DF2: kho xác nhận hàng hoàn đã về (đếm tốt / hỏng)
    ReceivedBack = 2,
    // DF3/DF4: Admin chốt tiền + kết cục đơn
    Resolved = 3
}

// DF3: lỗi thuộc về ai — quyết định khoản hoàn
public enum FailedDeliveryFault
{
    // Shop / hãng (giao sai giờ, mất liên lạc do hãng…) → hoàn toàn bộ tiền hàng + phí ship của phần hoàn về
    ShopOrCarrier = 0,
    // Khách từ chối / không liên lạc được → hoàn tiền hàng, giữ phí ship, trừ phí hoàn (Shipping.RefusedDeliveryReturnFee)
    Customer = 1
}

public class FailedDeliveryAction : Entity
{
    public int OrderId { get; set; }
    public int? ShipmentId { get; set; }
    public FailedDeliveryActionType Action { get; set; }
    public string? Reason { get; set; }
    public int UserId { get; set; }
    public DateTime At { get; set; }
    // Kết quả từng mã vận đơn từ hãng (DF1) / chi tiết đếm hàng (DF2) / lỗi + số tiền (DF3), JSON ngắn để đối chiếu
    public string? Detail { get; set; }
}

public class FailedDeliveryActionConfiguration : IEntityTypeConfiguration<FailedDeliveryAction>
{
    public void Configure(EntityTypeBuilder<FailedDeliveryAction> builder)
    {
        builder.ToTable("FailedDeliveryActions");
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => x.OrderId);
        // ⚙️ Kho nhận lại hàng một lần / shipment; Admin chốt một lần / đơn (hai request cùng lúc → một bên 409)
        builder.HasIndex(x => new { x.ShipmentId, x.Action }).IsUnique()
            .HasFilter($"[Action] = {(int)FailedDeliveryActionType.ReceivedBack}");
        builder.HasIndex(x => new { x.OrderId, x.Action }).IsUnique()
            .HasDatabaseName("IX_FailedDeliveryActions_OrderId_Resolved")
            .HasFilter($"[Action] = {(int)FailedDeliveryActionType.Resolved}");
    }
}

// Sự kiện: đơn giao thất bại chưa ai xử lý quá N giờ (DF6)
public sealed record FailedDeliveryUnhandled(int OrderId, int ShipmentId, int WarehouseId, int Hours) : DomainEvent;

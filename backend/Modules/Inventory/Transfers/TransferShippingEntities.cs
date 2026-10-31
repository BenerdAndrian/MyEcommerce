using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v (user 2026-10-28): phiếu điều chuyển đi bằng vận chuyển nội bộ (T4 v1) HOẶC qua nhà vận chuyển (mua label như đơn
// hàng: provider kho đi bật cho tuyến, không hardcode mã provider). Cùng kỹ thuật chống mua trùng / mất label với packing:
// giành quyền (UPDATE có điều kiện) → lưu ý định (mã tham chiếu từng kiện) → gọi provider → lưu kết quả; lỗi mơ hồ giữ
// PurchaseInProgress để đối soát (chỉ đọc). Tracking của hãng (webhook / đối soát) → tự ghi "đã xuất" khi hãng lấy hàng,
// báo kho đến khi hãng giao; kho đến vẫn xác nhận số thực nhận (ReceiveAsync).
public enum TransferShippingMode
{
    // Nhân viên / xe của shop (ghi người giao, mã tham chiếu tùy chọn)
    Internal = 0,
    Carrier = 1
}

public enum TransferLabelStatus
{
    NotQuoted = 0,
    Quoted = 1,
    // ⚙️ Đã giành quyền mua, đang / chưa rõ kết quả → không mua lại trước khi đối soát
    PurchaseInProgress = 2,
    Purchased = 3,
    // Provider từ chối rõ ràng / đối soát xác nhận chưa mua → lấy giá + mua lại được
    Failed = 4,
    Voided = 5
}

public enum TransferParcelStatus
{
    Pending = 0,
    LabelPurchased = 1,
    InTransit = 2,
    Delivered = 3,
    // Giao thất bại / hoàn / hủy ở hãng
    Problem = 4,
    Voided = 5
}

public class StockTransferShipment
{
    // 1–1 với phiếu điều chuyển
    public int StockTransferId { get; set; }
    public TransferLabelStatus Status { get; set; }
    // Mỗi lần mua một số mới (mã tham chiếu kiện có attempt → mua lại sau void / thất bại không trùng mã ở provider)
    public long Attempt { get; set; }
    public string? ProviderCode { get; set; }
    public string? Carrier { get; set; }
    public string? Service { get; set; }
    public string? RateId { get; set; }
    public decimal? Rate { get; set; }
    public string? Currency { get; set; }
    // Giá + external shipment (EasyPost) của lần báo giá gần nhất: mua chỉ được theo đúng báo giá còn hạn
    public string? QuoteJson { get; set; }
    public DateTime? QuotedAt { get; set; }
    public DateTime? ClaimedAt { get; set; }
    public DateTime? PurchasedAt { get; set; }
    public DateTime? VoidedAt { get; set; }
    public DateTime? PickedUpAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string? LastError { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<StockTransferParcel> Parcels { get; set; } = [];
}

public class StockTransferParcel : Entity
{
    public int StockTransferId { get; set; }
    // gram / cm
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
    // Giá trị khai báo = giá vốn bình quân × số lượng hàng trong kiện (tiền tệ gốc)
    public decimal DeclaredValue { get; set; }
    // JSON [{ variantId, quantity }] — hàng trong kiện (khai báo cho hãng)
    public string ItemsJson { get; set; } = "[]";
    public TransferParcelStatus Status { get; set; }
    // Mã tham chiếu / external shipment (ý định, lưu TRƯỚC khi gọi provider) + kết quả
    public string? ExternalShipmentId { get; set; }
    public string? ExternalRateId { get; set; }
    public string? TrackingCode { get; set; }
    public string? TrackingUrl { get; set; }
    public string? LabelUrl { get; set; }
    public DateTime? StatusAt { get; set; }
}

public class StockTransferShipmentConfiguration : IEntityTypeConfiguration<StockTransferShipment>
{
    public void Configure(EntityTypeBuilder<StockTransferShipment> builder)
    {
        builder.ToTable("StockTransferShipments");
        builder.HasKey(x => x.StockTransferId);
        builder.Property(x => x.StockTransferId).ValueGeneratedNever();
        builder.Property(x => x.Status).IsConcurrencyToken();
        builder.Property(x => x.ProviderCode).HasMaxLength(50);
        builder.Property(x => x.Carrier).HasMaxLength(100);
        builder.Property(x => x.Service).HasMaxLength(100);
        builder.Property(x => x.RateId).HasMaxLength(200);
        builder.Property(x => x.Rate).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3);
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.HasOne<StockTransfer>().WithOne().HasForeignKey<StockTransferShipment>(x => x.StockTransferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Parcels).WithOne().HasForeignKey(x => x.StockTransferId).HasPrincipalKey(x => x.StockTransferId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class StockTransferParcelConfiguration : IEntityTypeConfiguration<StockTransferParcel>
{
    public void Configure(EntityTypeBuilder<StockTransferParcel> builder)
    {
        builder.ToTable("StockTransferParcels");
        builder.Property(x => x.Weight).HasPrecision(18, 2);
        builder.Property(x => x.Length).HasPrecision(18, 2);
        builder.Property(x => x.Width).HasPrecision(18, 2);
        builder.Property(x => x.Height).HasPrecision(18, 2);
        builder.Property(x => x.DeclaredValue).HasPrecision(18, 2);
        builder.Property(x => x.ExternalShipmentId).HasMaxLength(200);
        builder.Property(x => x.ExternalRateId).HasMaxLength(200);
        builder.Property(x => x.TrackingCode).HasMaxLength(100);
        builder.Property(x => x.TrackingUrl).HasMaxLength(500);
        builder.Property(x => x.LabelUrl).HasMaxLength(1000);
        // ⚙️ Webhook / đối soát tìm kiện theo mã vận đơn
        builder.HasIndex(x => x.TrackingCode);
    }
}

// ---------- DTO ----------
public class TransferParcelInputDto
{
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
}

public class TransferRatesRequestDto
{
    // Bỏ trống = ước tính từ packaging spec của hàng (một kiện chứa toàn bộ hàng nếu nhập tay)
    public List<TransferParcelInputDto>? Parcels { get; set; }
}

public class TransferBuyLabelDto
{
    public string RateId { get; set; } = "";
}

public class TransferRateDto
{
    public string RateId { get; set; } = "";
    public string? ProviderCode { get; set; }
    public string Carrier { get; set; } = "";
    public string Service { get; set; } = "";
    public decimal Rate { get; set; }
    public string Currency { get; set; } = "";
    public int? DeliveryDays { get; set; }
}

public class TransferParcelDto
{
    public int ParcelId { get; set; }
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
    public decimal DeclaredValue { get; set; }
    public TransferParcelStatus Status { get; set; }
    public string? TrackingCode { get; set; }
    public string? TrackingUrl { get; set; }
    public string? LabelUrl { get; set; }
}

public class TransferShippingDto
{
    public int TransferId { get; set; }
    public TransferShippingMode? Mode { get; set; }
    public TransferLabelStatus LabelStatus { get; set; }
    public string? ProviderCode { get; set; }
    public string? Carrier { get; set; }
    public string? Service { get; set; }
    public decimal? Rate { get; set; }
    public string? Currency { get; set; }
    public DateTime? QuotedAt { get; set; }
    public DateTime? PurchasedAt { get; set; }
    public DateTime? PickedUpAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string? LastError { get; set; }
    public List<TransferRateDto> Rates { get; set; } = [];
    public List<TransferParcelDto> Parcels { get; set; } = [];
}

// Báo giá lưu kèm phiếu (để mua đúng báo giá còn hạn, đúng provider sở hữu external shipment)
public sealed class TransferQuote
{
    public List<TransferRateDto> Rates { get; set; } = [];
    public string? ExternalProviderCode { get; set; }
    // External shipment theo thứ tự kiện (EasyPost); rỗng với provider tạo đơn lúc mua (GHN)
    public List<string> ExternalShipmentIds { get; set; } = [];
}

public sealed record TransferParcelItem(int VariantId, int Quantity);

// ---------- Luật thuần ----------
public static class TransferShippingRules
{
    // Báo giá còn dùng được để mua (cùng thời hạn cache rate của packing)
    public static readonly TimeSpan QuoteValidity = TimeSpan.FromMinutes(30);
    // Đối soát chỉ khi lần giành quyền đã cũ (không đua với request mua đang chạy)
    public static readonly TimeSpan ReconcileDelay = TimeSpan.FromMinutes(2);

    // Mã tham chiếu kiện gửi provider (GHN client_order_code): khác tiền tố OWS của đơn hàng, có attempt
    public static string ParcelReference(int transferId, int parcelId, long attempt) => $"STR{transferId}P{parcelId}A{attempt}";

    public static void EnsureCanQuote(StockTransfer transfer, StockTransferShipment? shipment)
    {
        if (transfer.Status != StockTransferStatus.Approved)
            throw new ConflictException("Chỉ lấy giá vận chuyển cho phiếu đã duyệt, chưa xuất.");
        if (shipment?.Status is TransferLabelStatus.Purchased or TransferLabelStatus.PurchaseInProgress)
            throw new ConflictException("Phiếu đã có / đang mua label: hủy label trước khi lấy giá lại.");
    }

    public static void EnsureQuoteFresh(StockTransferShipment shipment, DateTime now)
    {
        if (shipment.Status is TransferLabelStatus.Purchased or TransferLabelStatus.PurchaseInProgress)
            throw new ConflictException("Label đang được mua hoặc đã mua cho phiếu này.");
        if (shipment.Status is not (TransferLabelStatus.Quoted or TransferLabelStatus.Failed or TransferLabelStatus.Voided)
            || shipment.QuotedAt is not { } quotedAt || shipment.QuoteJson == null)
            throw new BadRequestException("Lấy giá vận chuyển trước khi mua label.");
        if (now - quotedAt > QuoteValidity)
            throw new BadRequestException("Báo giá đã hết hạn, vui lòng lấy giá lại.");
    }

    // Ship thủ công: đang mua label → chờ; đã có label → đi bằng hãng; còn lại nội bộ
    public static TransferShippingMode ModeForShip(StockTransferShipment? shipment) => shipment?.Status switch
    {
        TransferLabelStatus.PurchaseInProgress => throw new ConflictException("Đang mua label: chờ kết quả hoặc đối soát trước khi xuất."),
        TransferLabelStatus.Purchased => TransferShippingMode.Carrier,
        _ => TransferShippingMode.Internal
    };

    // Hủy phiếu khi đã có / đang mua label → phải hủy label trước (tránh mất phí vận đơn không dùng)
    public static void EnsureNoActiveLabel(StockTransferShipment? shipment)
    {
        if (shipment?.Status is TransferLabelStatus.Purchased or TransferLabelStatus.PurchaseInProgress)
            throw new ConflictException("Phiếu đã có label vận chuyển: hủy label trước.");
    }

    public static TransferParcelStatus? MapCarrierStatus(ShipmentStatus status) => status switch
    {
        ShipmentStatus.PickedUp or ShipmentStatus.InTransit or ShipmentStatus.OutForDelivery => TransferParcelStatus.InTransit,
        ShipmentStatus.Delivered => TransferParcelStatus.Delivered,
        // Exception (mất / hỏng): CarrierProblem báo Admin + kho đi như giao thất bại
        ShipmentStatus.DeliveryFailed or ShipmentStatus.Returned or ShipmentStatus.Cancelled or ShipmentStatus.Exception => TransferParcelStatus.Problem,
        _ => null
    };

    // Chỉ đi tới (sự kiện cũ / gửi lại bị bỏ qua); Problem → có thể tiếp tục giao lại
    public static bool CanMove(TransferParcelStatus from, TransferParcelStatus to) => (from, to) switch
    {
        (TransferParcelStatus.LabelPurchased, TransferParcelStatus.InTransit or TransferParcelStatus.Delivered or TransferParcelStatus.Problem) => true,
        (TransferParcelStatus.InTransit, TransferParcelStatus.Delivered or TransferParcelStatus.Problem) => true,
        (TransferParcelStatus.Problem, TransferParcelStatus.InTransit or TransferParcelStatus.Delivered) => true,
        _ => false
    };

    public static void EnsureParcels(IReadOnlyCollection<TransferParcelInputDto> parcels)
    {
        if (parcels.Count is 0 or > 50)
            throw new BadRequestException("Số kiện từ 1 tới 50.");
        if (parcels.Any(x => x.Weight <= 0 || x.Length <= 0 || x.Width <= 0 || x.Height <= 0))
            throw new BadRequestException("Kích thước / cân nặng kiện phải lớn hơn 0.");
    }
}

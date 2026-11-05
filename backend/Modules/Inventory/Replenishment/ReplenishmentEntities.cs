using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v (user 2026-10-28, design/stock-transfers.md A + C, T7–T9): cửa hàng / kho xin thêm hàng; Admin đáp ứng bằng PO tới nhà
// cung cấp và / hoặc điều chuyển; ngưỡng tồn tối thiểu theo variant / sản phẩm (riêng kho hoặc mọi kho), không cấu hình thì mặc
// định hệ thống; cảnh báo chạm ngưỡng bật / tắt riêng (hệ thống + từng người), độc lập với cấu hình ngưỡng.
public enum ReplenishmentStatus
{
    Submitted = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
    // Admin đóng (đã đủ, hoặc không đáp ứng thêm)
    Closed = 4
}

public enum ReplenishmentReason
{
    OutOfStock = 0,
    LowStock = 1,
    // T9: phiếu hẹn nhận hàng đổi đang chờ hàng về cửa hàng
    PickupWaiting = 2,
    Other = 3
}

// Không có / có một phần / đủ (tính từ hàng đã nhận qua PO + điều chuyển gắn với yêu cầu)
public enum ReplenishmentFulfillment
{
    None = 0,
    Partial = 1,
    Full = 2
}

public class ReplenishmentRequest : Entity
{
    public int WarehouseId { get; set; }
    // ⚙️ Concurrency token: duyệt / từ chối / hủy cùng lúc → bên sau 409
    public ReplenishmentStatus Status { get; set; }
    public ReplenishmentReason Reason { get; set; }
    public string? Note { get; set; }
    public int RequestedByUserId { get; set; }
    public DateTime RequestedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<ReplenishmentRequestLine> Lines { get; set; } = [];
}

public class ReplenishmentRequestLine : Entity
{
    public int ReplenishmentRequestId { get; set; }
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
}

// Ngưỡng tồn tối thiểu: đúng một trong ProductVariantId / ProductId; WarehouseId null = mọi kho
public class StockReorderPoint : Entity
{
    public int? WarehouseId { get; set; }
    public int? ProductId { get; set; }
    public int? ProductVariantId { get; set; }
    public int MinQuantity { get; set; }
    public int UpdatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// Người dùng tắt cảnh báo chạm ngưỡng cho chính mình (không có dòng = bật)
public class LowStockAlertPreference
{
    public int UserId { get; set; }
    public bool Enabled { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// ⚙️ Đã nhắc kho này hôm nay (unique kho + ngày) → worker chạy lại / nhiều instance không nhắc 2 lần
public class LowStockAlertLog : Entity
{
    public int WarehouseId { get; set; }
    public DateOnly Day { get; set; }
    public int ItemCount { get; set; }
    public DateTime SentAt { get; set; }
}

public class ReplenishmentRequestConfiguration : IEntityTypeConfiguration<ReplenishmentRequest>
{
    public void Configure(EntityTypeBuilder<ReplenishmentRequest> builder)
    {
        builder.ToTable("ReplenishmentRequests");
        builder.Property(x => x.Status).IsConcurrencyToken();
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.Property(x => x.DecisionNote).HasMaxLength(500);
        builder.HasIndex(x => new { x.Status, x.WarehouseId });
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ReplenishmentRequestId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReplenishmentRequestLineConfiguration : IEntityTypeConfiguration<ReplenishmentRequestLine>
{
    public void Configure(EntityTypeBuilder<ReplenishmentRequestLine> builder)
    {
        builder.ToTable("ReplenishmentRequestLines");
        builder.HasIndex(x => new { x.ReplenishmentRequestId, x.ProductVariantId }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockReorderPointConfiguration : IEntityTypeConfiguration<StockReorderPoint>
{
    public void Configure(EntityTypeBuilder<StockReorderPoint> builder)
    {
        builder.ToTable("StockReorderPoints", t => t.HasCheckConstraint("CK_StockReorderPoints_Target",
            "([ProductId] IS NULL AND [ProductVariantId] IS NOT NULL) OR ([ProductId] IS NOT NULL AND [ProductVariantId] IS NULL)"));
        // ⚙️ Một ngưỡng cho mỗi (kho | mọi kho) × (variant | sản phẩm)
        builder.HasIndex(x => new { x.WarehouseId, x.ProductVariantId }).IsUnique().HasFilter("[ProductVariantId] IS NOT NULL AND [WarehouseId] IS NOT NULL");
        builder.HasIndex(x => x.ProductVariantId).IsUnique().HasFilter("[ProductVariantId] IS NOT NULL AND [WarehouseId] IS NULL").HasDatabaseName("IX_StockReorderPoints_Variant_AllWarehouses");
        builder.HasIndex(x => new { x.WarehouseId, x.ProductId }).IsUnique().HasFilter("[ProductId] IS NOT NULL AND [WarehouseId] IS NOT NULL");
        builder.HasIndex(x => x.ProductId).IsUnique().HasFilter("[ProductId] IS NOT NULL AND [WarehouseId] IS NULL").HasDatabaseName("IX_StockReorderPoints_Product_AllWarehouses");
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ef.Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class LowStockAlertPreferenceConfiguration : IEntityTypeConfiguration<LowStockAlertPreference>
{
    public void Configure(EntityTypeBuilder<LowStockAlertPreference> builder)
    {
        builder.ToTable("LowStockAlertPreferences");
        builder.HasKey(x => x.UserId);
        // Khóa = id người dùng (không tự sinh): live check s15v — mặc định int PK thành IDENTITY → chèn UserId lỗi 500
        builder.Property(x => x.UserId).ValueGeneratedNever();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class LowStockAlertLogConfiguration : IEntityTypeConfiguration<LowStockAlertLog>
{
    public void Configure(EntityTypeBuilder<LowStockAlertLog> builder)
    {
        builder.ToTable("LowStockAlertLogs");
        builder.HasIndex(x => new { x.WarehouseId, x.Day }).IsUnique();
    }
}

// ---------- DTO ----------
public class ReplenishmentLineInputDto
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
}

public class ReplenishmentCreateDto
{
    public int WarehouseId { get; set; }
    public ReplenishmentReason Reason { get; set; }
    public string? Note { get; set; }
    public List<ReplenishmentLineInputDto> Lines { get; set; } = [];
}

public class ReplenishmentDecisionDto
{
    public string? Note { get; set; }
}

public class ReplenishmentQueryDto
{
    public ReplenishmentStatus? Status { get; set; }
    public int? WarehouseId { get; set; }
    public int Take { get; set; } = 50;
}

public class ReplenishmentLineDto
{
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    // Đã nhận vào kho xin qua PO (phiếu nhận, số chấp nhận) + điều chuyển (số nhận) gắn với yêu cầu
    public int ReceivedQuantity { get; set; }
    // Đang về: PO mở chưa nhận + điều chuyển đang chuyển / đã duyệt chưa xuất
    public int IncomingQuantity { get; set; }
    public int CurrentAvailable { get; set; }
}

public class ReplenishmentDto
{
    public int RequestId { get; set; }
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = "";
    public ReplenishmentStatus Status { get; set; }
    public ReplenishmentReason Reason { get; set; }
    public ReplenishmentFulfillment Fulfillment { get; set; }
    public string? Note { get; set; }
    public int RequestedByUserId { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public List<ReplenishmentLineDto> Lines { get; set; } = [];
    public List<int> PurchaseOrderIds { get; set; } = [];
    public List<int> TransferIds { get; set; } = [];
}

public class ReorderPointUpsertDto
{
    // null = mọi kho (chỉ Admin)
    public int? WarehouseId { get; set; }
    // Đúng một trong hai
    public int? ProductVariantId { get; set; }
    public int? ProductId { get; set; }
    // 0 = không cảnh báo cho mục này (ghi đè ngưỡng mặc định)
    public int MinQuantity { get; set; }
}

public class ReorderPointDto
{
    public int ReorderPointId { get; set; }
    public int? WarehouseId { get; set; }
    public int? ProductVariantId { get; set; }
    public int? ProductId { get; set; }
    public int MinQuantity { get; set; }
    public DateTime UpdatedAt { get; set; }
    // Tên để màn ngưỡng tồn hiện (null = không tìm thấy / mọi kho)
    public string? WarehouseName { get; set; }
    public string? ProductName { get; set; }
    // SKU khi ngưỡng đặt cho một variant (ngưỡng cấp sản phẩm: null)
    public string? Sku { get; set; }
}

public class LowStockItemDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = "";
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int OnHand { get; set; }
    public int Reserved { get; set; }
    public int Available { get; set; }
    public int MinQuantity { get; set; }
    // Ngưỡng lấy từ đâu: WarehouseVariant | Variant | WarehouseProduct | Product | Default
    public string MinSource { get; set; } = "";
    public int IncomingQuantity { get; set; }
}

public class LowStockAlertSettingDto
{
    // Công tắc của chính người dùng
    public bool Enabled { get; set; }
    // Công tắc chung của hệ thống (Admin, BusinessSetting Inventory.LowStockAlertsEnabled)
    public bool SystemEnabled { get; set; }
}

public class ReplenishmentSuggestionDto
{
    public int WarehouseId { get; set; }
    public int ProductVariantId { get; set; }
    public int SuggestedQuantity { get; set; }
    public ReplenishmentReason Reason { get; set; }
    public string Detail { get; set; } = "";
    // Tên + SKU cho màn tạo yêu cầu (điền ở ReplenishmentService.SuggestAsync)
    public string Sku { get; set; } = "";
    public string ProductName { get; set; } = "";
}

// ---------- Luật thuần ----------
public static class ReplenishmentRules
{
    public static List<ReplenishmentLineInputDto> Lines(IEnumerable<ReplenishmentLineInputDto>? lines)
    {
        var list = (lines ?? []).ToList();
        if (list.Count == 0)
            throw new BadRequestException("Chọn ít nhất một sản phẩm cần bổ sung.");
        if (list.Any(x => x.Quantity <= 0))
            throw new BadRequestException("Số lượng cần bổ sung phải lớn hơn 0.");
        if (list.Select(x => x.ProductVariantId).Distinct().Count() != list.Count)
            throw new BadRequestException("Mỗi sản phẩm chỉ một dòng trong yêu cầu.");
        return list;
    }

    // PO / điều chuyển chỉ gắn được với yêu cầu đã duyệt, đúng kho xin
    public static void EnsureFulfillable(ReplenishmentRequest request, int warehouseId)
    {
        if (request.Status != ReplenishmentStatus.Approved)
            throw new BadRequestException("Yêu cầu bổ sung hàng chưa được duyệt (hoặc đã đóng).");
        if (request.WarehouseId != warehouseId)
            throw new BadRequestException("Kho nhận phải là kho đã xin bổ sung hàng.");
    }

    public static ReplenishmentFulfillment Fulfillment(IEnumerable<(int Wanted, int Received)> lines)
    {
        var list = lines.ToList();
        if (list.All(x => x.Received >= x.Wanted))
            return ReplenishmentFulfillment.Full;
        return list.Any(x => x.Received > 0) ? ReplenishmentFulfillment.Partial : ReplenishmentFulfillment.None;
    }
}

public static class ReorderPointRules
{
    // Ngưỡng của một (kho, variant): kho+variant → variant (mọi kho) → kho+sản phẩm → sản phẩm (mọi kho) → mặc định hệ thống.
    // Ngưỡng 0 = không cảnh báo.
    public static (int Min, string Source) Resolve(int warehouseId, int variantId, int productId, IReadOnlyCollection<StockReorderPoint> points, int systemDefault)
    {
        StockReorderPoint? Find(int? warehouse, int? variant, int? product) =>
            points.FirstOrDefault(x => x.WarehouseId == warehouse && x.ProductVariantId == variant && x.ProductId == product);
        if (Find(warehouseId, variantId, null) is { } a) return (a.MinQuantity, "WarehouseVariant");
        if (Find(null, variantId, null) is { } b) return (b.MinQuantity, "Variant");
        if (Find(warehouseId, null, productId) is { } c) return (c.MinQuantity, "WarehouseProduct");
        if (Find(null, null, productId) is { } d) return (d.MinQuantity, "Product");
        return (Math.Max(0, systemDefault), "Default");
    }

    public static bool IsLow(int available, int min) => min > 0 && available <= min;

    public static void EnsureTarget(ReorderPointUpsertDto dto)
    {
        if ((dto.ProductVariantId == null) == (dto.ProductId == null))
            throw new BadRequestException("Chọn đúng một: variant hoặc sản phẩm.");
        if (dto.MinQuantity is < 0 or > 1_000_000)
            throw new BadRequestException("Ngưỡng tồn tối thiểu từ 0 tới 1 000 000.");
    }
}

public sealed record LowStockDetected(int WarehouseId, int ItemCount, DateOnly Day) : DomainEvent;

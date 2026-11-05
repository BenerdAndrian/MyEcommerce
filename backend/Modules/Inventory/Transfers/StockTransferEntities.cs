using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v (user 2026-10-28, design/stock-transfers.md T1–T9 duyệt): điều chuyển hàng giữa các kho. Mọi bước ghi lại (người, lúc,
// ghi chú) trong StockTransferEvents + sổ kho (TransferOut / TransferIn). Chỉ Admin duyệt (T2); duyệt = giữ hàng ở kho đi (T3);
// xuất = trừ tồn kho đi, hàng "đang chuyển" (không bán được, T6); nhận theo số thực tế; thiếu → Discrepancy, Admin xử lý (T5).
public enum StockTransferStatus
{
    Requested = 0,
    Approved = 1,
    // Kho đi đã xuất, đang chuyển (có thể đã nhận một phần)
    Shipped = 2,
    Completed = 3,
    // Kho đến chốt đã nhận đủ những gì tới mà còn thiếu so với số xuất → Admin xử lý
    Discrepancy = 4,
    Rejected = 5,
    Cancelled = 6
}

public enum StockTransferAction
{
    Requested = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
    Shipped = 4,
    Received = 5,
    DiscrepancyResolved = 6,
    Completed = 7,
    // s15v vận chuyển qua hãng (thêm cuối)
    LabelPurchased = 8,
    LabelVoided = 9,
    CarrierPickedUp = 10,
    CarrierDelivered = 11,
    CarrierProblem = 12
}

public class StockTransfer : Entity
{
    public int FromWarehouseId { get; set; }
    public int ToWarehouseId { get; set; }
    // ⚙️ Concurrency token: hai người duyệt / xuất / hủy cùng lúc → bên sau 409, không giữ / xuất hàng 2 lần
    public StockTransferStatus Status { get; set; }
    public string? Reason { get; set; }
    // Yêu cầu bổ sung hàng mà phiếu này đáp ứng (T7)
    public int? ReplenishmentRequestId { get; set; }
    public int RequestedByUserId { get; set; }
    public DateTime RequestedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    // T4 v1: vận chuyển nội bộ — người giao / biển số / mã tham chiếu (tùy chọn)
    public string? ShippingNote { get; set; }
    // Ghi lúc xuất: nội bộ / qua hãng (có label đã mua)
    public TransferShippingMode? ShippingMode { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? CloseReason { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<StockTransferLine> Lines { get; set; } = [];
    public List<StockTransferEvent> Events { get; set; } = [];
}

public class StockTransferLine : Entity
{
    public int StockTransferId { get; set; }
    public int ProductVariantId { get; set; }
    // Số đề xuất (= số được duyệt và giữ ở kho đi)
    public int Quantity { get; set; }
    public int ShippedQuantity { get; set; }
    public int ReceivedQuantity { get; set; }
    // Admin chốt mất / hỏng khi chuyển (T5): đã rời kho đi, không vào kho đến
    public int LostQuantity { get; set; }
    public string? Note { get; set; }
}

// Lịch sử phiếu: ai làm gì, lúc nào, ghi chú (không sửa / xóa)
public class StockTransferEvent : Entity
{
    public int StockTransferId { get; set; }
    public StockTransferAction Action { get; set; }
    public int UserId { get; set; }
    public DateTime At { get; set; }
    public string? Note { get; set; }
}

public class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("StockTransfers");
        builder.Property(x => x.Status).IsConcurrencyToken();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.ShippingNote).HasMaxLength(300);
        builder.Property(x => x.CloseReason).HasMaxLength(500);
        builder.HasIndex(x => new { x.Status, x.FromWarehouseId });
        builder.HasIndex(x => new { x.Status, x.ToWarehouseId });
        builder.HasIndex(x => x.ReplenishmentRequestId);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.FromWarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.ToWarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.StockTransferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.StockTransferId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class StockTransferLineConfiguration : IEntityTypeConfiguration<StockTransferLine>
{
    public void Configure(EntityTypeBuilder<StockTransferLine> builder)
    {
        builder.ToTable("StockTransferLines");
        builder.HasIndex(x => new { x.StockTransferId, x.ProductVariantId }).IsUnique();
        builder.Property(x => x.Note).HasMaxLength(300);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockTransferEventConfiguration : IEntityTypeConfiguration<StockTransferEvent>
{
    public void Configure(EntityTypeBuilder<StockTransferEvent> builder)
    {
        builder.ToTable("StockTransferEvents");
        builder.Property(x => x.Note).HasMaxLength(500);
    }
}

// ---------- DTO ----------
public class StockTransferLineInputDto
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
    public string? Note { get; set; }
}

public class StockTransferCreateDto
{
    public int FromWarehouseId { get; set; }
    public int ToWarehouseId { get; set; }
    public string? Reason { get; set; }
    public int? ReplenishmentRequestId { get; set; }
    public List<StockTransferLineInputDto> Lines { get; set; } = [];
}

public class StockTransferNoteDto
{
    public string? Note { get; set; }
}

public class StockTransferShipLineDto
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
}

public class StockTransferShipDto
{
    // Bỏ trống = xuất đủ số đã duyệt; xuất ít hơn → phần còn lại nhả giữ hàng
    public List<StockTransferShipLineDto>? Lines { get; set; }
    public string? ShippingNote { get; set; }
}

public class StockTransferReceiveDto
{
    public List<StockTransferShipLineDto> Lines { get; set; } = [];
    // true = hàng tới chỉ có vậy (phần còn thiếu → Discrepancy); false = còn hàng về sau
    public bool Final { get; set; } = true;
    public string? Note { get; set; }
}

public class StockTransferResolveLineDto
{
    public int ProductVariantId { get; set; }
    // Mất / hỏng khi chuyển (ghi nhận, không cộng vào kho nào)
    public int LostQuantity { get; set; }
}

public class StockTransferResolveDto
{
    public List<StockTransferResolveLineDto> Lines { get; set; } = [];
    public string? Reason { get; set; }
}

public class StockTransferQueryDto
{
    public StockTransferStatus? Status { get; set; }
    public int? WarehouseId { get; set; }
    public int? ReplenishmentRequestId { get; set; }
    public int Take { get; set; } = 50;
}

public class StockTransferLineDto
{
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public int ShippedQuantity { get; set; }
    public int ReceivedQuantity { get; set; }
    public int LostQuantity { get; set; }
    public int InTransitQuantity { get; set; }
    public string? Note { get; set; }
}

public class StockTransferEventDto
{
    public StockTransferAction Action { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime At { get; set; }
    public string? Note { get; set; }
}

public class StockTransferDto
{
    public int TransferId { get; set; }
    public string Code { get; set; } = "";
    public int FromWarehouseId { get; set; }
    public string FromWarehouseName { get; set; } = "";
    public int ToWarehouseId { get; set; }
    public string ToWarehouseName { get; set; } = "";
    public StockTransferStatus Status { get; set; }
    public string? Reason { get; set; }
    public int? ReplenishmentRequestId { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public string? ShippingNote { get; set; }
    public TransferShippingMode? ShippingMode { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? CloseReason { get; set; }
    // Người đang xem vận hành được kho đi / kho đến (IStockOperators). Chỉ có ở GET chi tiết; phản hồi của thao tác ghi để false.
    public bool CanOperateFrom { get; set; }
    public bool CanOperateTo { get; set; }
    public List<StockTransferLineDto> Lines { get; set; } = [];
    public List<StockTransferEventDto> Events { get; set; } = [];
}

// ---------- Luật thuần ----------
public static class StockTransferRules
{
    public const int MaxNoteLength = 500;

    public static string Code(int id) => $"DC{id:D6}";

    public static int InTransit(StockTransferLine line) => Math.Max(0, line.ShippedQuantity - line.ReceivedQuantity - line.LostQuantity);

    public static List<StockTransferLineInputDto> Lines(IEnumerable<StockTransferLineInputDto>? lines)
    {
        var list = (lines ?? []).ToList();
        if (list.Count == 0)
            throw new BadRequestException("Chọn ít nhất một sản phẩm để điều chuyển.");
        if (list.Any(x => x.Quantity <= 0))
            throw new BadRequestException("Số lượng điều chuyển phải lớn hơn 0.");
        if (list.Select(x => x.ProductVariantId).Distinct().Count() != list.Count)
            throw new BadRequestException("Mỗi sản phẩm chỉ một dòng trong phiếu điều chuyển.");
        if (list.Any(x => x.Note?.Trim().Length > 300))
            throw new BadRequestException("Ghi chú dòng tối đa 300 ký tự.");
        return list;
    }

    public static void EnsureWarehouses(int from, int to)
    {
        if (from <= 0 || to <= 0)
            throw new BadRequestException("Chọn kho đi và kho đến.");
        if (from == to)
            throw new BadRequestException("Kho đi và kho đến phải khác nhau.");
    }

    public static void EnsureStatus(StockTransfer transfer, params StockTransferStatus[] allowed)
    {
        if (!allowed.Contains(transfer.Status))
            throw new ConflictException($"Phiếu điều chuyển đang ở trạng thái {transfer.Status}: không thực hiện được thao tác này.");
    }

    // Mọi dòng đã xuất đều đã nhận hoặc chốt mất → hoàn tất
    public static bool AllAccounted(IEnumerable<StockTransferLine> lines) => lines.All(x => InTransit(x) == 0);

    public static string? Note(string? note, bool required, string label)
    {
        var text = note?.Trim();
        if (string.IsNullOrEmpty(text))
            return required ? throw new BadRequestException($"{label} bắt buộc.") : null;
        if (text.Length > MaxNoteLength)
            throw new BadRequestException($"{label} tối đa {MaxNoteLength} ký tự.");
        return text;
    }
}

// ---------- Sự kiện (thông báo) ----------
public sealed record StockTransferChanged(int TransferId, StockTransferAction Action) : DomainEvent;

using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Module tùy chọn "StockLots" — F&B bước 3a (design/food-step3.md LT0–LT9, user duyệt 2026-10-31). Lõi kho gọi qua IStockLotLedger.
// Shop nhỏ không bật (Inventory.LotTrackingEnabled = 0) → không bảng nào được đọc / ghi. Bật → chỉ sản phẩm có StockLotProduct.TracksExpiry.
// Bất biến: với sản phẩm theo hạn, Stock.OnHand = Σ StockLot.Remaining của (kho, variant); lệch (vd bật giữa chừng) → tự bù bằng lô "chưa rõ hạn".

// Cấu hình lô theo sản phẩm (bảng riêng của module — danh mục lõi không đổi)
public class StockLotProduct : Entity
{
    public int ProductId { get; set; }
    public bool TracksExpiry { get; set; }
    // Thời gian dùng sau khi nấu / pha (bán thành phẩm, LT2): hạn lô nấu mẻ = giờ nấu + số phút này. null = nhập tay / chưa rõ hạn
    public int? ShelfLifeMinutes { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class StockLot : Entity
{
    public int WarehouseId { get; set; }
    public int ProductVariantId { get; set; }
    // null = chưa rõ hạn (hàng có trước khi bật / điều chỉnh tăng / trả về không rõ lô) — dùng sau các lô có hạn
    public DateTime? ExpiresAt { get; set; }
    public DateTime ReceivedAt { get; set; }
    public int Quantity { get; set; }
    public int Remaining { get; set; }
    // Loại bút toán tạo lô (nhập, nấu mẻ, nhận điều chuyển, chuyển đổi, trả về, điều chỉnh, tự bù)
    public InventoryTransactionType? SourceType { get; set; }
    // Lô ở kho đi khi nhận điều chuyển (mang hạn theo)
    public int? SourceLotId { get; set; }
    // 3a-2 LT9: đã báo sắp hết hạn / đã hết hạn (mỗi loại một lần; đổi hạn → xóa)
    public DateTime? ExpiryAlertedAt { get; set; }
    public DateTime? ExpiredAlertedAt { get; set; }
    // 3a-2 LT5: quản lý đổi hạn (ngoại lệ / sửa nhập sai) — hạn gốc + người, lúc, lý do
    public DateTime? OriginalExpiresAt { get; set; }
    public DateTime? ExpiryChangedAt { get; set; }
    public int? ExpiryChangedByUserId { get; set; }
    public string? ExpiryChangeReason { get; set; }
}

// Lần nhập / xuất nào chạm lô nào bao nhiêu (+ nhập, − xuất) — trả hàng về đúng lô (LT8), truy vết
public class StockLotMovement : Entity
{
    public int StockLotId { get; set; }
    public StockLot StockLot { get; set; } = null!;
    public int? InventoryTransactionId { get; set; }
    public InventoryTransaction? InventoryTransaction { get; set; }
    public int Quantity { get; set; }
    public DateTime CreatedAt { get; set; }
}

// Nhật ký bất biến: mỗi lần đổi hạn giữ cả trước / sau, kể cả hạn gốc chưa rõ (null).
public class StockLotExpiryChange : Entity
{
    public int StockLotId { get; set; }
    public DateTime? PreviousExpiresAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime ChangedAt { get; set; }
    public int ChangedByUserId { get; set; }
    public string Reason { get; set; } = "";
}

public class StockLotConfiguration : IEntityTypeConfiguration<StockLot>, IEntityTypeConfiguration<StockLotMovement>, IEntityTypeConfiguration<StockLotProduct>, IEntityTypeConfiguration<StockLotExpiryChange>
{
    public void Configure(EntityTypeBuilder<StockLot> b)
    {
        b.ToTable("StockLots");
        b.HasIndex(x => new { x.WarehouseId, x.ProductVariantId, x.Remaining, x.ExpiresAt });
        b.HasIndex(x => new { x.Remaining, x.ExpiresAt });
        b.HasIndex(x => x.SourceLotId);
        b.Property(x => x.ExpiryChangeReason).HasMaxLength(500);
        // Xuất kho đọc hạn cũ rồi quản lý đổi hạn → không cho xuất dựa trên hạn đã lỗi thời.
        b.Property(x => x.ExpiresAt).IsConcurrencyToken();
        b.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StockLotMovement> b)
    {
        b.ToTable("StockLotMovements");
        b.HasOne(x => x.StockLot).WithMany().HasForeignKey(x => x.StockLotId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.InventoryTransaction).WithMany().HasForeignKey(x => x.InventoryTransactionId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.InventoryTransactionId);
    }

    public void Configure(EntityTypeBuilder<StockLotProduct> b)
    {
        b.ToTable("StockLotProducts");
        b.HasIndex(x => x.ProductId).IsUnique();
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<StockLotExpiryChange> b)
    {
        b.ToTable("StockLotExpiryChanges");
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasIndex(x => new { x.StockLotId, x.Id });
        b.HasOne<StockLot>().WithMany().HasForeignKey(x => x.StockLotId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockLotProductDto
{
    public bool TracksExpiry { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 60 * 24 * 365)] public int? ShelfLifeMinutes { get; set; }
}

public class StockLotDto
{
    public int LotId { get; set; }
    public int WarehouseId { get; set; }
    public int ProductVariantId { get; set; }
    public string? Sku { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public bool Expired { get; set; }
    public DateTime ReceivedAt { get; set; }
    public int Quantity { get; set; }
    public int Remaining { get; set; }
    public DateTime? OriginalExpiresAt { get; set; }
    public DateTime? ExpiryChangedAt { get; set; }
    public int? ExpiryChangedByUserId { get; set; }
    public string? ExpiryChangeReason { get; set; }
}

// Luật thuần (unit test được)
public static class StockLotRules
{
    public static StockLotDto ToDto(StockLot lot, string? sku, DateTime now) => new()
    {
        LotId = lot.Id, WarehouseId = lot.WarehouseId, ProductVariantId = lot.ProductVariantId, Sku = sku,
        ExpiresAt = lot.ExpiresAt, Expired = Expired(lot.ExpiresAt, now), ReceivedAt = lot.ReceivedAt,
        Quantity = lot.Quantity, Remaining = lot.Remaining, OriginalExpiresAt = lot.OriginalExpiresAt,
        ExpiryChangedAt = lot.ExpiryChangedAt, ExpiryChangedByUserId = lot.ExpiryChangedByUserId, ExpiryChangeReason = lot.ExpiryChangeReason
    };
    public const string ExpiredOnlyMessage = "phần còn hạn không đủ — hàng hết hạn chỉ hủy được (LT5).";

    public static bool Expired(DateTime? expiresAt, DateTime now) => expiresAt is { } e && e <= now;

    // LT4: FEFO. Xuất thường: chỉ lô còn hạn (hạn tăng dần), lô chưa rõ hạn sau cùng. expiredFirst (hủy / kiểm kê thiếu): lô hết hạn trước rồi FEFO.
    public static IEnumerable<StockLot> PickOrder(IEnumerable<StockLot> lots, DateTime now, bool expiredFirst)
    {
        var open = lots.Where(x => x.Remaining > 0).ToList();
        var fresh = open.Where(x => !Expired(x.ExpiresAt, now)).OrderBy(x => x.ExpiresAt == null).ThenBy(x => x.ExpiresAt).ThenBy(x => x.Id);
        return expiredFirst ? open.Where(x => Expired(x.ExpiresAt, now)).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id).Concat(fresh) : fresh;
    }

    // Lấy quantity theo thứ tự → (lô, số lấy); thiếu → null
    public static List<(StockLot Lot, int Take)>? Allocate(IEnumerable<StockLot> ordered, int quantity)
    {
        var picks = new List<(StockLot, int)>();
        foreach (var lot in ordered)
        {
            if (quantity == 0) break;
            var take = Math.Min(lot.Remaining, quantity);
            picks.Add((lot, take));
            quantity -= take;
        }
        return quantity == 0 ? picks : null;
    }

    // Phần dùng được (chưa hết hạn, gồm lô chưa rõ hạn)
    public static int Usable(IEnumerable<StockLot> lots, DateTime now) => lots.Where(x => !Expired(x.ExpiresAt, now)).Sum(x => x.Remaining);
}

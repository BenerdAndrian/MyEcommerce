using System.ComponentModel.DataAnnotations;
using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Giá vốn bình quân gia quyền liên hoàn (P2, user duyệt 2026-10-21): một giá vốn / variant cho cả shop, tính lại tại mỗi lần
// nhập có giá. Không lộ ra API công khai (chỉ báo cáo Admin).
public class VariantCost : Entity
{
    public int ProductVariantId { get; set; }

    // 4 chữ số lẻ để chia bình quân nhiều lần không trôi số
    public decimal AverageCost { get; set; }

    public DateTime UpdatedAt { get; set; }

    // 2 lần nhập cùng variant đồng thời: một bên 409 thay vì cả hai tính trên giá cũ
    [ConcurrencyCheck]
    public int Version { get; set; }
}

public class VariantCostConfiguration : IEntityTypeConfiguration<VariantCost>
{
    public void Configure(EntityTypeBuilder<VariantCost> builder)
    {
        builder.ToTable("VariantCosts");
        builder.HasIndex(x => x.ProductVariantId).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(x => x.AverageCost).HasPrecision(18, 4);
    }
}

public class InventoryTransactionCostConfiguration : IEntityTypeConfiguration<InventoryTransaction>
{
    public void Configure(EntityTypeBuilder<InventoryTransaction> builder)
    {
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        // Báo cáo giá vốn hàng bán theo kỳ / theo đơn
        builder.HasIndex(x => new { x.Type, x.CreatedAt });
        builder.HasIndex(x => x.OrderID);
    }
}

// Luật thuần
public static class InventoryCostRules
{
    public const int CostDecimals = 4;

    // Bình quân liên hoàn: (tồn × giá cũ + nhập × giá nhập) / (tồn + nhập). Chưa có giá cũ hoặc tồn ≤ 0 → giá nhập.
    public static decimal NewAverage(int existingQty, decimal? currentAverage, int receivedQty, decimal unitCost)
    {
        if (receivedQty <= 0)
            throw new ArgumentOutOfRangeException(nameof(receivedQty));

        if (currentAverage is not { } average || existingQty <= 0)
            return Math.Round(unitCost, CostDecimals, MidpointRounding.AwayFromZero);

        return Math.Round((existingQty * average + receivedQty * unitCost) / (existingQty + receivedQty),
            CostDecimals, MidpointRounding.AwayFromZero);
    }

    // Giá vốn trung bình của các lần xuất bán (để hàng trả nhập lại đúng giá đã xuất); không có → null
    public static decimal? AverageOf(IEnumerable<(int Quantity, decimal? UnitCost)> movements)
    {
        var priced = movements.Where(x => x.UnitCost.HasValue && x.Quantity > 0).ToList();
        var quantity = priced.Sum(x => x.Quantity);
        return quantity == 0
            ? null
            : Math.Round(priced.Sum(x => x.Quantity * x.UnitCost!.Value) / quantity, CostDecimals, MidpointRounding.AwayFromZero);
    }
}

public interface IVariantCostRepository
{
    Task<VariantCost?> GetTrackedAsync(int productVariantId);
    void Add(VariantCost cost);
}

public class VariantCostRepository(StoreDbContext db) : IVariantCostRepository
{
    public Task<VariantCost?> GetTrackedAsync(int productVariantId) =>
        db.Set<VariantCost>().FirstOrDefaultAsync(x => x.ProductVariantId == productVariantId);

    public void Add(VariantCost cost) => db.Set<VariantCost>().Add(cost);
}

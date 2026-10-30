using ef;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 2a (design/food-step2.md SX1–SX10, user duyệt 2026-10-30): bán thành phẩm / thành phẩm nấu theo mẻ. Thành phẩm vẫn là hàng có
// tồn (thường là nguyên liệu, vd. trà pha sẵn) + một CÔNG THỨC MẺ (sản lượng 1 mẻ + nguyên liệu / mẻ). Phiếu nấu mẻ trừ nguyên liệu thô và
// cộng thành phẩm trong một transaction; giá vốn thành phẩm = Σ giá vốn nguyên liệu đã dùng / sản lượng thực tế. Dùng chung mọi shop.

// Công thức mẻ của một biến thể thành phẩm (khóa = biến thể); sửa có version (409)
public class ProductionRecipe
{
    public int OutputVariantId { get; set; }
    // Sản lượng 1 mẻ theo đơn vị gốc của thành phẩm (vd. 2 000 ml)
    public int BatchYield { get; set; }
    public int Version { get; set; }
    public int UpdatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<ProductionRecipeLine> Lines { get; set; } = [];
}

public class ProductionRecipeLine : Entity
{
    public int OutputVariantId { get; set; }
    public int InputVariantId { get; set; }
    // Lượng / mẻ theo đơn vị gốc của nguyên liệu
    public int Quantity { get; set; }
}

// Phiếu nấu mẻ — bất biến, chỉ đảo một lần (SX7)
public class StockProduction : Entity
{
    public int WarehouseId { get; set; }
    public int OutputVariantId { get; set; }
    public int Batches { get; set; }
    // Bản chụp công thức lúc nấu: sản lượng dự kiến (= mẻ × sản lượng mẻ) và version
    public int PlannedYield { get; set; }
    public int RecipeVersion { get; set; }
    public int ActualYield { get; set; }
    // Σ lượng thực tế × giá vốn lúc xuất; giá vốn 1 đơn vị thành phẩm (null = nguyên liệu chưa có giá vốn)
    public decimal InputCost { get; set; }
    public decimal? UnitCost { get; set; }
    public string? Note { get; set; }
    // ⚙️ Bắt buộc, unique theo kho: gửi lại → trả phiếu đã ghi
    public string IdempotencyKey { get; set; } = null!;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? ReversedByUserId { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReverseReason { get; set; }
    public List<StockProductionLine> Lines { get; set; } = [];
}

public class StockProductionLine : Entity
{
    public int StockProductionId { get; set; }
    public int InputVariantId { get; set; }
    public int PlannedQuantity { get; set; }
    public int ActualQuantity { get; set; }
    public decimal? UnitCost { get; set; }
}

public class StockProductionConfiguration : IEntityTypeConfiguration<ProductionRecipe>, IEntityTypeConfiguration<ProductionRecipeLine>,
    IEntityTypeConfiguration<StockProduction>, IEntityTypeConfiguration<StockProductionLine>
{
    public void Configure(EntityTypeBuilder<ProductionRecipe> builder)
    {
        builder.ToTable("ProductionRecipes");
        builder.HasKey(x => x.OutputVariantId);
        builder.Property(x => x.OutputVariantId).ValueGeneratedNever();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.OutputVariantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OutputVariantId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ProductionRecipeLine> builder)
    {
        builder.ToTable("ProductionRecipeLines");
        builder.HasIndex(x => new { x.OutputVariantId, x.InputVariantId }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.InputVariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StockProduction> builder)
    {
        builder.ToTable("StockProductions");
        builder.Property(x => x.InputCost).HasPrecision(18, 4);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.Note).HasMaxLength(ProductionRules.MaxNoteLength);
        builder.Property(x => x.ReverseReason).HasMaxLength(ProductionRules.MaxNoteLength);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(ProductionRules.MaxKeyLength).IsRequired();
        builder.HasIndex(x => new { x.WarehouseId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => new { x.WarehouseId, x.CreatedAt });
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.OutputVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.StockProductionId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<StockProductionLine> builder)
    {
        builder.ToTable("StockProductionLines");
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.StockProductionId, x.InputVariantId }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.InputVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public static class ProductionRules
{
    public const int MaxLines = 30;
    public const int MaxBatchYield = 1_000_000;
    public const int MaxQuantity = 1_000_000;
    public const int MaxBatches = 1_000;
    public const int MaxNoteLength = 500;
    public const int MaxKeyLength = 100;

    // null = hợp lệ: sản lượng mẻ 1–1 000 000, 1–30 nguyên liệu khác thành phẩm, mỗi nguyên liệu một dòng, lượng dương
    public static string? ValidateRecipe(int outputVariantId, int batchYield, IReadOnlyList<(int InputVariantId, int Quantity)> lines)
    {
        if (batchYield is <= 0 or > MaxBatchYield)
            return $"Sản lượng một mẻ từ 1 đến {MaxBatchYield:N0} (đơn vị gốc).";
        if (lines.Count is 0 or > MaxLines)
            return $"Công thức mẻ cần 1–{MaxLines} nguyên liệu.";
        if (lines.Any(x => x.InputVariantId == outputVariantId))
            return "Thành phẩm không làm nguyên liệu của chính nó.";
        if (lines.Select(x => x.InputVariantId).Distinct().Count() != lines.Count)
            return "Mỗi nguyên liệu chỉ một dòng.";
        return lines.Any(x => x.Quantity is <= 0 or > MaxQuantity) ? $"Lượng nguyên liệu từ 1 đến {MaxQuantity:N0} mỗi mẻ." : null;
    }

    // SX8: thành phẩm nhiều cấp nhưng không vòng lặp — đi theo công thức của các nguyên liệu, gặp lại thành phẩm = vòng
    public static bool CreatesCycle(int outputVariantId, IEnumerable<int> inputs, IReadOnlyDictionary<int, IReadOnlyCollection<int>> recipes)
    {
        var stack = new Stack<int>(inputs);
        var seen = new HashSet<int>();
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == outputVariantId)
                return true;
            if (seen.Add(current) && recipes.TryGetValue(current, out var next))
                foreach (var input in next)
                    stack.Push(input);
        }
        return false;
    }

    // Kế hoạch theo công thức × số mẻ; lượng thực tế (nếu gửi) thay từng dòng — chỉ nguyên liệu trong công thức, ≥ 0, ít nhất một > 0
    public static (int PlannedYield, int ActualYield, IReadOnlyList<(int InputVariantId, int Planned, int Actual)> Lines) Plan(
        int batchYield, IReadOnlyCollection<(int InputVariantId, int Quantity)> recipe, int batches,
        int? actualYield, IReadOnlyCollection<(int InputVariantId, int Quantity)>? actualInputs)
    {
        if (batches is <= 0 or > MaxBatches)
            throw new BadRequestException($"Số mẻ từ 1 đến {MaxBatches:N0}.");
        var plannedYield = Multiply(batchYield, batches);
        if (actualYield is <= 0 or > MaxBatchYield * 10)
            throw new BadRequestException("Sản lượng thực tế phải lớn hơn 0.");
        var actual = (actualInputs ?? []).ToList();
        if (actual.Select(x => x.InputVariantId).Distinct().Count() != actual.Count)
            throw new BadRequestException("Mỗi nguyên liệu chỉ một dòng lượng thực tế.");
        if (actual.Any(x => recipe.All(r => r.InputVariantId != x.InputVariantId)))
            throw new BadRequestException("Lượng thực tế chỉ cho nguyên liệu có trong công thức mẻ.");
        if (actual.Any(x => x.Quantity < 0 || x.Quantity > MaxQuantity * 10))
            throw new BadRequestException("Lượng nguyên liệu thực tế không hợp lệ.");
        var lines = recipe.OrderBy(x => x.InputVariantId).Select(x =>
        {
            var planned = Multiply(x.Quantity, batches);
            var used = actual.Where(a => a.InputVariantId == x.InputVariantId).Select(a => (int?)a.Quantity).SingleOrDefault() ?? planned;
            return (x.InputVariantId, planned, used);
        }).ToList();
        if (lines.All(x => x.used == 0))
            throw new BadRequestException("Mẻ nấu cần dùng ít nhất một nguyên liệu.");
        return (plannedYield, actualYield ?? plannedYield, lines);
    }

    // SX4: giá vốn thành phẩm = Σ (lượng × giá vốn lúc xuất) / sản lượng; mọi nguyên liệu chưa có giá → null (giữ bình quân)
    public static (decimal InputCost, decimal? UnitCost) Cost(IReadOnlyCollection<(int Quantity, decimal? UnitCost)> used, int actualYield)
    {
        var total = used.Sum(x => x.Quantity * (x.UnitCost ?? 0m));
        var anyCost = used.Any(x => x.Quantity > 0 && x.UnitCost != null);
        return (total, anyCost ? Math.Round(total / actualYield, InventoryCostRules.CostDecimals, MidpointRounding.AwayFromZero) : null);
    }

    private static int Multiply(int quantity, int batches) =>
        (long)quantity * batches <= int.MaxValue ? quantity * batches : throw new BadRequestException("Số lượng quá lớn.");
}

public class ProductionRecipeLineInputDto
{
    [Range(1, int.MaxValue)] public int InputVariantId { get; set; }
    [Range(1, ProductionRules.MaxQuantity)] public int Quantity { get; set; }
}

public class ProductionRecipeUpsertDto
{
    [Range(1, ProductionRules.MaxBatchYield)] public int BatchYield { get; set; }
    // Version đang sửa (null khi tạo mới); khác version hiện tại → 409
    public int? Version { get; set; }
    public List<ProductionRecipeLineInputDto> Lines { get; set; } = [];
}

public class ProductionRecipeLineDto
{
    public int InputVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
}

public class ProductionRecipeDto
{
    public int OutputVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public int BatchYield { get; set; }
    public int Version { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<ProductionRecipeLineDto> Lines { get; set; } = [];
}

public class ProduceInputDto
{
    [Range(1, int.MaxValue)] public int InputVariantId { get; set; }
    [Range(0, int.MaxValue)] public int Quantity { get; set; }
}

public class ProduceDto
{
    [Required, StringLength(ProductionRules.MaxKeyLength)] public string IdempotencyKey { get; set; } = "";
    [Range(1, int.MaxValue)] public int OutputVariantId { get; set; }
    [Range(1, ProductionRules.MaxBatches)] public int Batches { get; set; } = 1;
    // Sản lượng đo được (bỏ trống = theo công thức); lượng nguyên liệu thực tế từng dòng (bỏ trống = theo công thức)
    public int? ActualYield { get; set; }
    public List<ProduceInputDto>? ActualInputs { get; set; }
    [StringLength(ProductionRules.MaxNoteLength)] public string? Note { get; set; }
}

public class ReverseProductionDto
{
    [Required, StringLength(ProductionRules.MaxNoteLength)] public string Reason { get; set; } = "";
}

public class StockProductionLineDto
{
    public int InputVariantId { get; set; }
    public string Sku { get; set; } = "";
    public int PlannedQuantity { get; set; }
    public int ActualQuantity { get; set; }
    public decimal? UnitCost { get; set; }
}

public class StockProductionDto
{
    public int ProductionId { get; set; }
    public int WarehouseId { get; set; }
    public int OutputVariantId { get; set; }
    public string OutputSku { get; set; } = "";
    public int Batches { get; set; }
    public int PlannedYield { get; set; }
    public int ActualYield { get; set; }
    public int RecipeVersion { get; set; }
    public decimal InputCost { get; set; }
    public decimal? UnitCost { get; set; }
    public string? Note { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool Reversed { get; set; }
    public int? ReversedByUserId { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReverseReason { get; set; }
    public List<StockProductionLineDto> Lines { get; set; } = [];
}

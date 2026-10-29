using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v 1d-online (design/online-line-config.md): một dòng giỏ = một cấu hình (variant + tùy chọn chế biến + add-on). Thêm cùng món
// cùng tùy chọn → cộng số lượng; khác tùy chọn → dòng mới. CartItem.ModifierKey = khóa lựa chọn đã giải (ModifierRules.Key).
public class CartItemModifier : Entity
{
    public int CartItemId { get; set; }
    public int ModifierOptionId { get; set; }
}

public class CartItemModifierConfiguration : IEntityTypeConfiguration<CartItemModifier>
{
    public void Configure(EntityTypeBuilder<CartItemModifier> builder)
    {
        builder.ToTable("CartItemModifiers");
        builder.HasIndex(x => new { x.CartItemId, x.ModifierOptionId }).IsUnique();
        builder.HasOne<CartItem>().WithMany(x => x.Modifiers).HasForeignKey(x => x.CartItemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ModifierOption>().WithMany().HasForeignKey(x => x.ModifierOptionId).OnDelete(DeleteBehavior.Restrict);
    }
}

// Checkout đọc dòng giỏ qua interface này (không đọc bảng giỏ trực tiếp)
public interface ICartCheckoutLines
{
    // Các dòng giỏ đã chọn (lần tính giỏ gần nhất) của khách → dòng nháp checkout (tùy chọn + add-on + id dòng giỏ)
    Task<List<CheckoutLineDraft>> GetAsync(int userId, IReadOnlyCollection<int> cartItemIds, CancellationToken ct = default);
    // Gắn tùy chọn (id + nhãn) vào dòng giỏ trả về
    Task FillModifiersAsync(IEnumerable<CartItemResponseDto> items, CancellationToken ct = default);
}

public sealed class CartCheckoutLines(StoreDbContext db) : ICartCheckoutLines
{
    public async Task<List<CheckoutLineDraft>> GetAsync(int userId, IReadOnlyCollection<int> cartItemIds, CancellationToken ct = default)
    {
        if (cartItemIds.Count == 0)
            return [];
        var items = await db.Set<CartItem>().AsNoTracking().Include(x => x.Modifiers).Include(x => x.AddOns)
            .Where(x => x.cart.UserID == userId && cartItemIds.Contains(x.Id) && x.Quantity > 0)
            .OrderBy(x => x.Id).ToListAsync(ct);
        return items.Select(x => new CheckoutLineDraft(x.ProductVariantID, x.Quantity, x.Modifiers.Select(m => m.ModifierOptionId).ToList(),
                x.AddOns.Select(a => new AddOnSelectionInput { AddOnId = a.AddOnId, ChoiceId = a.ChoiceId, Text = a.Text }).ToList(), x.Id))
            .ToList();
    }

    public async Task FillModifiersAsync(IEnumerable<CartItemResponseDto> items, CancellationToken ct = default)
    {
        var list = items.ToList();
        var ids = list.Select(x => x.CartItemID).ToList();
        var rows = await (from m in db.Set<CartItemModifier>().AsNoTracking()
                          join o in db.Set<ModifierOption>() on m.ModifierOptionId equals o.Id
                          join g in db.Set<ModifierGroup>() on o.ModifierGroupId equals g.Id
                          where ids.Contains(m.CartItemId)
                          orderby g.Name, o.SortOrder
                          select new { m.CartItemId, m.ModifierOptionId, Label = g.Name + ": " + o.Name }).ToListAsync(ct);
        foreach (var item in list)
        {
            var mine = rows.Where(x => x.CartItemId == item.CartItemID).ToList();
            item.ModifierOptionIds = mine.Select(x => x.ModifierOptionId).ToList();
            item.Modifiers = mine.Select(x => x.Label).ToList();
        }
    }
}

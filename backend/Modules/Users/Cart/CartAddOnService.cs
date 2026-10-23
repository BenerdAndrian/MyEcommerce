using ef;
using es;
using Microsoft.EntityFrameworkCore;

// Add-on phase 2 (s15r): khách chọn add-on cho một dòng giỏ (thay cả bộ). Giỏ chỉ lưu ý định; giá / tên đọc lại
// mỗi lần xem giỏ và lúc checkout qua IAddOnSelectionResolver (một chỗ kiểm + tính).
public interface ICartAddOnService
{
    // Thay toàn bộ add-on của dòng giỏ (danh sách rỗng = bỏ hết); dòng của người khác → 404
    Task<CartItemResponseDto> SetAsync(int cartItemId, List<AddOnSelectionInput> selections, CancellationToken ct = default);

    // Gắn add-on hiện tại (tên, giá, tiền) vào các dòng giỏ trả về; lựa chọn không còn hợp lệ → AddOnWarning
    Task FillAsync(IEnumerable<CartItemResponseDto> items, CancellationToken ct = default);

    // Lựa chọn đã lưu theo variant của giỏ hiện tại (checkout từ giỏ)
    Task<Dictionary<int, List<AddOnSelectionInput>>> GetSelectionsByVariantAsync(int userId, CancellationToken ct = default);
}

public class CartAddOnService(StoreDbContext db, ICurrentUserService currentUser, IAddOnSelectionResolver resolver) : ICartAddOnService
{
    public async Task<CartItemResponseDto> SetAsync(int cartItemId, List<AddOnSelectionInput> selections, CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        var cartItem = await db.Set<CartItem>()
            .Include(x => x.AddOns)
            .Include(x => x.ProductVariants)
            .FirstOrDefaultAsync(x => x.Id == cartItemId && x.cart.UserID == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm trong giỏ hàng.");

        selections ??= [];
        // Kiểm trước khi lưu (add-on áp cho sản phẩm, lựa chọn hợp lệ, vật tư đủ)
        await resolver.ResolveAsync(cartItem.ProductVariants.ProductID, cartItem.Quantity, selections, ct);

        db.Set<CartItemAddOn>().RemoveRange(cartItem.AddOns);
        foreach (var selection in selections)
        {
            cartItem.AddOns.Add(new CartItemAddOn
            {
                AddOnId = selection.AddOnId,
                ChoiceId = selection.ChoiceId,
                Text = string.IsNullOrWhiteSpace(selection.Text) ? null : selection.Text.Trim()
            });
        }
        await db.SaveChangesAsync(ct);

        var response = new CartItemResponseDto
        {
            CartItemID = cartItem.Id,
            ProductVariantID = cartItem.ProductVariantID,
            ProductID = cartItem.ProductVariants.ProductID,
            Quantity = cartItem.Quantity,
            Price = cartItem.ProductVariants.Price,
            Subtotal = cartItem.ProductVariants.Price * cartItem.Quantity
        };
        await FillAsync([response], ct);
        return response;
    }

    public async Task FillAsync(IEnumerable<CartItemResponseDto> items, CancellationToken ct = default)
    {
        var list = items.ToList();
        var ids = list.Select(x => x.CartItemID).ToList();
        var stored = await db.Set<CartItemAddOn>().AsNoTracking()
            .Where(x => ids.Contains(x.CartItemId))
            .ToListAsync(ct);

        foreach (var item in list)
        {
            var selections = stored.Where(x => x.CartItemId == item.CartItemID).Select(ToInput).ToList();
            if (selections.Count == 0)
                continue;

            try
            {
                item.AddOns = await resolver.ResolveAsync(item.ProductID, item.Quantity, selections, ct);
                item.AddOnAmount = item.AddOns.Sum(x => x.Amount);
            }
            catch (BadRequestException ex)
            {
                // Add-on vừa bị tắt / đổi / hết vật tư: hiện cảnh báo, khách chọn lại; checkout từ giỏ sẽ báo cùng lỗi
                item.AddOnWarning = ex.Message;
            }
        }
    }

    public async Task<Dictionary<int, List<AddOnSelectionInput>>> GetSelectionsByVariantAsync(int userId, CancellationToken ct = default) =>
        (await db.Set<CartItem>().AsNoTracking()
            .Where(x => x.cart.UserID == userId && x.AddOns.Any())
            .Select(x => new { x.ProductVariantID, AddOns = x.AddOns.ToList() })
            .ToListAsync(ct))
        .ToDictionary(x => x.ProductVariantID, x => x.AddOns.Select(ToInput).ToList());

    private static AddOnSelectionInput ToInput(CartItemAddOn x) =>
        new() { AddOnId = x.AddOnId, ChoiceId = x.ChoiceId, Text = x.Text };
}

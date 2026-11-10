using Microsoft.AspNetCore.Mvc.ModelBinding;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Customer")]
public class CartController : ControllerBase
{
    private readonly ICartService _cartService;
    private readonly ICartAddOnService _cartAddOns;

    public CartController(ICartService cartService, ICartAddOnService cartAddOns)
    {
        _cartService = cartService;
        _cartAddOns = cartAddOns;
    }

    // s15r: chọn add-on cho 1 dòng giỏ, thay cả bộ: [{ addOnId, choiceId?, text? }] (rỗng = bỏ hết)
    // s15v 1d-online: tùy chọn chế biến của dòng (body: [optionId, ...], chỉ cần lựa chọn khác mặc định)
    [HttpPut("items/{cartItemId:int}/modifiers")]
    [ProducesResponseType<CartItemResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCartItemModifiersAsync(int cartItemId, [FromBody] List<int>? optionIds) =>
        Ok(await _cartService.SetItemModifiersAsync(cartItemId, optionIds));

    [HttpPut("items/{cartItemId:int}/addons")]
    [ProducesResponseType<CartItemResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCartItemAddOnsAsync(int cartItemId, [FromBody] List<AddOnSelectionInput> selections) =>
        Ok(await _cartAddOns.SetAsync(cartItemId, selections));

    // ============================================================
    // GET: api/cart
    // Lấy toàn bộ CartItem của user hiện tại
    // ============================================================

    [HttpGet]
    [ProducesResponseType<List<CartItemResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCartItemsAsync()
    {
        var result =
            await _cartService.GetCartItemsAsync();

        return Ok(result);
    }


    // ============================================================
    // POST: api/cart/items
    // Thêm sản phẩm vào cart
    // ============================================================

    [HttpPost("items")]
    [ProducesResponseType<CartItemResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddItemToCartAsync(
        [FromBody] AddToCartDto dto)
    {
        var result =
            await _cartService.AddItemToCartAsync(dto);

        return Ok(result);
    }


    // ============================================================
    // PUT: api/cart/items/{cartItemId}
    // Update quantity của CartItem
    //
    // Nếu CartItem selected:
    //     → update DB
    //     → recalculate promotion
    //     → update Redis
    //
    // Nếu CartItem không selected:
    //     → chỉ update DB
    // ============================================================

    [HttpPut("items/{cartItemId}")]
    [ProducesResponseType<CartCalculationResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateCartItemQuantityAsync(
        int cartItemId,
        [FromBody] UpdateCartItemQuantityRequest request)
    {
        var result =
            await _cartService.UpdateCartItemQuantityAsync(
                cartItemId,
                request);

        if (result == null)
        {
            return NoContent();
        }

        return Ok(result);
    }


    // ============================================================
    // DELETE: api/cart/items/{cartItemId}
    // Xóa một CartItem
    //
    // Nếu CartItem selected:
    //     → delete DB
    //     → recalculate promotion
    //     → update Redis
    //
    // Nếu CartItem không selected:
    //     → chỉ delete DB
    // ============================================================

    // s15n: body không bắt buộc (DELETE thường không có body; trước đây thiếu body → 400)
    [HttpDelete("items/{cartItemId}")]
    [ProducesResponseType<CartCalculationResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveCartItemAsync(
        int cartItemId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RemoveCartItemRequest? request)
    {
        request ??= new RemoveCartItemRequest();
        var result =
            await _cartService.RemoveCartItemAsync(
                cartItemId,
                request.SelectedCartItemIds,
                request.Implementations);

        if (result == null)
        {
            return NoContent();
        }

        return Ok(result);
    }


    // ============================================================
    // DELETE: api/cart/items
    // Xóa toàn bộ CartItem
    // ============================================================

    [HttpDelete("items")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteAllCartItemsAsync()
    {
        await _cartService.DeleteAllCartItemsByIdAsync();

        return Ok("Clear cart thành công.");
    }


    // ============================================================
    // POST: api/cart/select
    // Select / Deselect CartItem
    //
    // → Recalculate Auto Promotion
    // → Recalculate User Applied Promotion
    // → Update Redis
    // ============================================================

    [HttpPost("select")]
    [ProducesResponseType<CartCalculationResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SelectCartItemAsync(
        [FromBody] SelectCartItemsRequest request)
    {
        var result =
            await _cartService.SelectCartItemsAsync(
                request.CartItemIds,
                request.Implementations);

        return Ok(result);
    }


    // ============================================================
    // POST: api/cart/promotions/apply
    // Apply Voucher / Coupon
    //
    // → Lấy AutoPromotion từ Redis
    // → Không evaluate lại AutoPromotion
    // → Evaluate User Applied Promotion mới
    // → Update Redis
    // ============================================================

    [HttpPost("promotions/apply")]
    [ProducesResponseType<CartCalculationResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApplyVoucherOrCouponAsync(
        [FromBody] ApplyVoucherOrCouponRequest request)
    {
        var result =
            await _cartService.ApplyVoucherOrCouponAsync(
                request.Implementations,
                request.NewImplementation);

        return Ok(result);
    }
}
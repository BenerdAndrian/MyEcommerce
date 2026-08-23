using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class CartController : ControllerBase
{
    //     GET    /api/cart
    // POST   /api/cart/items
    // PUT    /api/cart/items/{cartItemId}
    // DELETE /api/cart/items/{cartItemId}

    private readonly ICartService _CartService;
    public CartController(ICartService CartService)
    {
        _CartService = CartService;
    }

    [Authorize(Roles = "Customer")]
    [HttpGet]
    public async Task<IActionResult> GetCartItemsAsync()
    {
        System.Console.WriteLine($"đầu vào ");
        var cartItems = await _CartService.GetCartItemsAsync();
        System.Console.WriteLine($"carItems : {cartItems}");
        return Ok(cartItems);
    }

    [Authorize(Roles = "Customer")]
    [HttpPost]
    public async Task<IActionResult> AddItemToCartAsync(AddToCartDto dto)
    {
        var cartItems = await _CartService.AddItemToCartAsync(dto);
        return Ok(cartItems);
    }

    [Authorize(Roles = "Customer")]
    [HttpPut("{cartItemId}")]
    public async Task<IActionResult> UpdateCartItemQuantityAsync(int cartItemId, UpdateCartItemQuantityDto dto)
    {
        await _CartService.UpdateCartItemQuantityAsync(cartItemId, dto);
        return Ok();
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("{cartItemId}")]
    public async Task<IActionResult> DeleteCartByIdAsync(int cartItemId)
    {
        await _CartService.DeleteCartItemByIdAsync(cartItemId);
        return Ok("xóa CartItem thành công");
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("cartItems/all")]
    public async Task<IActionResult> DeleteAllCartItemsAsync()
    {
        await _CartService.DeleteAllCartItemsByIdAsync();
        return Ok("clear cart thanh cong.");
    }

}
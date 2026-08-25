using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/wishlist")]
    public class WishlistController : ControllerBase
    {
        private readonly IWishlistService _wishlistService;

        public WishlistController(IWishlistService wishlistService)
        {
            _wishlistService = wishlistService;
        }


        // =========================================================
        // GET /api/wishlist
        // Lấy wishlist của user hiện tại
        // =========================================================
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetMyWishlist()
        {
            var wishlist = await _wishlistService.GetMyWishlist();

            return Ok(wishlist);
        }


        // =========================================================
        // POST /api/wishlist/items
        // Thêm product vào wishlist
        // =========================================================
        [Authorize]
        [HttpPost("items")]
        public async Task<IActionResult> AddProductToWishlist(
            AddWishlistItemDto dto)
        {
            var item = await _wishlistService.AddProductToWishlist(dto);

            return Ok(item);
        }


        // =========================================================
        // DELETE /api/wishlist/items/{productId}
        // Xóa product khỏi wishlist
        // =========================================================
        [Authorize]
        [HttpDelete("items/{productId}")]
        public async Task<IActionResult> RemoveProductFromWishlist(
            int productId)
        {
            await _wishlistService.RemoveProductFromWishlist(productId);

            return NoContent();
        }


        // =========================================================
        // GET /api/users/{userId}/wishlist
        // Xem wishlist của một user
        // =========================================================
        [HttpGet("/api/users/{userId}/wishlist")]
        public async Task<IActionResult> GetWishlistByUserId(
            int userId)
        {
            var wishlist = await _wishlistService.GetWishlistByUserId(userId);

            return Ok(wishlist);
        }


        // =========================================================
        // GET /api/products/{productId}/wishlist-users
        // Lấy danh sách user đã thêm product vào wishlist
        // =========================================================
        [HttpGet("/api/products/{productId}/wishlist-users")]
        public async Task<IActionResult> GetUsersByProductId(
            int productId)
        {
            var users =
                await _wishlistService.GetUsersByProductId(productId);

            return Ok(users);
        }
    }
}
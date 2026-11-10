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
        [ProducesResponseType<List<WishlistItemResponseDto>>(StatusCodes.Status200OK)]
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
        [ProducesResponseType<WishlistItemResponseDto>(StatusCodes.Status200OK)]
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
        [ProducesResponseType(StatusCodes.Status204NoContent)]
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
        // Riêng tư (s15): chủ tài khoản hoặc Admin
        [Authorize]
        [HttpGet("/api/users/{userId}/wishlist")]
        [ProducesResponseType<WishlistResponseDto>(StatusCodes.Status200OK)]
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
        // Riêng tư (s15): chỉ Admin biết ai thích sản phẩm; công khai chỉ số lượng (wishlist-count)
        [Authorize(Roles = "Admin")]
        [HttpGet("/api/products/{productId}/wishlist-users")]
        [ProducesResponseType<IEnumerable<UserResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetUsersByProductId(
            int productId)
        {
            var users =
                await _wishlistService.GetUsersByProductId(productId);

            return Ok(users);
        }

        // GET /api/products/{productId}/wishlist-count: số lượt thêm vào wishlist (công khai)
        [HttpGet("/api/products/{productId}/wishlist-count")]
        [ProducesResponseType<WishlistCountDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetWishlistCount(int productId)
        {
            return Ok(new WishlistCountDto(productId, await _wishlistService.CountByProductIdAsync(productId)));
        }
    }
}

// Số lượt thêm sản phẩm vào wishlist (công khai)
public sealed record WishlistCountDto(int ProductId, int Count);

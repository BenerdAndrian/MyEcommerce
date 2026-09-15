using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/{controller}")]
    public class CheckoutController : ControllerBase
    {
        private readonly ICheckoutService _CheckoutService;

        public CheckoutController(ICheckoutService CheckoutService)
        {
            _CheckoutService = CheckoutService;
        }


        // =========================================================
        // GET /api/coupons
        // Lấy tất cả coupons
        // =========================================================
        [HttpPost("{productVariantId}")]
        public async Task<IActionResult> CheckoutItemAsync(CheckoutItemDto dto)
        {
            var Checkouts = await _CheckoutService.CheckoutItemAsync(dto);
            return Ok(Checkouts);
        }

        [HttpPost("myCart")]
        public async Task<IActionResult> CheckoutMyCartAsync(CheckoutCartDto dto)
        {
            var Checkouts = await _CheckoutService.CheckoutMyCartAsync(dto);
            return Ok(Checkouts);
        }

    }
}
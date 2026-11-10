using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/coupons")]
    public class CouponController : ControllerBase
    {
        private readonly ICouponService _couponService;

        public CouponController(ICouponService couponService)
        {
            _couponService = couponService;
        }


        // =========================================================
        // GET /api/coupons
        // Lấy tất cả coupons
        // =========================================================
        [HttpGet]
        [ProducesResponseType<PagedResult<CouponResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllCoupons([FromQuery] QueryCouponDto dto)
        {
            var coupons = await _couponService.GetAllCoupons(dto);

            return Ok(coupons);
        }


        // =========================================================
        // GET /api/coupons/{id}
        // Lấy coupon theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<CouponResponseDetailDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCouponById(int id)
        {
            var coupon = await _couponService.GetCouponById(id);

            return Ok(coupon);
        }


        // =========================================================
        // GET /api/coupons/{id}/orders
        // Lấy các order đã sử dụng coupon
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/orders")]
        [ProducesResponseType<IEnumerable<OrderResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCouponOrders(int id)
        {
            var orders = await _couponService.GetCouponOrders(id);

            return Ok(orders);
        }


        // =========================================================
        // POST /api/coupons
        // Tạo coupon
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType<CouponResponseDto>(StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateCoupon(
            CreateCouponDto dto)
        {
            var coupon = await _couponService.CreateCoupon(dto);

            return CreatedAtAction(
                nameof(GetCouponById),
                new { id = coupon.PromotionCouponId },
                coupon);
        }


        // =========================================================
        // PATCH /api/coupons/{id}
        // Cập nhật coupon
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType<CouponResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateCoupon(
            int id,
            UpdateCouponDto dto)
        {
            var coupon =
                await _couponService.UpdateCoupon(id, dto);

            return Ok(coupon);
        }


        // =========================================================
        // DELETE /api/coupons/{id}
        // Xóa coupon
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteCoupon(int id)
        {
            await _couponService.DeleteCoupon(id);

            return NoContent();
        }

        // PATCH giống promotion/rank (s14); DELETE giữ lại làm alias cũ để không gãy client hiện có
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        [HttpDelete("{id}/activate")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> ActivateCoupon(int id)
        {
            await _couponService.ActivateCoupon(id);

            return Ok();
        }

        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        [HttpDelete("{id}/deActivate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeActivateCoupon(int id)
        {
            await _couponService.DeActivateCoupon(id);

            return NoContent();
        }
    }
}
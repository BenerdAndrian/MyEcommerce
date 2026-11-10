using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/promotions")]
    public class PromotionController : ControllerBase
    {
        private readonly IPromotionService _promotionService;

        public PromotionController(IPromotionService promotionService)
        {
            _promotionService = promotionService;
        }


        // =========================================================
        // GET /api/promotions
        // Lấy tất cả promotions
        // =========================================================
        [HttpGet]
        [ProducesResponseType<PagedResult<PromotionResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllPromotions([FromQuery] QueryPromotionDto dto)
        {
            var promotions = await _promotionService.GetAllPromotions(dto);

            return Ok(promotions);
        }


        // =========================================================
        // GET /api/promotions/{id}
        // Lấy promotion theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<PromotionDetailResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPromotionById(int id)
        {
            var promotion = await _promotionService.GetPromotionById(id);

            return Ok(promotion);
        }


        // =========================================================
        // POST /api/promotions
        // Tạo promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType<PromotionResponseDto>(StatusCodes.Status201Created)]
        public async Task<IActionResult> CreatePromotion(
            CreatePromotionDto dto)
        {
            var promotion = await _promotionService.CreatePromotion(dto);

            return CreatedAtAction(
                nameof(GetPromotionById),
                new { id = promotion.PromotionId },
                promotion);
        }


        // =========================================================
        // PATCH /api/promotions/{id}
        // Cập nhật promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType<PromotionResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdatePromotion(
            int id,
            UpdatePromotionDto dto)
        {
            var promotion =
                await _promotionService.UpdatePromotion(id, dto);

            return Ok(promotion);
        }


        // =========================================================
        // DELETE /api/promotions/{id}
        // Xóa promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeletePromotion(int id)
        {
            await _promotionService.DeletePromotion(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/promotions/{id}/activate
        // Kích hoạt promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ActivatePromotion(int id)
        {
            await _promotionService.ActivatePromotion(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/promotions/{id}/deactivate
        // Vô hiệu hóa promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeactivatePromotion(int id)
        {
            await _promotionService.DeactivatePromotion(id);

            return NoContent();
        }


        // =========================================================
        // GET /api/promotions/{id}/orders
        // Lấy các order đã áp dụng promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/orders")]
        [ProducesResponseType<IEnumerable<OrderResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPromotionOrders(int id)
        {
            var orders =
                await _promotionService.GetPromotionOrders(id);

            return Ok(orders);
        }


        // =========================================================
        // GET /api/promotions/{id}/vouchers
        // Lấy các voucher thuộc promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/vouchers")]
        [ProducesResponseType<IEnumerable<VoucherResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPromotionVouchers(int id)
        {
            var vouchers =
                await _promotionService.GetPromotionVouchers(id);

            return Ok(vouchers);
        }


        // =========================================================
        // GET /api/promotions/{id}/coupons
        // Lấy các coupon thuộc promotion
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/coupons")]
        [ProducesResponseType<IEnumerable<CouponResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPromotionCoupons(int id)
        {
            var coupons =
                await _promotionService.GetPromotionCoupons(id);

            return Ok(coupons);
        }
    }
}
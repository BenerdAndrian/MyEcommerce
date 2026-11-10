using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/ratings")]
    public class RatingController : ControllerBase
    {
        private readonly IRatingService _ratingService;

        public RatingController(IRatingService ratingService)
        {
            _ratingService = ratingService;
        }


        // =========================================================
        // GET /api/ratings
        // Lấy tất cả ratings
        // =========================================================
        [HttpGet]
        [ProducesResponseType<IEnumerable<RatingResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllRatings()
        {
            var ratings = await _ratingService.GetAllRatings();

            return Ok(ratings);
        }


        // =========================================================
        // GET /api/ratings/{id}
        // Lấy rating theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<RatingResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRatingById(int id)
        {
            var rating = await _ratingService.GetRatingById(id);

            return Ok(rating);
        }


        // =========================================================
        // GET /api/products/{productId}/ratings
        // Lấy ratings của product
        // =========================================================
        [HttpGet("/api/products/{productId}/ratings")]
        [ProducesResponseType<IEnumerable<RatingResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRatingsByProductId(int productId)
        {
            var ratings =
                await _ratingService.GetRatingsByProductId(productId);

            return Ok(ratings);
        }


        // =========================================================
        // GET /api/users/{userId}/ratings
        // Lấy ratings của user
        // =========================================================
        [HttpGet("/api/users/{userId}/ratings")]
        [ProducesResponseType<IEnumerable<RatingResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRatingsByUserId(int userId)
        {
            var ratings =
                await _ratingService.GetRatingsByUserId(userId);

            return Ok(ratings);
        }


        // =========================================================
        // POST /api/products/{productId}/ratings
        // Tạo rating cho product
        // =========================================================
        [Authorize]
        [HttpPost("/api/products/{productId}/ratings")]
        [ProducesResponseType<RatingResponseDto>(StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateRating(
            int productId,
            CreateRatingDto dto)
        {
            var rating =
                await _ratingService.CreateRating(
                    productId,
                    dto);

            return CreatedAtAction(
                nameof(GetRatingById),
                new { id = rating.RatingID },
                rating);
        }


        // =========================================================
        // PATCH /api/ratings/{id}
        // Cập nhật rating
        // =========================================================
        [Authorize]
        [HttpPatch("{id}")]
        [ProducesResponseType<RatingResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateRating(
            int id,
            UpdateRatingDto dto)
        {
            var rating =
                await _ratingService.UpdateRating(
                    id,
                    dto);

            return Ok(rating);
        }


        // =========================================================
        // DELETE /api/ratings/{id}
        // Xóa rating
        // =========================================================
        [Authorize]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteRating(int id)
        {
            await _ratingService.DeleteRating(id);

            return NoContent();
        }
    }
}
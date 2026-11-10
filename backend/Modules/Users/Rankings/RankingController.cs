using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/ranks")]
    public class RankController : ControllerBase
    {
        private readonly IRankService _rankService;

        public RankController(IRankService rankService)
        {
            _rankService = rankService;
        }


        // =========================================================
        // GET /api/ranks
        // Lấy tất cả ranks
        // =========================================================
        [HttpGet]
        [ProducesResponseType<IEnumerable<RankResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllRanks()
        {
            var ranks = await _rankService.GetAllRanks();

            return Ok(ranks);
        }


        // =========================================================
        // GET /api/ranks/{id}
        // Lấy rank theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<RankResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRankById(int id)
        {
            var rank = await _rankService.GetRankById(id);

            return Ok(rank);
        }


        // =========================================================
        // GET /api/ranks/{id}/users
        // Lấy users đang có rank này
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/users")]
        [ProducesResponseType<IEnumerable<UserResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetUsersByRankId(int id)
        {
            var users = await _rankService.GetUsersByRankId(id);

            return Ok(users);
        }


        // =========================================================
        // POST /api/ranks
        // Tạo rank
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType<RankResponseDto>(StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateRank(
            CreateRankDto dto)
        {
            var rank = await _rankService.CreateRank(dto);

            return CreatedAtAction(
                nameof(GetRankById),
                new { id = rank.RankId },
                rank);
        }


        // =========================================================
        // PATCH /api/ranks/{id}
        // Cập nhật rank
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType<RankResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateRank(
            int id,
            UpdateRankDto dto)
        {
            var rank = await _rankService.UpdateRank(id, dto);

            return Ok(rank);
        }


        // =========================================================
        // DELETE /api/ranks/{id}
        // Xóa rank
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteRank(int id)
        {
            await _rankService.DeleteRank(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/ranks/{id}/activate
        // Kích hoạt rank
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ActivateRank(int id)
        {
            await _rankService.ActivateRank(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/ranks/{id}/deactivate
        // Vô hiệu hóa rank
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeactivateRank(int id)
        {
            await _rankService.DeactivateRank(id);

            return NoContent();
        }


        // =========================================================
        // GET /api/user-ranks
        // Lấy lịch sử rank của tất cả users
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("/api/user-ranks")]
        [ProducesResponseType<IEnumerable<UserRankResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllUserRanks()
        {
            var userRanks = await _rankService.GetAllUserRanks();

            return Ok(userRanks);
        }


        // =========================================================
        // GET /api/users/{userId}/rank
        // Lấy rank hiện tại của user
        // =========================================================
        [HttpGet("/api/users/{userId}/rank")]
        [ProducesResponseType<RankResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCurrentUserRank(int userId)
        {
            var rank = await _rankService.GetCurrentUserRank(userId);

            return Ok(rank);
        }


        // =========================================================
        // GET /api/users/{userId}/rank-history
        // Lấy lịch sử rank của user
        // =========================================================
        // Riêng tư (s15): chủ tài khoản hoặc Admin (hạng hiện tại vẫn công khai: huy hiệu cạnh bình luận)
        [Authorize]
        [HttpGet("/api/users/{userId}/rank-history")]
        [ProducesResponseType<IEnumerable<UserRankResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetUserRankHistory(int userId)
        {
            var history = await _rankService.GetUserRankHistory(userId);

            return Ok(history);
        }
    }
}
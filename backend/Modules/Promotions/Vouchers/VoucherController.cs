using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/vouchers")]
    public class VoucherController : ControllerBase
    {
        private readonly IVoucherService _voucherService;

        public VoucherController(IVoucherService voucherService)
        {
            _voucherService = voucherService;
        }


        // =========================================================
        // GET /api/vouchers
        // Lấy tất cả vouchers co filter
        // =========================================================
        [HttpGet]
        [ProducesResponseType<PagedResult<VoucherResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllVouchers([FromQuery] QueryVoucherDto dto)
        {
            var vouchers = await _voucherService.GetAllVouchers(dto);

            return Ok(vouchers);
        }


        // =========================================================
        // GET /api/vouchers/me?usableOnly=true
        // Voucher khách đang sở hữu (kèm dùng được không + lý do)
        // =========================================================
        [Authorize]
        [HttpGet("me")]
        [ProducesResponseType<List<MyVoucherDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetMyVouchers([FromQuery] bool usableOnly = false)
        {
            return Ok(await _voucherService.GetMyVouchersAsync(usableOnly));
        }

        // =========================================================
        // GET /api/vouchers/{id}
        // Lấy voucher theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<VoucherDetailResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetVoucherById(int id)
        {
            var voucher = await _voucherService.GetVoucherById(id);

            return Ok(voucher);
        }


        // =========================================================
        // GET /api/vouchers/{id}/orders
        // Lấy các order đã sử dụng voucher
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/orders")]
        [ProducesResponseType<IEnumerable<OrderResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetVoucherOrders(int id)
        {
            var orders = await _voucherService.GetVoucherOrders(id);

            return Ok(orders);
        }


        // =========================================================
        // GET /api/vouchers/{id}/users
        // Lấy các user được phát voucher
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}/users")]
        [ProducesResponseType<IEnumerable<UserVoucherResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetVoucherUsers(int id)
        {
            var users = await _voucherService.GetVoucherUsers(id);

            return Ok(users);
        }


        // =========================================================
        // POST /api/vouchers
        // Tạo voucher
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType<VoucherResponseDto>(StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateVoucher(
            CreateVoucherDto dto)
        {
            var voucher = await _voucherService.CreateVoucher(dto);

            return CreatedAtAction(
                nameof(GetVoucherById),
                new { id = voucher.PromotionVoucherId },
                voucher);
        }


        // =========================================================
        // PATCH /api/vouchers/{id}
        // Cập nhật voucher
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType<VoucherResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateVoucher(
            int id,
            UpdateVoucherDto dto)
        {
            var voucher =
                await _voucherService.UpdateVoucher(id, dto);

            return Ok(voucher);
        }


        // =========================================================
        // DELETE /api/vouchers/{id}
        // Xóa voucher
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteVoucher(int id)
        {
            await _voucherService.DeleteVoucher(id);

            return NoContent();
        }


        // =========================================================
        // POST /api/users/{userId}/vouchers/{voucherId}
        // Phát voucher cho user
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost("/api/users/{userId}/vouchers/{voucherId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> AssignVoucherToUser(
            int userId,
            int voucherId)
        {
            await _voucherService.AssignVoucherToUser(
                userId,
                voucherId);

            return NoContent();
        }


        // =========================================================
        // DELETE /api/users/{userId}/vouchers/{voucherId}
        // Thu hồi voucher khỏi user
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("/api/users/{userId}/vouchers/{voucherId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> RemoveVoucherFromUser(
            int userId,
            int voucherId)
        {
            await _voucherService.RemoveVoucherFromUser(
                userId,
                voucherId);

            return NoContent();
        }
    }
}
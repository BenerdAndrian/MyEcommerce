using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/programs")]
    public class ProgramController : ControllerBase
    {
        private readonly IProgramService _programService;

        public ProgramController(IProgramService programService)
        {
            _programService = programService;
        }


        // =========================================================
        // GET /api/programs
        // Lấy tất cả programs
        // =========================================================
        [HttpGet]
        public async Task<IActionResult> GetAllPrograms()
        {
            var programs = await _programService.GetAllPrograms();

            return Ok(programs);
        }


        // =========================================================
        // GET /api/programs/{id}
        // Lấy program theo Id
        // =========================================================
        [HttpGet("{id}")]
        public async Task<IActionResult> GetProgramById(int id)
        {
            var program = await _programService.GetProgramById(id);

            return Ok(program);
        }


        // =========================================================
        // POST /api/programs
        // Tạo program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> CreateProgram(
            CreateProgramDto dto)
        {
            var program = await _programService.CreateProgram(dto);

            return CreatedAtAction(
                nameof(GetProgramById),
                new { id = program.ProgramId },
                program);
        }


        // =========================================================
        // PATCH /api/programs/{id}
        // Cập nhật program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        public async Task<IActionResult> UpdateProgram(
            int id,
            UpdateProgramDto dto)
        {
            var program = await _programService.UpdateProgram(id, dto);

            return Ok(program);
        }


        // =========================================================
        // DELETE /api/programs/{id}
        // Xóa program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteProgram(int id)
        {
            await _programService.DeleteProgram(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/programs/{id}/activate
        // Kích hoạt program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        public async Task<IActionResult> ActivateProgram(int id)
        {
            await _programService.ActivateProgram(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/programs/{id}/deactivate
        // Vô hiệu hóa program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        public async Task<IActionResult> DeactivateProgram(int id)
        {
            await _programService.DeactivateProgram(id);

            return NoContent();
        }


        // =========================================================
        // POST /api/programs/{id}/images
        // Upload image cho program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost("{id}/images")]
        public async Task<IActionResult> AddProgramImage(
            int id,
            AddProgramImageDto dto)
        {
            var image = await _programService.AddProgramImage(id, dto);

            return Ok(image);
        }


        // =========================================================
        // DELETE /api/programs/{id}/images/{imageId}
        // Xóa image khỏi program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}/images/{imageId}")]
        public async Task<IActionResult> DeleteProgramImage(
            int id,
            int imageId)
        {
            await _programService.DeleteProgramImage(id, imageId);

            return NoContent();
        }


        // =========================================================
        // GET /api/programs/{id}/promotions
        // Lấy promotions thuộc program
        // =========================================================
        [HttpGet("{id}/promotions")]
        public async Task<IActionResult> GetProgramPromotions(int id)
        {
            var promotions =
                await _programService.GetProgramPromotions(id);

            return Ok(promotions);
        }


        // =========================================================
        // POST /api/programs/{id}/promotions/{promotionId}
        // Gán promotion vào program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost("{id}/promotions/{promotionId}")]
        public async Task<IActionResult> AddPromotionToProgram(
            int id,
            int promotionId)
        {
            await _programService.AddPromotionToProgram(
                id,
                promotionId);

            return NoContent();
        }


        // =========================================================
        // DELETE /api/programs/{id}/promotions/{promotionId}
        // Gỡ promotion khỏi program
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}/promotions/{promotionId}")]
        public async Task<IActionResult> RemovePromotionFromProgram(
            int id,
            int promotionId)
        {
            await _programService.RemovePromotionFromProgram(
                id,
                promotionId);

            return NoContent();
        }
    }
}
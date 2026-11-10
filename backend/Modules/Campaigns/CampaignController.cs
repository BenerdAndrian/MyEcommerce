using es.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/Campaigns")]
    public class CampaignController : ControllerBase
    {
        private readonly ICampaignService _CampaignService;

        public CampaignController(ICampaignService CampaignService)
        {
            _CampaignService = CampaignService;
        }


        // =========================================================
        // GET /api/Campaigns
        // Lấy tất cả Campaigns
        // =========================================================
        [HttpGet]
        [ProducesResponseType<PagedResult<CampaignResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllCampaigns([FromQuery] QueryCampaignDto dto)
        {
            var Campaigns = await _CampaignService.GetAllCampaigns(dto);

            return Ok(Campaigns);
        }


        // =========================================================
        // GET /api/Campaigns/{id}
        // Lấy Campaign theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<CampaignDetailResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCampaignById(int id)
        {
            var Campaign = await _CampaignService.GetCampaignById(id);

            return Ok(Campaign);
        }


        // =========================================================
        // POST /api/Campaigns
        // Tạo Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType<CampaignResponseDto>(StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateCampaign(
            CreateCampaignDto dto)
        {
            var Campaign = await _CampaignService.CreateCampaign(dto);

            return CreatedAtAction(
                nameof(GetCampaignById),
                new { id = Campaign.CampaignId },
                Campaign);
        }


        // =========================================================
        // PATCH /api/Campaigns/{id}
        // Cập nhật Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType<CampaignResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateCampaign(
            int id,
            UpdateCampaignDto dto)
        {
            var Campaign = await _CampaignService.UpdateCampaign(id, dto);

            return Ok(Campaign);
        }


        // =========================================================
        // DELETE /api/Campaigns/{id}
        // Xóa Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteCampaign(int id)
        {
            await _CampaignService.DeleteCampaign(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/Campaigns/{id}/activate
        // Kích hoạt Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ActivateCampaign(int id)
        {
            await _CampaignService.ActivateCampaign(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/Campaigns/{id}/deactivate
        // Vô hiệu hóa Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeactivateCampaign(int id)
        {
            await _CampaignService.DeactivateCampaign(id);

            return NoContent();
        }


        // =========================================================
        // POST /api/Campaigns/{id}/images
        // Upload image cho Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost("{id}/images")]
        [ProducesResponseType<UploadImagesResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> AddCampaignImage(
            int id,
            AddCampaignImageDto dto)
        {
            return Ok(await _CampaignService.AddCampaignImage(id, dto));
        }


        // =========================================================
        // DELETE /api/Campaigns/{id}/images/{imageId}
        // Xóa image khỏi Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}/images/{imageId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteCampaignImage(
            int id,
            int imageId)
        {
            await _CampaignService.DeleteCampaignImage(id, imageId);

            return NoContent();
        }


        // =========================================================
        // GET /api/Campaigns/{id}/promotions
        // Lấy promotions thuộc Campaign
        // =========================================================
        [HttpGet("{id}/promotions")]
        [ProducesResponseType<IEnumerable<PromotionResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCampaignPromotions(int id)
        {
            var promotions =
                await _CampaignService.GetCampaignPromotions(id);

            return Ok(promotions);
        }


        // =========================================================
        // POST /api/Campaigns/{id}/promotions/{promotionId}
        // Gán promotion vào Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost("{id}/promotions/{promotionId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> AddPromotionToCampaign(
            int id,
            int promotionId)
        {
            await _CampaignService.AddPromotionToCampaign(
                id,
                promotionId);

            return NoContent();
        }


        // =========================================================
        // DELETE /api/Campaigns/{id}/promotions/{promotionId}
        // Gỡ promotion khỏi Campaign
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}/promotions/{promotionId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> RemovePromotionFromCampaign(
            int id,
            int promotionId)
        {
            await _CampaignService.RemovePromotionFromCampaign(
                id,
                promotionId);

            return NoContent();
        }
    }
}
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/tags")]
    public class TagController : ControllerBase
    {
        private readonly ITagService _tagService;

        public TagController(ITagService tagService)
        {
            _tagService = tagService;
        }


        // =========================================================
        // GET /api/tags
        // Lấy tất cả tags
        // =========================================================
        [HttpGet]
        [ProducesResponseType<IEnumerable<TagResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllTags()
        {
            var tags = await _tagService.GetAllTags();

            return Ok(tags);
        }


        // =========================================================
        // GET /api/tags/{id}
        // Lấy tag theo Id
        // =========================================================
        [HttpGet("{id}")]
        [ProducesResponseType<TagDetailsResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetTagById(int id)
        {
            var tag = await _tagService.GetTagById(id);

            return Ok(tag);
        }


        // =========================================================
        // GET /api/products/{productId}/tags
        // Lấy tất cả tags của product
        // =========================================================
        [HttpGet("/api/products/{productId}/tags")]
        [ProducesResponseType<IEnumerable<TagResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetTagsByProductId(int productId)
        {
            var tags = await _tagService.GetTagsByProductId(productId);

            return Ok(tags);
        }


        // =========================================================
        // POST /api/tags
        // Tạo tag
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateTag(CreateTagDto dto)
        {
            await _tagService.CreateTag(dto);

           return Ok();
        }


        // =========================================================
        // PATCH /api/tags/{id}
        // Cập nhật tag
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateTag(
            int id,
            UpdateTagDto dto)
        {
            await _tagService.UpdateTag(id, dto);

            return Ok();
        }


        // =========================================================
        // DELETE /api/tags/{id}
        // Xóa tag
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteTag(int id)
        {
            await _tagService.DeleteTag(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/tags/{id}/activate
        // Kích hoạt tag
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ActivateTag(int id)
        {
            await _tagService.ActivateTag(id);

            return NoContent();
        }


        // =========================================================
        // PATCH /api/tags/{id}/deactivate
        // Vô hiệu hóa tag
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeactivateTag(int id)
        {
            await _tagService.DeactivateTag(id);

            return NoContent();
        }


        // =========================================================
        // POST /api/products/{productId}/tags/{tagId}
        // Gán tag cho product
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost("/api/products/{productId}/tags/{tagId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> AddTagToProduct(
            int productId,
            int tagId)
        {
            await _tagService.AddTagToProduct(productId, tagId);

            return NoContent();
        }


        // =========================================================
        // DELETE /api/products/{productId}/tags/{tagId}
        // Gỡ tag khỏi product
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("/api/products/{productId}/tags/{tagId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> RemoveTagFromProduct(
            int productId,
            int tagId)
        {
            await _tagService.RemoveTagFromProduct(productId, tagId);

            return NoContent();
        }
    }
}
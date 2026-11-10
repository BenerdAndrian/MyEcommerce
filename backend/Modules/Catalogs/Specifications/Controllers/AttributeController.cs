using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/attributes")]
    public class AttributeController : ControllerBase
    {
        private readonly IAttributeService _attributeService;

        public AttributeController(IAttributeService attributeService)
        {
            _attributeService = attributeService;
        }

        // =========================================================
        // POST /api/attributes
        // Tạo attribute
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ProducesResponseType<AttributeResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateAttributeAsync(
            [FromBody] CreateAttributeDto dto)
        {
            var attribute =
                await _attributeService.CreateAttributeAsync(dto);

            return Ok(attribute);
        }

        // =========================================================
        // GET /api/attributes
        // Lấy tất cả attributes
        // =========================================================
        [HttpGet]
        [ProducesResponseType<List<AttributeResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllAttributesAsync()
        {
            var attributes =
                await _attributeService.GetAllAttributesAsync();

            return Ok(attributes);
        }

        // =========================================================
        // GET /api/attributes/{id}
        // Lấy một attribute
        // =========================================================
        [HttpGet("{id:int}")]
        [ProducesResponseType<AttributeResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAttributeByIdAsync(int id)
        {
            var attribute =
                await _attributeService.GetAttributeByIdAsync(id);

            return Ok(attribute);
        }

        // =========================================================
        // PUT /api/attributes/{id}
        // Update attribute
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpPut("{id:int}")]
        [ProducesResponseType<AttributeResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateAttributeAsync(
            int id,
            [FromBody] UpdateAttributeDto dto)
        {
            var attribute =
                await _attributeService.UpdateAttributeAsync(id, dto);

            return Ok(attribute);
        }

        // =========================================================
        // DELETE /api/attributes/{id}
        // Xóa attribute
        // =========================================================
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteAttributeAsync(int id)
        {
            await _attributeService.DeleteAttributeAsync(id);

            return NoContent();
        }
    }
}
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/packaging-specs")]
    [Authorize(Roles = "Admin")]
    public class PackagingSpecController : ControllerBase
    {
        private readonly IPackagingSpecService _packagingSpecService;

        public PackagingSpecController(
            IPackagingSpecService packagingSpecService)
        {
            _packagingSpecService = packagingSpecService;
        }

        // ==========================================
        // GET PRODUCT PACKAGING SPEC
        // ==========================================

        [HttpGet("products/{productId:int}")]
        [ProducesResponseType<PackagingResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetProductPackagingSpec(
            int productId)
        {
            var packagingSpec =
                await _packagingSpecService
                    .GetProductPackagingSpecAsync(productId);

            return Ok(packagingSpec);
        }

        // ==========================================
        // GET PRODUCT VARIANT PACKAGING SPEC
        // ==========================================

        [HttpGet("variants/{productVariantId:int}")]
        [ProducesResponseType<PackagingResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetProductVariantPackagingSpec(
            int productVariantId)
        {
            var packagingSpec =
                await _packagingSpecService
                    .GetProductVariantPackagingSpecsAsync(productVariantId);

            return Ok(packagingSpec);
        }

        // ==========================================
        // GET ALL
        // ==========================================

        [HttpGet]
        [ProducesResponseType<List<PackagingResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllPackagingSpecsAsync()
        {
            var packagingSpecs =
                await _packagingSpecService
                    .GetAllPackagingSpecsAsync();

            return Ok(packagingSpecs);
        }

        // ==========================================
        // UPDATE PRODUCT VARIANT PACKAGING SPEC
        // ==========================================

        [HttpPut("variants/{productVariantId:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult>
            UpdateProductVariantPackagingSpecs(
                int productVariantId, UpdatePackagingSpecDto dto)
        {
            await _packagingSpecService
                .UpdateProductVariantPackagingSpecsAsync(
                    productVariantId, dto);

            return NoContent();
        }

        // ==========================================
        // UPDATE PRODUCT PACKAGING SPEC
        // ==========================================

        [HttpPut("products/{id:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult>
            UpdateProductPackagingSpecs(
                int id, UpdatePackagingSpecDto dto)
        {
            await _packagingSpecService
                .UpdateProductPackagingSpecsAsync(
                    id, dto);

            return NoContent();
        }

        [HttpPost("products/{productId:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult>
           CreateProductPackagingSpecs(
               int productId, CreatePackagingSpecDto dto)
        {
            await _packagingSpecService
                .CreateProductPackagingSpec(
                    productId, dto);

            return NoContent();
        }

        [HttpPost("productVariants/{productVariantId:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult>
                  CreateProductVariantPackagingSpecs(
                      int productVariantId, CreatePackagingSpecDto dto)
        {
            await _packagingSpecService
                .CreateProductVariantPackagingSpec(
                    productVariantId, dto);

            return NoContent();
        }
    }
}
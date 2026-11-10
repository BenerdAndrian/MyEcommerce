using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api")]
public class ProductVariantSpecificationController
    : ControllerBase
{
    private readonly IProductVariantSpecificationService _service;

    public ProductVariantSpecificationController(
        IProductVariantSpecificationService service)
    {
        _service = service;
    }

    [Authorize(Roles = "Admin")]
    [HttpPost(
        "product-variants/{productVariantId:int}/specifications")]
    [ProducesResponseType<ProductVariantSpecificationResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(
        int productVariantId,
        CreateProductVariantSpecificationDto dto)
    {
        var result =
            await _service.CreateAsync(
                productVariantId,
                dto);

        return Ok(result);
    }

    [HttpGet(
        "product-variants/{productVariantId:int}/specifications")]
    [ProducesResponseType<List<ProductVariantSpecificationResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        int productVariantId)
    {
        var result =
            await _service.GetByProductVariantIdAsync(
                productVariantId);

        return Ok(result);
    }

    [HttpGet(
        "product-variant-specifications/{id:int}")]
    [ProducesResponseType<ProductVariantSpecificationResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(int id)
    {
        var result =
            await _service.GetByIdAsync(id);

        return Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut(
        "product-variant-specifications/{id:int}")]
    [ProducesResponseType<ProductVariantSpecificationResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        int id,
        UpdateAttributeValueDto dto)
    {
        return Ok(await _service.UpdateAsync(id, dto));
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete(
        "product-variant-specifications/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteAsync(id);

        return NoContent();
    }
}
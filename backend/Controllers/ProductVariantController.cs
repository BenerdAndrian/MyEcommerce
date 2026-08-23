using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api")]
public class ProductVariantController : ControllerBase
{
    private readonly IProductVariantService _productVariantService;

    public ProductVariantController(
        IProductVariantService productVariantService)
    {
        _productVariantService = productVariantService;
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("products/{productId}/variants")]
    public async Task<IActionResult> Create(
        int productId,
        CreateProductVariantDto dto)
    {
        System.Console.WriteLine($"xoc ls: {productId} - {dto.SKU} - {dto.OptionValueIDs[1]}");
        var result = await _productVariantService.CreateAsync(
            productId,
            dto);
        System.Console.WriteLine("endf");
        return CreatedAtAction(
            nameof(GetByProductId),
            new { productId = result.ProductID },
            result);
    }
    
    [HttpGet("products/productVariant/{productId}")]
    public async Task<IActionResult> GetByProductId(
        int productId)
    {
        var result = await _productVariantService
            .GetByProductIdAsync(productId);

        return Ok(result);
    }

    [HttpGet("product-variants/{productVariantId}")]
    public async Task<IActionResult> GetProductVariantDetailByProductId(int productVariantId)
    {
        var result = await _productVariantService.GetProductVariantDetailByProductId(productVariantId);

        return Ok(result);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPut("product-variants/{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateProductVariantDto dto)
    {
        var result = await _productVariantService.UpdateAsync(
            id,
            dto);

        return Ok(result);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpDelete("product-variants/{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _productVariantService.DeleteAsync(id);

        return NoContent();
    }
}
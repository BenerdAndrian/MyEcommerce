using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
[ApiController]

[Route("api/[controller]")]
public class ProductOptionController : ControllerBase
{
    
    private readonly IProductOptionService _productOptionService;
    public ProductOptionController(IProductOptionService productOptionService)
    {
        _productOptionService = productOptionService;
    }

    [HttpGet]
    [ProducesResponseType<List<ProductOptionResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProductOptions(int productID)
    {
        
        var productOpts = await _productOptionService.GetProductOptions(productID);
        return Ok(productOpts);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{productID}")]
    [ProducesResponseType<ProductOptionResponseDto>(StatusCodes.Status200OK)]
     public async Task<IActionResult> CreateProductOption(int productID,CreateProductOptionDto dto)
    {
        var productOpts = await _productOptionService.CreateProductOption(productID,dto);
        return Ok(productOpts);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{productOptionID}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
     public async Task<IActionResult> DeleteProductOption(int productOptionID)
    {
        await _productOptionService.DeleteProductOption(productOptionID);
        return NoContent();
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPut("{productOptionID}")]
    [ProducesResponseType<ProductOptionResponseDto>(StatusCodes.Status200OK)]
      public async Task<IActionResult> UpdateProductOption(int productOptionID,UpdateProductOptionDto dto)
    {
        var productOpts = await _productOptionService.UpdateProductOption(productOptionID,dto);
        return Ok(productOpts);
    }
}
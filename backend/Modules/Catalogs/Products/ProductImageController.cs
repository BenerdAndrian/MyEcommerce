using Features.Catalog.Products.Contracts;
using Infrastructure.Storage.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]

public class ProductImageController : ControllerBase
{
    private readonly IProductImageService _imageService;

    public ProductImageController(IProductImageService imageService)
    {
        _imageService = imageService;
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPost("{productID}")]
    // multipart: productImageDto[0].Image, productImageDto[0].IsPrimary, ... (thiếu [FromForm] → [ApiController] bind JSON → 415)
    [ProducesResponseType<UploadProductImagesResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UploadProductImages(int productID, [FromForm] List<UploadProductImageDto> productImageDto)
    {
        var uploadImgDto = await _imageService.UploadProductImagesAsync(productID,productImageDto,"products");
        return Ok(uploadImgDto);
    }
    
    [HttpGet("{productID}")]
    [ProducesResponseType<List<ProductImageDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProductImages(int productID)
    {
        var productImages = await _imageService.GetProductImagesAsync(productID);
        return Ok(productImages);
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("{productID}/{productImageID}/primary")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePrimaryImg(int productID, int productImageID)
    {
        // Tham số đặt tên: hàm nhận (ảnh, sản phẩm); trước đây truyền ngược → "Không tìm thấy ảnh sản phẩm"
        await _imageService.ChangePrimaryImageAsync(productImageId: productImageID, productId: productID);
        return NoContent();
    }
    [Authorize(Roles = "Admin")]
    [HttpDelete("{productImageID}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteProductImage(int productImageID)
    {
        await _imageService.DeleteProductImageAsync(productImageID);
        return NoContent();
    }
}
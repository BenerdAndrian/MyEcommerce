using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]

public class ProductImageController : ControllerBase
{
    private readonly IImageService _imageService;

    public ProductImageController(IImageService imageService)
    {
        _imageService = imageService;
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPost("{productID}")]
    public async Task<IActionResult> UploadProductImages(int productID, List<UploadProductImageDto> productImageDto)
    {
        var uploadImgDto = await _imageService.UploadProductImages(productID,productImageDto,"products");
        return Ok(uploadImgDto);
    }
    
    [HttpGet("{productID}")]
    public async Task<IActionResult> GetProductImages(int productID)
    {
        var productImages = await _imageService.GetProductImages(productID);
        return Ok(productImages);
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("{productID}/{productImageID}/primary")]
    public async Task<IActionResult> ChangePrimaryImg(int productID, int productImageID)
    {
        await _imageService.ChangePrimaryImg(productID, productImageID);
        return Ok("chuyển ảnh chính thành công. ");
    }
    [Authorize(Roles = "Admin")]
    [HttpDelete("{productImageID}")]
    public async Task<IActionResult> DeleteProductImage(int productImageID)
    {
        await _imageService.DeleteProductImage(productImageID);
        return Ok("Xóa ảnh sản phẩm thành công.");
    }
}
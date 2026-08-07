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

    [HttpPost("{productID}")]
    public async Task<IActionResult> UploadProductImages(int productID, List<UploadProductImageDto> productImageDto)
    {
        var uploadImgDto = await _imageService.UploadProductImages(productID,productImageDto);
        return Ok(uploadImgDto);
    }
    
    [HttpGet("{productID}")]
    public async Task<IActionResult> GetProductImages(int productID)
    {
        var productImages = await _imageService.GetProductImages(productID);
        return Ok(productImages);
    }
    
    [HttpPatch("{productID}/{productImageID}/primary")]
    public async Task<IActionResult> ChangePrimaryImg(int productID, int productImageID)
    {
        await _imageService.ChangePrimaryImg(productID, productImageID);
        return Ok("chuyển ảnh chính thành công. ");
    }

    [HttpDelete("{productImageID}")]
    public async Task<IActionResult> DeleteProductImage(int productImageID)
    {
        await _imageService.DeleteProductImage(productImageID);
        return Ok("Xóa ảnh sản phẩm thành công.");
    }
}
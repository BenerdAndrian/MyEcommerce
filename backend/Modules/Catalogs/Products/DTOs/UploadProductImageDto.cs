public class UploadProductImageDto
{

    public bool IsPrimary { get; set; }

    // null = ảnh chung của sản phẩm (mọi variant); có giá trị = ảnh riêng của variant (phải thuộc sản phẩm)
    public int? ProductVariantId { get; set; }

    public IFormFile Image { get; set; } = null!;
}
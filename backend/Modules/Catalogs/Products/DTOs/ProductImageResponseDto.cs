// GET api/ProductImage/{productId}: id để xóa / đặt ảnh chính; ProductVariantId null = ảnh chung của sản phẩm
public class ProductImageDto
{
    public int ProductImageId { get; set; }

    public int? ProductVariantId { get; set; }

    public string Url { get; set; } = "";

    public string PublicId { get; set; } = "";

    public bool IsPrimary { get; set; }

    public int DisplayOrder { get; set; }
}

public class SuccessUploadProductImageResDto
{
    public int ProductImageID { get; set; }

    public int? ProductVariantId { get; set; }

    public string ImageUrl { get; set; } = "";

    public bool IsPrimary { get; set; }
}

public class FailedUploadProductImageResDto
{
    public string FileName { get; set; } = "";

    public string Message { get; set; } = "";
}

public class UploadProductImagesResponseDto
{
    public List<SuccessUploadProductImageResDto> Uploaded { get; set; } = [];

    public List<FailedUploadProductImageResDto> Failed { get; set; } = [];
}
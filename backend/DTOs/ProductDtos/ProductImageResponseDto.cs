public class SuccessUploadProductImageResDto
{
    public int ProductImageID { get; set; }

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
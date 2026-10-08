public class ImageUploadDto
{
    public int Index{set;get;}
    public string FileName { get; set; } = null!;
    public string ImageUrl{set;get;} = null!;
    public string PublicId{set;get;} = null!;

}
public class ImageUploadCoreDto
{
    public List<ImageUploadDto> imageUploadDtos{set;get;} = null!;
    public List<FailedRes> FailRes{set;get;} = null!;
}

public class FailedDeleteImageOnStorage
{
    public string PublicId{set;get;} = null!;
    public string Message{set;get;} = null!;
}

public class FailedRes
{
     public string FileName { get; set; } = "";

    public string Message { get; set; } = "";
}
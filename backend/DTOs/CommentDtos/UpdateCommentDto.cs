using System.ComponentModel.DataAnnotations;

public class UpdateCommentDto
{
    [StringLength(200,MinimumLength = 1,ErrorMessage = "Nội dung đánh giá trong khoảng 1-200 ký tự.")]
    public string Content{set;get;}=null!;
    public List<IFormFile>? Images{set;get;}
}

public class AddCommentImagesDto
{
    public List<IFormFile>? Images{set;get;}
}


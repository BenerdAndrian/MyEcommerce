using FluentValidation;

public class UpdatePackagingSpecValidator
    : AbstractValidator<UpdatePackagingSpecDto>
{
    public UpdatePackagingSpecValidator()
    {
        RuleFor(x => x.Weight)
            .GreaterThan(0)
            .WithMessage("Khối lượng phải lớn hơn 0.");

        RuleFor(x => x.Width)
            .GreaterThan(0)
            .WithMessage("Chiều rộng phải lớn hơn 0.");

        RuleFor(x => x.Length)
            .GreaterThan(0)
            .WithMessage("Chiều dài phải lớn hơn 0.");

        RuleFor(x => x.Height)
            .GreaterThan(0)
            .WithMessage("Chiều cao phải lớn hơn 0.");

        RuleFor(x => x.Description)
            .MaximumLength(1000)
            .When(x => x.Description != null)
            .WithMessage("Mô tả không được vượt quá 1000 ký tự.");

        RuleFor(x => x.Image)
            .Must(IsValidImage)
            .When(x => x.Image != null)
            .WithMessage("File hình ảnh không hợp lệ.");

        RuleFor(x => x.Image)
            .Must(x => x!.Length <= 5 * 1024 * 1024)
            .When(x => x.Image != null)
            .WithMessage("Hình ảnh không được vượt quá 5MB.");
    }

    private static bool IsValidImage(IFormFile? file)
    {
        if (file == null)
            return true;

        var allowedExtensions = new[]
        {
            ".jpg",
            ".jpeg",
            ".png",
            ".webp"
        };

        var extension =
            Path.GetExtension(file.FileName)
                .ToLowerInvariant();

        return allowedExtensions.Contains(extension);
    }
}
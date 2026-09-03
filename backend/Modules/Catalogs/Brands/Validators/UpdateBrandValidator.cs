using FluentValidation;

public class UpdateBrandValidator
    : AbstractValidator<UpdateBrandDto>
{
    public UpdateBrandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Description)
            .MaximumLength(500);

        RuleFor(x => x.LogoUrl)
            .MaximumLength(500);

        RuleFor(x => x.WebsiteUrl)
            .MaximumLength(500);
    }
}
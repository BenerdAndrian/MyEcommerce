//cài package: dotnet add package FluentValidation
// dotnet add package FluentValidation.DependencyInjectionExtensions
//đây là 2 package giúp validate tầng DTO ở file riêng mà ko viết thẳng dataAnotation (khác fluentApi nhé, fluentApi là validate ở tầng entity-db) vả lại data anotation có nhiều hạn chế, một số validate cần validate ở service thì dùng cái này ngon lắm.
using FluentValidation;

public class CreateBrandValidator
    : AbstractValidator<CreateBrandDto>
{
    public CreateBrandValidator()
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
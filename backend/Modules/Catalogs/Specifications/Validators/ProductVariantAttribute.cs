using FluentValidation;

public class CreateProductVariantSpecificationValidator
    : AbstractValidator<CreateProductVariantSpecificationDto>
{
    public CreateProductVariantSpecificationValidator()
    {
        RuleFor(x => x.SpecificationId)
            .GreaterThan(0);

        RuleFor(x => x.ValueString)
            .MaximumLength(500)
            .When(x => x.ValueString != null);
    }
}
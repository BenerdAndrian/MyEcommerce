using FluentValidation;

public class CreateProductAttributeValidator
    : AbstractValidator<CreateProductAttributeDto>
{
    public CreateProductAttributeValidator()
    {
        RuleFor(x => x.AttributeId)
            .GreaterThan(0);

        RuleFor(x => x.ValueString)
            .MaximumLength(500)
            .When(x => x.ValueString != null);
    }
}
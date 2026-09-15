using FluentValidation;

public class CreateAttributeValidator : AbstractValidator<CreateAttributeDto>
{
    public CreateAttributeValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Unit)
            .MaximumLength(20);

        RuleFor(x => x.DataType)
            .IsInEnum();
    }
}

public class UpdateAttributeValidator : AbstractValidator<UpdateAttributeDto>
{
    public UpdateAttributeValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Unit)
            .MaximumLength(20);

        RuleFor(x => x.DataType)
            .IsInEnum();
    }
}
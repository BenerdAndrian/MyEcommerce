using FluentValidation;

public class CreateParcelValidator
    : AbstractValidator<CreateParcelDto>
{
    public CreateParcelValidator()
    {
        RuleFor(x => x.ParcelWidth)
            .GreaterThan(0)
            .WithMessage("Chiều rộng kiện hàng phải lớn hơn 0.");

        RuleFor(x => x.ParcelLength)
            .GreaterThan(0)
            .WithMessage("Chiều dài kiện hàng phải lớn hơn 0.");

        RuleFor(x => x.ParcelHeight)
            .GreaterThan(0)
            .WithMessage("Chiều cao kiện hàng phải lớn hơn 0.");

        RuleFor(x => x.ParcelWeight)
            .GreaterThan(0)
            .WithMessage("Khối lượng kiện hàng phải lớn hơn 0.");
    }
}
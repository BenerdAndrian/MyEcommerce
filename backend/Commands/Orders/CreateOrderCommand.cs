//command: model nghiệp vụ (!= DTO: model API)
public record CreateOrderCommand
{
    public string ReceiverName { get; init; } = null!;
    public string ReceiverPhone { get; init; } = null!;
    public string ShippingAddress { get; init; } = null!;

    public int CountryId { get; init; }

    public string? StateProvince { get; init; }
    public string? City { get; init; }
    public string? PostalCode { get; init; }

    public int? ProvinceID { get; init; }
    public int? WardID { get; init; }

    public int PaymentMethodId { get; init; }
    public int ShippingMethodId { get; init; }

    public List<OrderItemCommand> Items { get; init; } = [];
}
public interface IParcelSpecificationCalculator
{
    ShippingSpecDto? Calculate(
        List<ProductVariantInOrder> items);
}
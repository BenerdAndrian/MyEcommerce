public class ParcelSpecificationCalculator
    : IParcelSpecificationCalculator
{
    public ShippingSpecDto? Calculate(
        List<ProductVariantInOrder> items)
    {
        if (items == null || items.Count == 0)
            return null;

        decimal totalWeight = 0;
        decimal totalHeight = 0;

        decimal maxWidth = 0;
        decimal maxLength = 0;

        foreach (var item in items)
        {
            if (item.PackagingSpec == null)
                return null;

            var spec = item.PackagingSpec;

            totalWeight +=
                spec.Weight * item.Quantity;

            totalHeight +=
                spec.Height * item.Quantity;

            maxWidth =
                Math.Max(
                    maxWidth,
                    spec.Width);

            maxLength =
                Math.Max(
                    maxLength,
                    spec.Length);
        }

        return new ShippingSpecDto
        {
            TotalWeight = totalWeight,
            TotalHeight = totalHeight,
            MaxWidth = maxWidth,
            MaxLength = maxLength
        };
    }
}
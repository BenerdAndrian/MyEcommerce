// Ước lượng kích thước kiện từ PackagingSpec (1 đơn vị đã đóng gói, gram/cm): mô hình xếp chồng 1 cột.
// Mỗi hộp được đặt nằm trên mặt lớn nhất (cạnh ngắn nhất làm chiều cao, PackagingDimensions.Normalize),
// nên kết quả không phụ thuộc thứ tự admin nhập L/W/H:
//   cân nặng = Σ weight × qty; cao = Σ cạnh ngắn × qty; dài/rộng = max cạnh dài/cạnh giữa.
// Đây là cận trên an toàn (không giả định xếp lồng/xếp cạnh nhau); kiện vượt giới hạn sẽ được tách.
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
            var (length, width, height) = PackagingDimensions.Normalize(spec.Length, spec.Width, spec.Height);

            totalWeight +=
                spec.Weight * item.Quantity;

            totalHeight +=
                height * item.Quantity;

            maxWidth =
                Math.Max(
                    maxWidth,
                    width);

            maxLength =
                Math.Max(
                    maxLength,
                    length);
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

public static class PackagingDimensions
{
    // Sắp 3 cạnh giảm dần: Length ≥ Width ≥ Height (hướng đặt hộp nằm trên mặt lớn nhất)
    public static (decimal Length, decimal Width, decimal Height) Normalize(decimal a, decimal b, decimal c)
    {
        var sorted = new[] { a, b, c }.OrderByDescending(x => x).ToArray();
        return (sorted[0], sorted[1], sorted[2]);
    }
}

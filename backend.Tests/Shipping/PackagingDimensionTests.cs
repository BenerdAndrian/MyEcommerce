namespace backend.Tests.Shipping;

public class PackagingDimensionTests
{
    private static ProductVariantInOrder Unit(decimal l, decimal w, decimal h, int qty) => new()
    {
        ProductVariantId = 1,
        SKU = "X",
        Quantity = qty,
        PackagingSpec = new PackagingSpec { Weight = 100m, Length = l, Width = w, Height = h, Quantity = 1 }
    };

    [Fact]
    public void Stacked_parcel_does_not_depend_on_the_order_dimensions_were_entered()
    {
        var calculator = new ParcelSpecificationCalculator();

        // Cùng 1 hộp 30×20×5 nhập theo 2 thứ tự khác nhau: xếp chồng theo cạnh ngắn nhất
        var a = calculator.Calculate([Unit(30m, 20m, 5m, 4)])!;
        var b = calculator.Calculate([Unit(5m, 30m, 20m, 4)])!;

        Assert.Equal((400m, 20m, 20m, 30m), (a.TotalWeight, a.TotalHeight, a.MaxWidth, a.MaxLength));
        Assert.Equal((a.TotalWeight, a.TotalHeight, a.MaxWidth, a.MaxLength), (b.TotalWeight, b.TotalHeight, b.MaxWidth, b.MaxLength));
    }

    [Fact]
    public void Internal_oversized_classification_uses_normalized_dimensions_and_the_dimension_sum()
    {
        var config = new ShippingSystemConfig
        {
            OversizedMaxWeight = 15_000m,
            OversizedMaxLength = 100m,
            OversizedMaxWidth = 80m,
            OversizedMaxHeight = 80m,
            OversizedMaxDimensionSum = 220m
        };

        // Thanh dài 110 cm nhập vào ô Height: vẫn là cạnh dài nhất → cồng kềnh
        Assert.True(ShippingMethodIntegrateCalculation.IsOversized(new PackagingSpec { Weight = 1_000m, Length = 10m, Width = 10m, Height = 110m }, config));
        // Mỗi cạnh trong ngưỡng nhưng tổng 3 cạnh vượt
        Assert.True(ShippingMethodIntegrateCalculation.IsOversized(new PackagingSpec { Weight = 1_000m, Length = 99m, Width = 79m, Height = 45m }, config));
        Assert.False(ShippingMethodIntegrateCalculation.IsOversized(new PackagingSpec { Weight = 14_999m, Length = 99m, Width = 79m, Height = 41m }, config));
    }

    [Theory]
    [InlineData("Thành phố Hồ Chí Minh", "Hồ Chí Minh")]
    [InlineData("Tỉnh Lạng Sơn", "Lạng Sơn")]
    [InlineData("Hà Nội", "Hà Nội")]
    public void Province_names_use_the_ghn_canonical_form(string stored, string ghn)
    {
        Assert.Equal(ghn, GhnProvider.GhnProvinceName(stored));
    }
}

public class VietnameseTextTests
{
    [Theory]
    [InlineData("Phường Yên Hoà", "Phường Yên Hòa")]
    [InlineData("Xã Đàm Thuỷ", "Xã Đàm Thủy")]
    [InlineData("Thanh Hoá", "Thanh Hóa")]
    [InlineData("Khánh Hoà", "Khánh Hòa")]
    [InlineData("Xã Hoà Lạc", "Xã Hòa Lạc")]
    [InlineData("Phường Hoàng Mai", "Phường Hoàng Mai")] // có phụ âm cuối: không đổi
    [InlineData("Xã Quý Lộc", "Xã Quý Lộc")]             // qu + y: không đổi
    [InlineData("Phường Sài Gòn", "Phường Sài Gòn")]
    public void Old_style_tone_marks_become_modern_style(string input, string expected)
    {
        Assert.Equal(expected, VietnameseText.ModernToneMarks(input));
    }
}

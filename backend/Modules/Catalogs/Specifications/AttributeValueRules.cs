using System.Globalization;

// Giá trị thông số theo kiểu của Attribute (s15e): một nơi cho thuộc tính sản phẩm (ProductAttributeService) và
// thông số variant (ProductVariantSpecificationService). Thuần, không I/O.
public static class AttributeValueRules
{
    public sealed record AttributeValue(string? ValueString, decimal? ValueDecimal, bool? ValueBool, int? ValueInt);

    // Phải có giá trị ở đúng ô của kiểu; chỉ giữ ô đó (ô thừa bỏ đi), chuỗi được trim
    public static AttributeValue Normalize(
        AttributeDataType dataType,
        string? valueString,
        decimal? valueDecimal,
        bool? valueBool,
        int? valueInt)
    {
        return dataType switch
        {
            AttributeDataType.String => string.IsNullOrWhiteSpace(valueString)
                ? throw new BadRequestException("Thông số kiểu chuỗi cần ValueString.")
                : new AttributeValue(valueString.Trim(), null, null, null),

            AttributeDataType.Decimal => valueDecimal is { } d
                ? new AttributeValue(null, d, null, null)
                : throw new BadRequestException("Thông số kiểu số thập phân cần ValueDecimal."),

            AttributeDataType.Integer => valueInt is { } i
                ? new AttributeValue(null, null, null, i)
                : throw new BadRequestException("Thông số kiểu số nguyên cần ValueInt."),

            AttributeDataType.Boolean => valueBool is { } b
                ? new AttributeValue(null, null, b, null)
                : throw new BadRequestException("Thông số kiểu đúng/sai cần ValueBool."),

            _ => throw new BadRequestException("Kiểu dữ liệu thông số không được hỗ trợ.")
        };
    }

    // Chuỗi hiển thị cho khách: "6.1 inch", "4000 mAh", "Có" — số bỏ số 0 thừa, đơn vị nếu có
    public static string Display(
        AttributeDataType dataType,
        string? unit,
        string? valueString,
        decimal? valueDecimal,
        bool? valueBool,
        int? valueInt)
    {
        var value = dataType switch
        {
            AttributeDataType.String => valueString ?? "",
            AttributeDataType.Decimal => valueDecimal?.ToString("G29", CultureInfo.InvariantCulture) ?? "",
            AttributeDataType.Integer => valueInt?.ToString(CultureInfo.InvariantCulture) ?? "",
            AttributeDataType.Boolean => valueBool switch { true => "Có", false => "Không", null => "" },
            _ => ""
        };

        return dataType != AttributeDataType.Boolean && !string.IsNullOrWhiteSpace(unit) && value.Length > 0
            ? $"{value} {unit}"
            : value;
    }
}

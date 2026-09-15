public class ProductVariantSpecificationResponseDto
{
    public int ProductVariantAttributeId { get; set; }

    public int ProductVariantId { get; set; }

    public int AttributeId { get; set; }

    public string AttributeName { get; set; } = null!;

    public string? Unit { get; set; }

    public AttributeDataType DataType { get; set; }

    public string? ValueString { get; set; }

    public decimal? ValueDecimal { get; set; }

    public bool? ValueBool { get; set; }

    public int? ValueInt { get; set; }
}
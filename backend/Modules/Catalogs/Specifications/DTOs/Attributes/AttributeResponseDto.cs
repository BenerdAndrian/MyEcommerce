public class AttributeResponseDto
{
    public int AttributeId { get; set; }
    public string Name { get; set; } = null!;
    public string? Unit { get; set; }
    public AttributeDataType DataType { get; set; }
}
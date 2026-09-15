public class CreateAttributeDto
{
    public string Name{set;get;} = null!;
    public string? Unit{set;get;} 
    public AttributeDataType DataType{set;get;}
}
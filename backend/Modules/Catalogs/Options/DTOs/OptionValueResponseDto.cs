public class OptionValueResponseDto
{
    public int OptionValueID { get; set; }

    public int ProductOptionID { get; set; }
    
    public string ProductOptionName{set;get;} = null!;
    public string Value { get; set; } = null!;

    public int SortOrder { get; set; }
}
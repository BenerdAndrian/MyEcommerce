public class ProductOptionResponseDto
{
    public int ProductOptionID { get; set; }

    public int ProductID { get; set; }

    public string Name { get; set; } = null!;

    public int SortOrder { get; set; }

    // Giá trị của option theo thứ tự hiển thị (s15e O1)
    public List<OptionValueResponseDto> Values { get; set; } = new();
}
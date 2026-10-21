public class ProductOptionResponseDto
{
    public int ProductOptionID { get; set; }

    public int ProductID { get; set; }

    public string Name { get; set; } = null!;

    public int SortOrder { get; set; }

    // O2: mẫu đã sao chép (null = option tự gõ)
    public int? TemplateId { get; set; }

    // Giá trị của option theo thứ tự hiển thị (s15e O1)
    public List<OptionValueResponseDto> Values { get; set; } = new();
}
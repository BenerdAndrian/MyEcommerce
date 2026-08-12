public class ProvinceSeedDto
{
    public string Code { get; set; } = null!;
    public string FullName { get; set; } = null!;

    public List<WardSeedDto> Wards { get; set; } = [];
}

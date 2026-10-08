public class ProvinceSeedDto
{
    public string FullName { get; set; } = null!;

    public List<WardSeedDto> Wards { get; set; } = [];
}

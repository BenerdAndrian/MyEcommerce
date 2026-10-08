using System.Text.Json.Serialization;

public class NameSeederDto
{
    [JsonPropertyName("name")]
    public CountrySeederDto Name { get; set; } = null!;
}

public class CountrySeederDto
{
    [JsonPropertyName("common")]
    public string CountryName { get; set; } = null!;
}
namespace Infrastructure.Geocoding.Mapbox;

public sealed class MapboxOptions
{
    public const string SectionName = "Mapbox";

    public string BaseUrl { get; set; } = "https://api.mapbox.com/";
    public string AccessToken { get; set; } = null!;
    public bool Permanent { get; set; } = true;
    public int Limit { get; set; } = 1;
    public bool Autocomplete { get; set; } = false;
     public int MonthlyRequestLimit { get; set; } = 5000;
    public int PreviewExpirationMinutes { get; set; } = 10;
}

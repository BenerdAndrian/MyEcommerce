public class GeocodingOptions
{
    // Mapbox là provider duy nhất hiện có. Trước s12 không có giá trị mặc định và không cấu hình ở đâu →
    // preview địa chỉ 500 ("Geocoding provider '' not found") → không tạo được địa chỉ, không checkout được.
    public string DefaultProvider { get; set; } = GeocodingProviderCodes.Mapbox;
    public int PreviewExpirationMinutes { get; set; } = 10;
}
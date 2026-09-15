namespace Infrastructure.Geocoding.Mapbox;

public class MapboxOptions
{
    public const string SectionName = "Mapbox";

    public string BaseUrl { get; set; } =
        "https://api.mapbox.com/";

    public string AccessToken { get; set; } = null!;

    /// <summary>
    /// true nếu kết quả geocoding được lưu vào database.
    /// </summary>
    public bool Permanent { get; set; } = true;

    /// <summary>
    /// Số request tối đa mà application cho phép
    /// trong một billing period.
    /// </summary>
    public int MonthlyRequestLimit { get; set; } = 5000;

    /// <summary>
    /// Số kết quả tối đa lấy từ Mapbox.
    /// Với việc geocode địa chỉ lưu DB, thường chỉ cần 1.
    /// </summary>
    public int Limit { get; set; } = 1;

    /// <summary>
    /// Không dùng autocomplete khi geocode địa chỉ hoàn chỉnh.
    /// </summary>
    public bool Autocomplete { get; set; } = false;
}
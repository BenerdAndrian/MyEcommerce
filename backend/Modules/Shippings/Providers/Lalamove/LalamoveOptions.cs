// Section "Lalamove" (giao nhanh nội thành theo tài xế, API v3 https://developers.lalamove.com, đọc 2026-11-09).
// ApiKey (pk_test_ / pk_prod_) và ApiSecret (sk_test_ / sk_prod_) là secret: user-secrets / secret manager, không commit, không log.
public class LalamoveOptions
{
    public const string SectionName = "Lalamove";

    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;

    // Sandbox mặc định. Production: https://rest.lalamove.com (khóa production chỉ cấp sau khi nạp ví)
    public string BaseUrl { get; set; } = "https://rest.sandbox.lalamove.com";

    // Header "Market" (mã quốc gia) và ngôn ngữ địa chỉ trong báo giá
    public string Market { get; set; } = "VN";
    public string Language { get; set; } = "vi_VN";

    public int TimeoutSeconds { get; set; } = 20;

    // Danh mục thành phố / loại xe (GET /v3/cities) đổi chậm: cache theo giờ
    public int CitiesCacheHours { get; set; } = 6;

    // Bật ảnh xác nhận giao (POD): trạng thái giao thất bại ở điểm nhận chỉ có khi bật
    public bool ProofOfDelivery { get; set; } = true;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) &&
        !string.IsNullOrWhiteSpace(ApiSecret) &&
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out _);
}

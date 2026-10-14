// Section "GHN" (Giao Hàng Nhanh). Token/ShopId/WebhookToken là secret: user-secrets / secret manager,
// không commit, không log. Endpoint/field theo tài liệu chính thức https://developer.ghn.vn (đọc
// 2026-10-14): Preview Order, Create Order, Order Info (by client code), Cancel, Print, webhook.
public class GhnOptions
{
    public const string SectionName = "GHN";

    // Header "Token"
    public string TokenApi { get; set; } = string.Empty;

    // Header "ShopId" mặc định (kho không có WarehouseShippingProvider.ExternalShopId)
    public string ShopId { get; set; } = string.Empty;

    // Staging mặc định. Production: https://online-gateway.ghn.vn/shiip/public-api/
    public string BaseUrl { get; set; } = "https://dev-online-gateway.ghn.vn/shiip/public-api/";

    public int TimeoutSeconds { get; set; } = 20;

    // Ghi chú giao hàng bắt buộc (KHONGCHOXEMHANG / CHOXEMHANGKHONGTHU / CHOTHUHANG). Chính sách
    // vận hành, đổi qua cấu hình.
    public string RequiredNote { get; set; } = "CHOXEMHANGKHONGTHU";

    // GHN: service_type_id 2 khi tổng khối lượng < 20 kg, 5 khi >= 20 kg (tài liệu Calculate Fee).
    public int HeavyServiceThresholdGrams { get; set; } = 20_000;

    // Webhook: GHN không ký payload; ta cấu hình custom header bí mật ở Developer Portal.
    public string WebhookHeaderName { get; set; } = "X-Webhook-Token";
    public string WebhookToken { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(TokenApi) &&
        !string.IsNullOrWhiteSpace(ShopId) &&
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out _);
}

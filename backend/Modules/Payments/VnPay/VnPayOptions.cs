// Cấu hình VNPay (sandbox). TmnCode/HashSecret lấy từ configuration/user-secrets
// (section "VnPay"), không commit vào repo.
public class VnPayOptions
{
    public const string SectionName = "VnPay";

    public string TmnCode { get; set; } = string.Empty;

    public string HashSecret { get; set; } = string.Empty;

    public string BaseUrl { get; set; } =
        "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";

    // URL frontend nhận redirect sau khi thanh toán (chỉ để hiển thị, không xác nhận thanh toán)
    public string ReturnUrl { get; set; } = string.Empty;

    public string Version { get; set; } = "2.1.0";

    public int ExpireMinutes { get; set; } = 15;

    // Hạn mức một giao dịch của cổng (tài liệu VNPay: tối thiểu 5.000 VND, dưới 1 tỷ). Live 2026-11-01: 1.500 VND bị trang
    // thanh toán từ chối "Số tiền giao dịch không hợp lệ" → kiểm trước khi tạo link
    public decimal MinAmount { get; set; } = 5_000m;
    public decimal MaxAmount { get; set; } = 999_999_999m;

    // API truy vấn/hoàn tiền (QueryDR) của merchant, mặc định sandbox
    public string ApiUrl { get; set; } =
        "https://sandbox.vnpayment.vn/merchant_webapi/api/transaction";

    public int ApiTimeoutSeconds { get; set; } = 15;

    // vnp_IpAddr của QueryDR = IP máy chủ gọi API
    public string ServerIpAddress { get; set; } = "127.0.0.1";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(TmnCode) &&
        !string.IsNullOrWhiteSpace(HashSecret) &&
        !string.IsNullOrWhiteSpace(ReturnUrl);
}

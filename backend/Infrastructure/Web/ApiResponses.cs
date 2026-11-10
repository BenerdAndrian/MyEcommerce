// Kết quả nhỏ dùng chung của API (thay cho object ẩn danh để OpenAPI mô tả được và frontend sinh kiểu).
// Tên JSON = camelCase của tên tham số (paymentUrl, message, expiresAt…), giống hợp đồng cũ.

// Link cổng thanh toán (VNPay) cho đơn / khoản thu sau bán
public sealed record PaymentUrlDto(string PaymentUrl);

// Thông báo văn bản cho người dùng (vd. "đã gửi mã OTP")
public sealed record MessageDto(string Message);

// Mã OTP vừa gửi hết hạn lúc nào
public sealed record OtpSentDto(DateTime ExpiresAt);

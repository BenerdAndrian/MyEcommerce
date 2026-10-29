using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

// s15v TD1 (design/refund-payouts.md, user duyệt 2026-10-29): chuyển tiền RA từ tài khoản của shop tới tài khoản ngân hàng của khách (chi hộ).
// Điểm mở rộng như IPaymentProvider / IShippingProvider: mỗi nhà cung cấp (payOS, AppotaPay, API ngân hàng…) một adapter. Chưa có nhà cung
// cấp thật (không tìm được sandbox VN tự đăng ký, §4) → chỉ có FakePayoutProvider cho Development. Không cấu hình → không chuyển tự động (fail closed).
public sealed record PayoutRequest(string RequestId, string BankName, string AccountNumber, string AccountName, decimal Amount, string Currency, string Description);

public interface IPayoutProvider
{
    // Mã lưu vào PaymentRefund.ProviderCode (≤ 20 ký tự)
    string Code { get; }
    bool IsConfigured { get; }
    // Tạo lệnh chuyển. RequestId duy nhất, lưu TRƯỚC khi gọi → gọi lại cùng mã không được tạo lệnh thứ hai (nhà cung cấp phải chống trùng theo mã)
    Task<ProviderRefundResult> CreateAsync(PayoutRequest request, CancellationToken ct = default);
    // Hỏi kết quả lệnh đã tạo (chỉ đọc)
    Task<ProviderRefundResult> GetAsync(string requestId, CancellationToken ct = default);
    // Số dư khả dụng của tài khoản chi; null = nhà cung cấp không có API số dư
    Task<decimal?> GetBalanceAsync(CancellationToken ct = default);
}

public sealed class PayoutOptions
{
    public const string SectionName = "Payouts";
    // "" = không chuyển tự động; "Fake" = nhà cung cấp giả (chỉ Development)
    public string? Provider { get; set; }
    public decimal FakeBalance { get; set; } = 5_000_000m;
}

// Nhà cung cấp đang dùng (một nhà cung cấp / shop ở phiên bản này)
public sealed class PayoutProviderSelector(IEnumerable<IPayoutProvider> providers)
{
    public IPayoutProvider? Default => providers.FirstOrDefault(x => x.IsConfigured);
    public IPayoutProvider? Find(string? code) => providers.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
}

// Development / test: mô phỏng đủ các kết quả để kiểm luồng mà không có tiền thật.
// Số tài khoản tận cùng "000" → từ chối (sai tài khoản); "999" → đang xử lý, hỏi lại thì xong; còn lại → thành công. Số dư giảm theo lệnh.
public sealed class FakePayoutProvider(IOptions<PayoutOptions> options) : IPayoutProvider
{
    public const string ProviderCode = "FAKEPAYOUT";
    private readonly ConcurrentDictionary<string, (ProviderRefundResult Result, decimal Amount)> _orders = new();
    private decimal _balance = options.Value.FakeBalance;
    private readonly object _gate = new();

    public string Code => ProviderCode;
    public bool IsConfigured => true;

    public Task<ProviderRefundResult> CreateAsync(PayoutRequest request, CancellationToken ct = default)
    {
        // Chống trùng theo mã: gọi lại cùng RequestId trả đúng lệnh cũ
        if (_orders.TryGetValue(request.RequestId, out var existing))
            return Task.FromResult(existing.Result);
        ProviderRefundResult result;
        lock (_gate)
        {
            if (request.AccountNumber.EndsWith("000", StringComparison.Ordinal))
                result = new ProviderRefundResult(ProviderRefundState.Rejected, "Số tài khoản không tồn tại");
            else if (_balance < request.Amount)
                result = new ProviderRefundResult(ProviderRefundState.Rejected, RefundPayoutRules.InsufficientBalanceReason);
            else
            {
                _balance -= request.Amount;
                result = request.AccountNumber.EndsWith("999", StringComparison.Ordinal)
                    ? new ProviderRefundResult(ProviderRefundState.Accepted, "Đang xử lý")
                    : new ProviderRefundResult(ProviderRefundState.Completed, "OK", $"FAKE-{request.RequestId[..8]}");
            }
        }
        _orders[request.RequestId] = (result, request.Amount);
        return Task.FromResult(result);
    }

    public Task<ProviderRefundResult> GetAsync(string requestId, CancellationToken ct = default)
    {
        if (!_orders.TryGetValue(requestId, out var order))
            return Task.FromResult(new ProviderRefundResult(ProviderRefundState.Unknown, "Không có lệnh"));
        if (order.Result.State == ProviderRefundState.Accepted)
            _orders[requestId] = (new ProviderRefundResult(ProviderRefundState.Completed, "OK", $"FAKE-{requestId[..8]}"), order.Amount);
        return Task.FromResult(_orders[requestId].Result);
    }

    public Task<decimal?> GetBalanceAsync(CancellationToken ct = default)
    {
        lock (_gate)
            return Task.FromResult<decimal?>(_balance);
    }

    // Test / dev: nạp thêm tiền vào tài khoản chi giả
    public void TopUp(decimal amount)
    {
        lock (_gate)
            _balance += amount;
    }
}

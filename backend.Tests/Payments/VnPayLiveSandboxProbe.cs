using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace backend.Tests.Payments;

// GỌI QueryDR CỦA VNPAY SANDBOX THẬT. Chỉ chạy khi VNPAY_LIVE_TEST=1. CHỈ ĐỌC (vnp_Command=querydr):
// không tạo thanh toán/hoàn tiền. Giao dịch hỏi lấy từ VNPAY_PROBE_TXNS="txnRef@createdAtUtc,..." (Id và
// CreatedAt của PaymentTransaction đã tạo link thanh toán sandbox). Secret đọc từ user-secrets của backend,
// không in ra; từ chối chạy nếu ApiUrl không phải sandbox.
public class VnPayLiveSandboxProbe(ITestOutputHelper output)
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";

    [Fact]
    public async Task Sandbox_querydr_answers_are_signed_and_parsed_by_the_client()
    {
        if (Environment.GetEnvironmentVariable("VNPAY_LIVE_TEST") != "1")
            return;

        var options = new ConfigurationBuilder().AddUserSecrets(BackendUserSecretsId).Build()
            .GetSection(VnPayOptions.SectionName).Get<VnPayOptions>() ?? new VnPayOptions();
        Assert.True(options.IsConfigured, "VnPay:TmnCode / VnPay:HashSecret missing in user-secrets");
        Assert.True(options.ApiUrl.StartsWith("https://sandbox.vnpayment.vn/", StringComparison.Ordinal),
            "Refusing to call a non-sandbox VNPay endpoint");

        var txns = (Environment.GetEnvironmentVariable("VNPAY_PROBE_TXNS") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split('@'))
            .Select(x => new PaymentTransaction
            {
                Id = int.Parse(x[0]),
                CreatedAt = DateTime.SpecifyKind(DateTime.Parse(x[1], System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc)
            })
            .ToList();
        Assert.NotEmpty(txns);

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(options.ApiTimeoutSeconds) };
        var client = new VnPayQueryClient(http, Options.Create(options), TimeProvider.System, NullLogger<VnPayQueryClient>.Instance);

        foreach (var txn in txns)
        {
            var response = await client.QueryAsync(txn);
            output.WriteLine(
                $"txn {txn.Id}: trusted={response.IsTrusted} reason={response.FailureReason ?? "-"} " +
                $"code={response.ResponseCode} status={response.TransactionStatus} type={response.TransactionType} " +
                $"amount={response.Amount} transactionNo={(response.TransactionNo.Length > 0 ? "present" : "-")}");
        }
    }
}

using backend.Tests.Fakes;
using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace backend.Tests.Payments;

// GỬI LỆNH HOÀN TIỀN THẬT TỚI VNPAY SANDBOX qua PaymentRefundService thật trên DB dev (SQL Server từ user-secrets).
// Chỉ chạy khi VNPAY_LIVE_REFUND=1 + VNPAY_REFUND_ID + VNPAY_REFUND_KEY + VNPAY_REFUND_AMOUNT khớp đúng nghĩa vụ trong DB.
// Chốt an toàn: chỉ sandbox; nghĩa vụ đã có ProviderRequestId (đã gửi) thì CHỈ đối soát QueryDR, không bao giờ gửi lại.
// Cần user duyệt từng lần chạy (giao dịch sandbox có side effect). Không in secret.
public class VnPayLiveRefundRun(ITestOutputHelper output)
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";

    [Fact]
    public async Task Sandbox_refund_for_one_approved_obligation()
    {
        if (Environment.GetEnvironmentVariable("VNPAY_LIVE_REFUND") != "1")
            return;

        var refundId = int.Parse(Environment.GetEnvironmentVariable("VNPAY_REFUND_ID")!);
        var expectedKey = Environment.GetEnvironmentVariable("VNPAY_REFUND_KEY")!;
        var expectedAmount = decimal.Parse(Environment.GetEnvironmentVariable("VNPAY_REFUND_AMOUNT")!, System.Globalization.CultureInfo.InvariantCulture);

        var configuration = new ConfigurationBuilder()
            .AddUserSecrets(BackendUserSecretsId)
            .Build();

        var vnPay = configuration.GetSection(VnPayOptions.SectionName).Get<VnPayOptions>() ?? new VnPayOptions();
        Assert.True(vnPay.IsConfigured, "VnPay not configured in user-secrets");
        Assert.True(vnPay.ApiUrl.StartsWith("https://sandbox.vnpayment.vn/", StringComparison.Ordinal), "Refusing non-sandbox VNPay");

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(new OutputLoggerProvider(output)).SetMinimumLevel(LogLevel.Information));
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddDbContext<StoreDbContext>((sp, o) => o.UseSqlServer(configuration.GetConnectionString("DefaultConnection")).AddInterceptors(sp.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddApplicationServices(configuration);
        // Không chạy worker nào; người thao tác = admin demo (Id 1)
        services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
        services.RemoveAll<ICurrentUserService>();
        services.AddSingleton<ICurrentUserService>(new TestCurrentUser { UserId = 1, Role = "Admin" });

        await using var provider = services.BuildServiceProvider();

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var row = await db.PaymentRefunds.AsNoTracking().SingleAsync(x => x.Id == refundId);
            Assert.Equal(expectedKey, row.IdempotencyKey);
            Assert.Equal(expectedAmount, row.Amount);
            output.WriteLine($"before: status={row.Status} request={(row.ProviderRequestId ?? "-")}");
        }

        PaymentRefundDto result;
        await using (var scope = provider.CreateAsyncScope())
        {
            var refunds = scope.ServiceProvider.GetRequiredService<IPaymentRefundService>();
            var current = (await refunds.GetAsync(null, 200)).Single(x => x.Id == refundId);

            if (current.ProviderRequestId != null)
            {
                // Đã gửi trước đó: chỉ hỏi kết quả, tuyệt đối không gửi lại
                result = await refunds.ReconcileWithProviderAsync(refundId);
            }
            else
            {
                if (current.Status == PaymentRefundStatus.Pending)
                    await refunds.ApproveAsync(refundId, "Duyệt hoàn tiền sandbox (B2, user approved)");

                result = await refunds.SubmitToProviderAsync(refundId);
            }
        }

        output.WriteLine(
            $"after: status={result.Status} provider={result.ProviderCode} request={result.ProviderRequestId} " +
            $"source={result.SourceTransactionId} reference={result.ProviderReference ?? "-"} last={result.LastProviderResult} " +
            $"failure={result.FailureReason ?? "-"} next={result.NextProviderCheckAt:O}");
    }

    private sealed class OutputLoggerProvider(ITestOutputHelper output) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new OutputLogger(output, categoryName);
        public void Dispose() { }
    }

    private sealed class OutputLogger(ITestOutputHelper output, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) =>
            logLevel >= LogLevel.Warning || category.Contains("Refund") || category.Contains("VnPay");
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel) || category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
                return;
            try { output.WriteLine($"[{logLevel}] {category}: {formatter(state, exception)} {exception?.GetType().Name}"); }
            catch (InvalidOperationException) { }
        }
    }
}

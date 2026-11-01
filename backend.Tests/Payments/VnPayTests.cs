using System.Globalization;
using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Payments;

public class VnPaySignatureTests
{
    private const string Secret = "TESTSECRET";

    [Fact]
    public void Signed_parameters_verify_and_tampering_fails()
    {
        var parameters = new Dictionary<string, string>
        {
            ["vnp_Amount"] = "1500000",
            ["vnp_OrderInfo"] = "Thanh toan don hang 12",
            ["vnp_TxnRef"] = "7",
            ["vnp_ResponseCode"] = "00",
            ["vnp_Empty"] = ""
        };

        var hash = VnPaySignature.Sign(VnPaySignature.BuildQuery(parameters), Secret);
        var received = parameters.Append(new(VnPaySignature.SecureHashKey, hash.ToUpperInvariant())).ToList();

        Assert.True(VnPaySignature.Verify(received, Secret));

        var tampered = received.Select(x => x.Key == "vnp_Amount" ? new KeyValuePair<string, string>(x.Key, "100") : x).ToList();
        Assert.False(VnPaySignature.Verify(tampered, Secret));
        Assert.False(VnPaySignature.Verify(received, "OTHER"));
        Assert.False(VnPaySignature.Verify(parameters, Secret));
    }

    [Fact]
    public void Query_is_sorted_ordinally_url_encoded_and_skips_empty_values()
    {
        var query = VnPaySignature.BuildQuery(new Dictionary<string, string>
        {
            ["vnp_b"] = "x y",
            ["vnp_A"] = "1",
            ["vnp_a"] = "",
            ["vnp_c"] = "a&b=c"
        });

        Assert.Equal("vnp_A=1&vnp_b=x+y&vnp_c=a%26b%3Dc", query);
    }

    [Fact]
    public void Non_vnp_parameters_and_hash_type_are_not_signed()
    {
        var parameters = new Dictionary<string, string> { ["vnp_TxnRef"] = "1", ["vnp_Amount"] = "100" };
        var hash = VnPaySignature.Sign(VnPaySignature.BuildQuery(parameters), Secret);

        var received = parameters
            .Append(new("vnp_SecureHashType", "HmacSHA512"))
            .Append(new("utm_source", "x"))
            .Append(new(VnPaySignature.SecureHashKey, hash))
            .ToList();

        Assert.True(VnPaySignature.Verify(received, Secret));
    }
}

// Integration (SQLite): IPN là nguồn duy nhất xác nhận thanh toán
public class VnPayIpnTests : IDisposable
{
    private const string Secret = "IPNSECRET";
    private readonly SqliteTestDb _db = new();

    public void Dispose() => _db.Dispose();

    private sealed class FakeCurrentUser : ICurrentUserService
    {
        public int UserId => 3;
        public string Role => "Customer";
        public IReadOnlyCollection<string> Roles => ["Customer"];
        public bool IsInRole(string role) => role == "Customer";
    }

    // Hạn mức một giao dịch của VNPay (live 2026-11-01: 1.500 VND bị cổng từ chối) → báo lỗi trước khi tạo link
    [Theory]
    [InlineData(1_500, false)]
    [InlineData(5_000, true)]
    [InlineData(1_000_000_000, false)]
    [InlineData(5_000.5, false)]
    public void Amount_must_be_within_the_gateway_limits(double amount, bool valid)
    {
        var provider = new VnPayPaymentProvider(Options.Create(new VnPayOptions { TmnCode = "TMN", HashSecret = Secret }),
            new UnusedQueryClient(), NullLogger<VnPayPaymentProvider>.Instance);
        Assert.Equal(valid, provider.ValidateAmount((decimal)amount, "VND") == null);
    }

    private VnPayService CreateService(ef.StoreDbContext context)
    {
        var options = Options.Create(new VnPayOptions { TmnCode = "TMN", HashSecret = Secret, ReturnUrl = "https://shop/return" });
        var provider = new VnPayPaymentProvider(options, new UnusedQueryClient(), NullLogger<VnPayPaymentProvider>.Instance);

        var online = new OnlinePaymentService(
            new PaymentProviderRegistry([provider]),
            new PaymentRepository(context),
            new PaymentMethodRepository(context),
            new PaymentTransactionRepository(context),
            new OrderRepository(context),
            new UnitOfWork(context),
            new FakeCurrentUser(),
            NullLogger<OnlinePaymentService>.Instance,
            new PaymentRefundService(
                new BaseRepository<PaymentRefund>(context),
                new BaseRepository<PaymentRefundEvent>(context),
                new PaymentRepository(context),
                new PaymentTransactionRepository(context),
                new OrderRepository(context),
                new FakeCurrentUser(),
                new UnitOfWork(context),
                TimeProvider.System,
                new PaymentProviderRegistry([provider]),
                new PaymentMethodRepository(context),
                Options.Create(new UnpaidOrderOptions()),
                NullLogger<PaymentRefundService>.Instance,
                new DomainEventOutbox(context)),
            Options.Create(new UnpaidOrderOptions()));

        return new VnPayService(online);
    }

    // IPN không gọi QueryDR
    private sealed class UnusedQueryClient : IVnPayQueryClient
    {
        public Task<VnPayQueryDrResponse> QueryAsync(PaymentTransaction transaction, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("QueryDR không được gọi trong test IPN.");

        public Task<VnPayRefundResponse> RefundAsync(VnPayRefundCommand command, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Refund không được gọi trong test IPN.");
    }

    private async Task<(int OrderId, int PaymentId, int TxnRef)> SeedAsync(decimal amount, decimal? transactionAmount = null)
    {
        using var context = _db.CreateContext();
        var order = new Order
        {
            UserID = 3,
            ReceiverName = "A",
            ReceiverPhone = "1",
            ShippingAddress = "x",
            ShippingAddressDetail = "x",
            ShippingCountryId = 243,
            ShippingMethodId = 1,
            TotalAmount = amount,
            OrderFulfillmentStatus = OrderFulfillmentStatus.PendingConfirmation,
            PaymentStatus = PaymentStatus.Pending
        };
        context.Add(order);
        await context.SaveChangesAsync();

        var payment = new Payment { OrderId = order.Id, PaymentMethodId = 2, Amount = amount, PaymentStatus = PaymentStatus.Pending };
        context.Add(payment);
        await context.SaveChangesAsync();

        var transaction = new PaymentTransaction
        {
            PaymentId = payment.Id,
            Amount = transactionAmount ?? amount,
            PaymentStatus = PaymentStatus.Pending
        };
        context.Add(transaction);
        await context.SaveChangesAsync();

        return (order.Id, payment.Id, transaction.Id);
    }

    private static List<KeyValuePair<string, string>> Ipn(int txnRef, decimal amount, string responseCode = "00", string? secret = null)
    {
        var parameters = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "TMN",
            ["vnp_TxnRef"] = txnRef.ToString(CultureInfo.InvariantCulture),
            ["vnp_Amount"] = ((long)(amount * 100)).ToString(CultureInfo.InvariantCulture),
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_TransactionStatus"] = responseCode,
            ["vnp_TransactionNo"] = "1400" + txnRef
        };

        var hash = VnPaySignature.Sign(VnPaySignature.BuildQuery(parameters), secret ?? Secret);
        return parameters.Append(new(VnPaySignature.SecureHashKey, hash)).ToList();
    }

    private async Task<string> SendAsync(List<KeyValuePair<string, string>> query)
    {
        using var context = _db.CreateContext();
        return (await CreateService(context).HandleIpnAsync(query)).RspCode;
    }

    private async Task<(PaymentStatus Order, PaymentStatus Payment, PaymentStatus Transaction)> StatusAsync((int OrderId, int PaymentId, int TxnRef) ids)
    {
        using var context = _db.CreateContext();
        return (
            (await context.Orders.AsNoTracking().SingleAsync(x => x.Id == ids.OrderId)).PaymentStatus,
            (await context.Payments.AsNoTracking().SingleAsync(x => x.Id == ids.PaymentId)).PaymentStatus,
            (await context.PaymentTransaction.AsNoTracking().SingleAsync(x => x.Id == ids.TxnRef)).PaymentStatus);
    }

    [Fact]
    public async Task Valid_success_ipn_marks_payment_and_order_paid_once()
    {
        var ids = await SeedAsync(150_000m);

        Assert.Equal("00", await SendAsync(Ipn(ids.TxnRef, 150_000m)));
        Assert.Equal((PaymentStatus.Paid, PaymentStatus.Paid, PaymentStatus.Paid), await StatusAsync(ids));

        // Duplicate notification
        Assert.Equal("02", await SendAsync(Ipn(ids.TxnRef, 150_000m)));
    }

    [Fact]
    public async Task Forged_or_wrong_ipn_never_marks_paid()
    {
        var ids = await SeedAsync(150_000m);

        Assert.Equal("97", await SendAsync(Ipn(ids.TxnRef, 150_000m, secret: "ATTACKER")));
        Assert.Equal("04", await SendAsync(Ipn(ids.TxnRef, 1_000m)));
        Assert.Equal("01", await SendAsync(Ipn(9999, 150_000m)));

        Assert.Equal((PaymentStatus.Pending, PaymentStatus.Pending, PaymentStatus.Pending), await StatusAsync(ids));
    }

    [Fact]
    public async Task Failed_payment_keeps_order_unpaid_and_allows_retry()
    {
        var ids = await SeedAsync(150_000m);

        Assert.Equal("00", await SendAsync(Ipn(ids.TxnRef, 150_000m, responseCode: "24")));
        Assert.Equal((PaymentStatus.Pending, PaymentStatus.Pending, PaymentStatus.Failed), await StatusAsync(ids));

        // Same failure re-sent
        Assert.Equal("02", await SendAsync(Ipn(ids.TxnRef, 150_000m, responseCode: "24")));
    }

    [Fact]
    public async Task Late_success_after_failure_with_current_amount_is_accepted()
    {
        var ids = await SeedAsync(150_000m);

        await SendAsync(Ipn(ids.TxnRef, 150_000m, responseCode: "24"));
        Assert.Equal("00", await SendAsync(Ipn(ids.TxnRef, 150_000m)));

        Assert.Equal((PaymentStatus.Paid, PaymentStatus.Paid, PaymentStatus.Paid), await StatusAsync(ids));
    }

    [Fact]
    public async Task Payment_of_a_superseded_amount_is_recorded_but_does_not_pay_the_order()
    {
        // URL created for 150 000, then the order total changed to 180 000
        var ids = await SeedAsync(180_000m, transactionAmount: 150_000m);

        Assert.Equal("00", await SendAsync(Ipn(ids.TxnRef, 150_000m)));

        Assert.Equal((PaymentStatus.Pending, PaymentStatus.Pending, PaymentStatus.Paid), await StatusAsync(ids));
    }
}

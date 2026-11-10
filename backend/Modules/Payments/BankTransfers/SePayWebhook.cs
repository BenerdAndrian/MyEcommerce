using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;

// P2 (user chọn SePay 2026-10-27, design/pos.md §10): SePay báo biến động số dư tài khoản ngân hàng qua webhook.
// Bước 1 (này): nhận + xác thực + lưu từng giao dịch đúng một lần (khóa = id giao dịch SePay) để đối soát; Admin xem
// danh sách. Bước 2: khớp mã thanh toán trong nội dung chuyển khoản với đơn chuyển khoản tại quầy đang chờ → Paid.
// Tài liệu SePay (developer.sepay.vn): POST JSON; trả 200/201 + {"success": true} trong 30 s, ngược lại SePay gửi lại.
public class SePayOptions
{
    public const string SectionName = "SePay";

    // "ApiKey": header Authorization: Apikey <key> | "Hmac": X-SePay-Signature = sha256=<hex HMAC(secret, "{ts}.{raw body}")>
    public string WebhookAuth { get; set; } = "ApiKey";
    public string? WebhookApiKey { get; set; }
    public string? WebhookSecret { get; set; }
    // Lệch giờ tối đa của X-SePay-Timestamp (tài liệu: 300 s)
    public int HmacToleranceSeconds { get; set; } = 300;

    // P2 bước 2: mã thanh toán trong nội dung chuyển khoản = tiền tố + 8 chữ số (cấu hình cùng "cấu trúc mã thanh toán" ở SePay)
    public string PaymentCodePrefix { get; set; } = "POS";
    // Tài khoản nhận tiền hiện trên QR tại quầy
    public string? BankCode { get; set; }
    public string? BankAccountNumber { get; set; }
    public string? BankAccountName { get; set; }
    // QR ảnh: {bank} {account} {name} {amount} {code} được thay (mặc định dạng qr.sepay.vn — kiểm lại với tài liệu SePay)
    public string QrImageUrlTemplate { get; set; } = "https://qr.sepay.vn/img?acc={account}&bank={bank}&amount={amount}&des={code}";

    // Đối soát chủ động (BankTransferReconcile.cs): API token của SePay (khác khóa webhook; user-secrets) + địa chỉ User API
    public string? ApiToken { get; set; }
    // API v2: production https://userapi.sepay.vn/v2, sandbox https://userapi-sandbox.sepay.vn/v2 (Development đặt sandbox trong appsettings)
    public string ApiBaseUrl { get; set; } = "https://userapi.sepay.vn/v2";

    // Có tài khoản nhận để khách chuyển tới (QR / số tài khoản tại quầy)
    public bool HasReceivingAccount => !string.IsNullOrWhiteSpace(BankCode) && !string.IsNullOrWhiteSpace(BankAccountNumber);

    public bool IsConfigured => WebhookAuth.Equals("Hmac", StringComparison.OrdinalIgnoreCase)
        ? !string.IsNullOrWhiteSpace(WebhookSecret)
        : !string.IsNullOrWhiteSpace(WebhookApiKey);
}

public enum BankTransferStatus
{
    // Đã nhận, chưa khớp đơn nào (bước 2 sẽ khớp)
    Received = 0,
    Matched = 1,
    // Tiền ra (transferType "out") / không liên quan bán hàng
    Ignored = 2
}

// Một giao dịch ngân hàng SePay báo về (lưu nguyên văn để đối soát)
public class BankTransferNotification : Entity
{
    public string Provider { get; set; } = "SEPAY";
    public long ProviderTransactionId { get; set; }
    public string? Gateway { get; set; }
    public string? AccountNumber { get; set; }
    public string? SubAccount { get; set; }
    // "in" / "out"
    public string TransferType { get; set; } = "in";
    public decimal Amount { get; set; }
    public string? Content { get; set; }
    // Mã thanh toán SePay tách từ nội dung theo tiền tố cấu hình (null = không có)
    public string? Code { get; set; }
    public string? ReferenceCode { get; set; }
    public string? TransactionDate { get; set; }
    public BankTransferStatus Status { get; set; }
    public int? MatchedOrderId { get; set; }
    public string RawJson { get; set; } = null!;
    public DateTime ReceivedAt { get; set; }
}

public class BankTransferNotificationConfiguration : IEntityTypeConfiguration<BankTransferNotification>
{
    public void Configure(EntityTypeBuilder<BankTransferNotification> builder)
    {
        builder.ToTable("BankTransferNotifications");
        builder.Property(x => x.Provider).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Gateway).HasMaxLength(100);
        builder.Property(x => x.AccountNumber).HasMaxLength(50);
        builder.Property(x => x.SubAccount).HasMaxLength(50);
        builder.Property(x => x.TransferType).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Content).HasMaxLength(1000);
        builder.Property(x => x.Code).HasMaxLength(100);
        builder.Property(x => x.ReferenceCode).HasMaxLength(100);
        builder.Property(x => x.TransactionDate).HasMaxLength(30);
        // ⚙️ SePay gửi lại (retry / replay tay / nhiều webhook cùng endpoint): unique (nhà cung cấp, id giao dịch) → ghi một lần
        builder.HasIndex(x => new { x.Provider, x.ProviderTransactionId }).IsUnique();
        builder.HasIndex(x => new { x.Status, x.Code });
    }
}

public sealed class SePayWebhookPayload
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("gateway")] public string? Gateway { get; set; }
    [JsonPropertyName("transactionDate")] public string? TransactionDate { get; set; }
    [JsonPropertyName("accountNumber")] public string? AccountNumber { get; set; }
    [JsonPropertyName("subAccount")] public string? SubAccount { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("content")] public string? Content { get; set; }
    [JsonPropertyName("transferType")] public string? TransferType { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("transferAmount")] public decimal TransferAmount { get; set; }
    [JsonPropertyName("accumulated")] public decimal Accumulated { get; set; }
    [JsonPropertyName("referenceCode")] public string? ReferenceCode { get; set; }
}

// Luật thuần: xác thực webhook SePay (một chỗ, unit test được)
public static class SePayWebhookRules
{
    public static bool ApiKeyMatches(string? authorizationHeader, string expectedKey)
    {
        const string scheme = "Apikey ";
        if (authorizationHeader == null || !authorizationHeader.StartsWith(scheme, StringComparison.Ordinal))
            return false;
        return FixedEquals(authorizationHeader[scheme.Length..], expectedKey);
    }

    // sha256=<hex HMAC-SHA256(secret, "{timestamp}.{raw body}")>, timestamp lệch ≤ tolerance (chống phát lại)
    public static bool SignatureMatches(string? signatureHeader, string? timestampHeader, byte[] rawBody, string secret, DateTime now, int toleranceSeconds)
    {
        if (signatureHeader == null || !long.TryParse(timestampHeader, out var timestamp))
            return false;
        if (Math.Abs(new DateTimeOffset(now).ToUnixTimeSeconds() - timestamp) > toleranceSeconds)
            return false;
        var signed = Encoding.UTF8.GetBytes(timestamp + ".").Concat(rawBody).ToArray();
        var expected = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed)).ToLowerInvariant();
        return FixedEquals(signatureHeader.Trim().ToLowerInvariant(), expected);
    }

    private static bool FixedEquals(string actual, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(expected));
}

// Có tiền vào tài khoản ngân hàng (ghi cùng transaction với bản ghi): module khác (POS) khớp mã thanh toán của mình
public sealed record BankTransferReceived(string Provider, long ProviderTransactionId) : DomainEvent;

public interface IBankTransferNotificationService
{
    Task<BankTransferNotification?> FindAsync(string provider, long providerTransactionId, CancellationToken ct = default);
    // Giao dịch đã khớp một đơn (một lần): false = đã khớp trước đó
    Task<bool> MarkMatchedAsync(int notificationId, int orderId, CancellationToken ct = default);
    // Chuyển khoản tay tại quầy: giao dịch tiền vào chưa khớp đơn nào, đúng số tiền, mã tham chiếu / nội dung khớp mã thu ngân nhập (≤ 3 ngày) → id
    Task<int?> FindForManualReferenceAsync(string reference, decimal amount, CancellationToken ct = default);
    // false = đã nhận trước đó (gửi lại / cùng giao dịch đã có từ nguồn khác). provider: "SEPAY" (webhook) hoặc nguồn đối soát
    Task<bool> RecordAsync(SePayWebhookPayload payload, string rawJson, CancellationToken ct = default, string provider = "SEPAY");
    Task<List<BankTransferNotification>> GetAsync(BankTransferStatus? status, int take, CancellationToken ct = default);
}

public class BankTransferNotificationService(StoreDbContext db, IDomainEventOutbox outbox, TimeProvider timeProvider) : IBankTransferNotificationService
{
    public Task<BankTransferNotification?> FindAsync(string provider, long providerTransactionId, CancellationToken ct = default) =>
        db.Set<BankTransferNotification>().AsNoTracking().FirstOrDefaultAsync(x => x.Provider == provider && x.ProviderTransactionId == providerTransactionId, ct);

    // ⚙️ Có điều kiện: hai lần khớp song song → một bên thắng
    public async Task<bool> MarkMatchedAsync(int notificationId, int orderId, CancellationToken ct = default) =>
        await db.Set<BankTransferNotification>().Where(x => x.Id == notificationId && x.Status == BankTransferStatus.Received)
            .ExecuteUpdateAsync(x => x.SetProperty(n => n.Status, BankTransferStatus.Matched).SetProperty(n => n.MatchedOrderId, orderId), ct) == 1;

    public async Task<int?> FindForManualReferenceAsync(string reference, decimal amount, CancellationToken ct = default)
    {
        var since = timeProvider.GetUtcNow().UtcDateTime.AddDays(-3);
        var candidates = await db.Set<BankTransferNotification>().AsNoTracking()
            .Where(x => x.Status == BankTransferStatus.Received && x.TransferType == "in" && x.Amount == amount && x.ReceivedAt >= since)
            .OrderBy(x => x.Id).Select(x => new { x.Id, x.ReferenceCode, x.Content }).Take(200).ToListAsync(ct);
        return candidates.FirstOrDefault(x => SePayTransactionRules.ReferenceMatches(reference, x.ReferenceCode, x.Content))?.Id;
    }

    public async Task<bool> RecordAsync(SePayWebhookPayload payload, string rawJson, CancellationToken ct = default, string provider = "SEPAY")
    {
        if (await db.Set<BankTransferNotification>().AnyAsync(x => x.Provider == provider && x.ProviderTransactionId == payload.Id, ct))
            return false;
        var incoming = string.Equals(payload.TransferType, "in", StringComparison.OrdinalIgnoreCase);
        // ⚙️ Cùng một khoản tiền có thể tới từ webhook (id số) và từ API đối soát (id UUID): khóa tự nhiên mã tham chiếu ngân hàng + số tiền +
        // tài khoản + chiều → chỉ ghi một bản (không thể bị hai đơn cùng nhận)
        var reference = Cut(payload.ReferenceCode, 100);
        if (!string.IsNullOrWhiteSpace(reference) && await db.Set<BankTransferNotification>().AnyAsync(x => x.ReferenceCode == reference
                && x.Amount == payload.TransferAmount && x.AccountNumber == Cut(payload.AccountNumber, 50) && x.TransferType == (incoming ? "in" : "out"), ct))
            return false;
        db.Add(new BankTransferNotification
        {
            Provider = provider,
            ProviderTransactionId = payload.Id,
            Gateway = Cut(payload.Gateway, 100),
            AccountNumber = Cut(payload.AccountNumber, 50),
            SubAccount = Cut(payload.SubAccount, 50),
            TransferType = incoming ? "in" : "out",
            Amount = payload.TransferAmount,
            Content = Cut(payload.Content, 1000),
            Code = Cut(string.IsNullOrWhiteSpace(payload.Code) ? null : payload.Code.Trim(), 100),
            ReferenceCode = Cut(payload.ReferenceCode, 100),
            TransactionDate = Cut(payload.TransactionDate, 30),
            Status = incoming ? BankTransferStatus.Received : BankTransferStatus.Ignored,
            RawJson = rawJson,
            ReceivedAt = timeProvider.GetUtcNow().UtcDateTime
        });
        if (incoming)
            outbox.Add(new BankTransferReceived(provider, payload.Id));
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();   // gửi lại song song: bản trước đã ghi
            return false;
        }
    }

    public async Task<List<BankTransferNotification>> GetAsync(BankTransferStatus? status, int take, CancellationToken ct = default) =>
        await db.Set<BankTransferNotification>().AsNoTracking()
            .Where(x => status == null || x.Status == status)
            .OrderByDescending(x => x.Id).Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);

    private static string? Cut(string? value, int max) => value == null ? null : value.Length <= max ? value : value[..max];
}

// URL dán vào SePay (Tích hợp Webhook): https://<domain công khai>/api/webhooks/sepay
[ApiController]
public class SePayWebhookController(
    IBankTransferNotificationService notifications,
    IOptions<SePayOptions> options,
    TimeProvider timeProvider,
    ILogger<SePayWebhookController> logger) : ControllerBase
{
    private static readonly object Success = new { success = true };

    [AllowAnonymous]
    [HttpPost("api/webhooks/sepay")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        var config = options.Value;
        // Fail closed: chưa cấu hình khóa → không nhận (SePay sẽ gửi lại khi đã cấu hình)
        if (!config.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        // HMAC ký trên đúng byte thô của body → đọc body trước khi parse
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        var raw = buffer.ToArray();

        var authorized = config.WebhookAuth.Equals("Hmac", StringComparison.OrdinalIgnoreCase)
            ? SePayWebhookRules.SignatureMatches(Request.Headers["X-SePay-Signature"], Request.Headers["X-SePay-Timestamp"], raw,
                config.WebhookSecret!, timeProvider.GetUtcNow().UtcDateTime, config.HmacToleranceSeconds)
            : SePayWebhookRules.ApiKeyMatches(Request.Headers.Authorization, config.WebhookApiKey!);
        if (!authorized)
            return Unauthorized();

        SePayWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<SePayWebhookPayload>(raw);
        }
        catch (JsonException)
        {
            return BadRequest();
        }
        if (payload is not { Id: > 0 })
            return BadRequest();

        var recorded = await notifications.RecordAsync(payload, Encoding.UTF8.GetString(raw), ct);
        // Không log nội dung chuyển khoản (có thể có tên / SĐT khách)
        logger.LogInformation("SePay webhook: giao dịch {Id} {Type} {Amount} ({Result}).", payload.Id, payload.TransferType, payload.TransferAmount,
            recorded ? "mới" : "đã có");
        return Ok(Success);
    }
}

[ApiController]
[Authorize(Roles = "Admin")]
public class BankTransferNotificationsController(IBankTransferNotificationService notifications) : ControllerBase
{
    // Đối soát ngay (không chờ worker): hỏi các nguồn giao dịch đã cấu hình → { added } (chỉ đọc phía nhà cung cấp)
    [HttpPost("api/admin/bank-transfers/poll")]
    [ProducesResponseType<BankTransferPollDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Poll([FromServices] IBankTransferReconciler reconciler, CancellationToken ct) =>
        Ok(new BankTransferPollDto(await reconciler.PollAsync(ct)));

    [HttpGet("api/admin/bank-transfers")]
    [ProducesResponseType<List<BankTransferNotificationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] BankTransferStatus? status, [FromQuery] int take = 50, CancellationToken ct = default) =>
        Ok((await notifications.GetAsync(status, take, ct)).Select(x => new BankTransferNotificationDto(
            x.Id, x.Provider, x.ProviderTransactionId, x.Gateway, x.AccountNumber, x.TransferType, x.Amount, x.Content, x.Code,
            x.ReferenceCode, x.TransactionDate, x.Status, x.MatchedOrderId, x.ReceivedAt)).ToList());
}

// Số giao dịch mới vừa lấy về từ nguồn đối soát
public sealed record BankTransferPollDto(int Added);

// Giao dịch chuyển khoản nhận được (màn đối soát của Admin; không kèm RawJson)
public sealed record BankTransferNotificationDto(int Id, string Provider, long ProviderTransactionId, string? Gateway, string? AccountNumber,
    string TransferType, decimal Amount, string? Content, string? Code, string? ReferenceCode, string? TransactionDate,
    BankTransferStatus Status, int? MatchedOrderId, DateTime ReceivedAt);

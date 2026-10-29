using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;

// s15v T2/T3 (design/pos.md §8, design/store-fulfilment.md §10.3; user 2026-10-29): mã OTP gửi SĐT — đăng nhập bằng SĐT, khách xác nhận cho
// nhân viên đặt hộ. Mã 6 số chỉ lưu hash (kèm salt), hết hạn 5 phút, tối đa 5 lần thử, giới hạn gửi theo SĐT (60 giây / lần, 5 lần / giờ) để
// chống dò mã và chống spam tốn tiền SMS. Gửi qua điểm mở rộng IOtpSender: Log (Development) / eSMS (sandbox hoặc thật theo cấu hình).
public enum OtpPurpose
{
    Login = 0,
    // Khách đọc mã cho nhân viên cửa hàng: xác minh SĐT + đồng ý cho đặt hộ
    AssistedOrder = 1,
    // T4: tài khoản online (email) gắn SĐT của mình → quầy tra SĐT ra đúng tài khoản đó, đăng nhập được bằng SĐT
    LinkPhone = 2
}

public class PhoneOtp : Entity
{
    public string Phone { get; set; } = null!;
    public OtpPurpose Purpose { get; set; }
    public string CodeHash { get; set; } = null!;
    public string Salt { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTime? ConsumedAt { get; set; }
    // Gửi không thành công / bị thay bằng mã mới → hết hiệu lực
    public DateTime? InvalidatedAt { get; set; }
    public int? RequestedByUserId { get; set; }
    public string? ProviderMessageId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PhoneOtpConfiguration : IEntityTypeConfiguration<PhoneOtp>
{
    public void Configure(EntityTypeBuilder<PhoneOtp> builder)
    {
        builder.ToTable("PhoneOtps");
        builder.Property(x => x.Phone).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Salt).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ProviderMessageId).HasMaxLength(100);
        builder.HasIndex(x => new { x.Phone, x.Purpose, x.CreatedAt });
        // Giới hạn theo người yêu cầu (nhân viên gửi OTP đặt hộ)
        builder.HasIndex(x => new { x.RequestedByUserId, x.CreatedAt });
    }
}

public static class OtpRules
{
    public const int CodeLength = 6;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public const int MaxAttempts = 5;
    public static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(60);
    public const int MaxPerPhonePerHour = 5;
    // Một nhân viên gửi OTP đặt hộ tối đa / giờ (chống dùng quầy để spam SMS)
    public const int MaxPerRequesterPerHour = 30;

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    public static string NewSalt() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string Hash(string salt, string phone, OtpPurpose purpose, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}:{phone}:{(int)purpose}:{code.Trim()}")));

    public static bool Matches(PhoneOtp otp, string? code) =>
        !string.IsNullOrWhiteSpace(code) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(otp.Salt, otp.Phone, otp.Purpose, code)), Encoding.ASCII.GetBytes(otp.CodeHash));

    public static bool IsUsable(PhoneOtp otp, DateTime now) =>
        otp.ConsumedAt == null && otp.InvalidatedAt == null && otp.ExpiresAt > now && otp.Attempts < MaxAttempts;

    // Nội dung tin: không chứa dữ liệu cá nhân ngoài mã; mẫu phải trùng mẫu CSKH đã đăng ký với nhà cung cấp
    public static string Message(string template, string code) => template.Replace("{code}", code, StringComparison.Ordinal);
}

public sealed record OtpSendResult(bool Accepted, string? ProviderMessageId, string? Error);

public interface IOtpSender
{
    string Code { get; }
    Task<OtpSendResult> SendAsync(string phone, string message, string requestId, CancellationToken ct = default);
}

public sealed class OtpOptions
{
    public const string SectionName = "Otp";
    // "Log" (chỉ Development) | "ESms"; trống = không gửi được OTP (đăng nhập SĐT / đặt hộ báo chưa cấu hình)
    public string? Provider { get; set; }
    public string MessageTemplate { get; set; } = "{code} la ma xac thuc cua ban. Ma co hieu luc trong 5 phut. Khong chia se ma nay.";
}

// Development: ghi mã ra log (không gửi tin)
public sealed class LogOtpSender(ILogger<LogOtpSender> logger) : IOtpSender
{
    public string Code => "LOG";

    public Task<OtpSendResult> SendAsync(string phone, string message, string requestId, CancellationToken ct = default)
    {
        logger.LogInformation("[OTP-LOG] {Phone}: {Message}", phone, message);
        return Task.FromResult(new OtpSendResult(true, $"log-{requestId}", null));
    }
}

public sealed class ESmsOptions
{
    public const string SectionName = "ESms";
    public string BaseUrl { get; set; } = "https://rest.esms.vn/MainService.svc/json/";
    public string? ApiKey { get; set; }
    public string? SecretKey { get; set; }
    public string? Brandname { get; set; }
    // 2 = tin chăm sóc khách hàng / OTP qua brandname (theo tài liệu eSMS)
    public string SmsType { get; set; } = "2";
    // Mặc định sandbox: không gửi, không trừ tiền (eSMS "Sandbox" = "1"). Gửi thật phải tắt rõ ràng.
    public bool Sandbox { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 10;
}

// eSMS.vn — SendMultipleMessage_V4_post_json. RequestId = mã OTP nội bộ: eSMS chặn trùng 24 giờ (gửi lại cùng mã không tốn tin thứ hai).
public sealed class ESmsOtpSender(HttpClient http, IOptions<ESmsOptions> options, ILogger<ESmsOtpSender> logger) : IOtpSender
{
    public string Code => "ESMS";

    public async Task<OtpSendResult> SendAsync(string phone, string message, string requestId, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey) || string.IsNullOrWhiteSpace(o.SecretKey) || string.IsNullOrWhiteSpace(o.Brandname))
            return new OtpSendResult(false, null, "eSMS chưa cấu hình ApiKey / SecretKey / Brandname");
        try
        {
            // ⚠️ eSMS đọc đúng tên trường PascalCase (ApiKey, SecretKey…): không dùng mặc định web (camelCase) của PostAsJsonAsync
            var response = await http.PostAsJsonAsync("SendMultipleMessage_V4_post_json/", new ESmsRequest
            {
                ApiKey = o.ApiKey, SecretKey = o.SecretKey, Phone = phone, Content = message, Brandname = o.Brandname, SmsType = o.SmsType,
                IsUnicode = "0", Sandbox = o.Sandbox ? "1" : "0", RequestId = requestId
            }, ESmsJson, ct);
            var body = await response.Content.ReadFromJsonAsync<ESmsResponse>(ESmsJson, ct);
            if (response.IsSuccessStatusCode && body?.CodeResult == "100")
                return new OtpSendResult(true, body.SMSID, null);
            // Không ghi ApiKey / SecretKey / nội dung tin vào log
            logger.LogWarning("eSMS từ chối gửi OTP: HTTP {Status}, CodeResult {Code}, {Error}.", (int)response.StatusCode, body?.CodeResult, body?.ErrorMessage);
            return new OtpSendResult(false, null, $"eSMS {body?.CodeResult}: {body?.ErrorMessage}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Gọi eSMS gửi OTP lỗi.");
            return new OtpSendResult(false, null, "Không kết nối được nhà cung cấp SMS");
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions ESmsJson = new() { PropertyNamingPolicy = null, PropertyNameCaseInsensitive = true };

    private sealed class ESmsRequest
    {
        public string? ApiKey { get; set; }
        public string? SecretKey { get; set; }
        public string? Phone { get; set; }
        public string? Content { get; set; }
        public string? Brandname { get; set; }
        public string? SmsType { get; set; }
        public string? IsUnicode { get; set; }
        public string? Sandbox { get; set; }
        public string? RequestId { get; set; }
    }

    private sealed class ESmsResponse
    {
        public string? CodeResult { get; set; }
        [JsonPropertyName("SMSID")] public string? SMSID { get; set; }
        public string? ErrorMessage { get; set; }
    }
}

public interface IPhoneOtpService
{
    // Gửi mã mới (mã cũ cùng mục đích hết hiệu lực). Trả hạn dùng. 400 SĐT sai / chưa cấu hình gửi; 409 gửi quá nhanh / quá nhiều.
    Task<DateTime> SendAsync(string? phone, OtpPurpose purpose, int? requestedByUserId, CancellationToken ct = default);
    // true = đúng mã (đã dùng, không dùng lại được). Mỗi lần sai đếm vào mã đang hiệu lực.
    Task<bool> VerifyAsync(string? phone, OtpPurpose purpose, string? code, CancellationToken ct = default);
}

public sealed class PhoneOtpService(
    StoreDbContext db, IEnumerable<IOtpSender> senders, IOptions<OtpOptions> options, TimeProvider timeProvider) : IPhoneOtpService
{
    public async Task<DateTime> SendAsync(string? phone, OtpPurpose purpose, int? requestedByUserId, CancellationToken ct = default)
    {
        var normalized = PhoneNumberRules.Normalize(phone) ?? throw new BadRequestException("Số điện thoại không hợp lệ.");
        var sender = senders.FirstOrDefault() ?? throw new BadRequestException("Chưa cấu hình gửi mã OTP.");
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var hourAgo = now.AddHours(-1);
        var recent = await db.Set<PhoneOtp>().AsNoTracking()
            .Where(x => x.Phone == normalized && x.Purpose == purpose && x.CreatedAt >= hourAgo)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        if (recent.Count > 0 && now - recent.Max() < OtpRules.ResendInterval)
            throw new ConflictException("Vừa gửi mã, vui lòng đợi 1 phút rồi thử lại.");
        if (recent.Count >= OtpRules.MaxPerPhonePerHour)
            throw new ConflictException("Đã gửi quá nhiều mã cho số này, vui lòng thử lại sau.");
        if (requestedByUserId is { } requester &&
            await db.Set<PhoneOtp>().CountAsync(x => x.RequestedByUserId == requester && x.CreatedAt >= hourAgo, ct) >= OtpRules.MaxPerRequesterPerHour)
            throw new ConflictException("Bạn đã gửi quá nhiều mã trong giờ này.");

        // Mã mới thay mã cũ: mã cũ chưa dùng hết hiệu lực
        await db.Set<PhoneOtp>().Where(x => x.Phone == normalized && x.Purpose == purpose && x.ConsumedAt == null && x.InvalidatedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.InvalidatedAt, now), ct);
        var code = OtpRules.NewCode();
        var salt = OtpRules.NewSalt();
        var otp = new PhoneOtp
        {
            Phone = normalized, Purpose = purpose, Salt = salt, CodeHash = OtpRules.Hash(salt, normalized, purpose, code),
            ExpiresAt = now + OtpRules.Lifetime, RequestedByUserId = requestedByUserId, CreatedAt = now
        };
        db.Add(otp);
        await db.SaveChangesAsync(ct);

        var result = await sender.SendAsync(normalized, OtpRules.Message(options.Value.MessageTemplate, code), $"otp-{otp.Id}", ct);
        if (!result.Accepted)
        {
            otp.InvalidatedAt = now;
            await db.SaveChangesAsync(ct);
            throw new BadRequestException("Không gửi được mã OTP, vui lòng thử lại sau.");
        }
        otp.ProviderMessageId = result.ProviderMessageId;
        await db.SaveChangesAsync(ct);
        return otp.ExpiresAt;
    }

    public async Task<bool> VerifyAsync(string? phone, OtpPurpose purpose, string? code, CancellationToken ct = default)
    {
        var normalized = PhoneNumberRules.Normalize(phone);
        if (normalized == null)
            return false;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var otp = await db.Set<PhoneOtp>().AsNoTracking()
            .Where(x => x.Phone == normalized && x.Purpose == purpose && x.ConsumedAt == null && x.InvalidatedAt == null && x.ExpiresAt > now)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (otp == null || !OtpRules.IsUsable(otp, now))
            return false;
        // ⚙️ Đếm lần thử nguyên tử (còn dưới giới hạn) trước khi so mã → dò song song cũng không vượt MaxAttempts
        if (await db.Set<PhoneOtp>().Where(x => x.Id == otp.Id && x.Attempts < OtpRules.MaxAttempts)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Attempts, x => x.Attempts + 1), ct) == 0)
            return false;
        if (!OtpRules.Matches(otp, code))
            return false;
        // ⚙️ Dùng một lần: đánh dấu có điều kiện → hai request cùng mã chỉ một bên thành công
        return await db.Set<PhoneOtp>().Where(x => x.Id == otp.Id && x.ConsumedAt == null && x.InvalidatedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAt, now), ct) == 1;
    }
}

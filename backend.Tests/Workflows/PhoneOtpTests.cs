using System.Text.RegularExpressions;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace backend.Tests.Workflows;

// T2/T3 (design/store-fulfilment.md §10.3): OTP qua SĐT — mã chỉ lưu hash, hết hạn, giới hạn gửi / thử, dùng một lần; đăng nhập web bằng
// SĐT + OTP cho cả tài khoản tạo tại quầy (không mật khẩu), không lộ SĐT nào đã đăng ký.
public class PhoneOtpTests
{
    private const int CustomerId = 3;
    private const string Phone = "0909 111 222";
    private const string Normalized = "0909111222";

    private sealed class CapturingSender : IOtpSender
    {
        public List<(string Phone, string Message)> Sent { get; } = [];
        public bool Fail { get; set; }
        public string Code => "TEST";

        public Task<OtpSendResult> SendAsync(string phone, string message, string requestId, CancellationToken ct = default)
        {
            Sent.Add((phone, message));
            return Task.FromResult(Fail ? new OtpSendResult(false, null, "x") : new OtpSendResult(true, requestId, null));
        }

        public string LastCode => Regex.Match(Sent[^1].Message, @"\d{6}").Value;
    }

    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private static PhoneOtpService Service(ef.StoreDbContext db, CapturingSender sender, Clock clock) =>
        new(db, [sender], Options.Create(new OtpOptions()), clock);

    [Fact]
    public async Task Codes_are_hashed_rate_limited_single_use_and_expire()
    {
        await using var app = new AppHarness();
        await using var db = app.CreateDbContext();
        var sender = new CapturingSender();
        var clock = new Clock(DateTime.UtcNow);
        var otp = Service(db, sender, clock);

        await Assert.ThrowsAsync<BadRequestException>(() => otp.SendAsync("12", OtpPurpose.Login, null));
        await otp.SendAsync(Phone, OtpPurpose.Login, null);
        var code = sender.LastCode;
        Assert.Equal(Normalized, sender.Sent[^1].Phone);
        var row = await db.Set<PhoneOtp>().AsNoTracking().SingleAsync();
        Assert.DoesNotContain(code, row.CodeHash);
        // Gửi lại trong 60 giây → 409
        await Assert.ThrowsAsync<ConflictException>(() => otp.SendAsync(Phone, OtpPurpose.Login, null));

        // Sai mã đếm lần thử; đúng mã → dùng một lần
        Assert.False(await otp.VerifyAsync(Phone, OtpPurpose.Login, code == "000000" ? "111111" : "000000"));
        Assert.False(await otp.VerifyAsync(Phone, OtpPurpose.AssistedOrder, code));   // khác mục đích
        Assert.True(await otp.VerifyAsync(Phone, OtpPurpose.Login, code));
        Assert.False(await otp.VerifyAsync(Phone, OtpPurpose.Login, code));

        // Mã mới thay mã cũ; hết hạn → không dùng được
        clock.Now = clock.Now.AddMinutes(2);
        await otp.SendAsync(Phone, OtpPurpose.Login, null);
        var expiring = sender.LastCode;
        clock.Now = clock.Now.AddMinutes(6);
        Assert.False(await otp.VerifyAsync(Phone, OtpPurpose.Login, expiring));

        // 5 lần sai → khóa mã đó dù sau đó nhập đúng
        await otp.SendAsync(Phone, OtpPurpose.Login, null);
        var locked = sender.LastCode;
        var wrong = locked == "000000" ? "111111" : "000000";
        for (var i = 0; i < OtpRules.MaxAttempts; i++)
            Assert.False(await otp.VerifyAsync(Phone, OtpPurpose.Login, wrong));
        Assert.False(await otp.VerifyAsync(Phone, OtpPurpose.Login, locked));

        // Tối đa 5 lần gửi / giờ / SĐT
        clock.Now = clock.Now.AddMinutes(2);
        await otp.SendAsync(Phone, OtpPurpose.Login, null);
        clock.Now = clock.Now.AddMinutes(2);
        await otp.SendAsync(Phone, OtpPurpose.Login, null);
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Contains("quá nhiều", (await Assert.ThrowsAsync<ConflictException>(() => otp.SendAsync(Phone, OtpPurpose.Login, null))).Message);

        // Nhà cung cấp không gửi được → 400, mã đó không dùng được
        sender.Fail = true;
        await Assert.ThrowsAsync<BadRequestException>(() => otp.SendAsync("0909 333 444", OtpPurpose.Login, null));
        Assert.False(await otp.VerifyAsync("0909 333 444", OtpPurpose.Login, sender.LastCode));
    }

    [Fact]
    public async Task Counter_account_logs_in_with_phone_and_otp_and_unknown_phones_get_the_same_answer()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            var user = await db.Users.SingleAsync(x => x.Id == CustomerId);
            (user.PhoneNumber, user.HashedPassword) = (Normalized, PasswordHashing.DisabledPasswordMarker);   // như tài khoản tạo tại quầy
            await db.SaveChangesAsync();
        }
        // Chưa cấu hình gửi OTP: xin mã vẫn trả chung (không lộ), đăng nhập không có mã → 401
        app.ActAs(0, "Anonymous");
        await app.RunAsync(sp => sp.GetRequiredService<IPhoneLoginService>().RequestCodeAsync("0912 000 000"));
        await app.RunAsync(sp => sp.GetRequiredService<IPhoneLoginService>().RequestCodeAsync(Phone));
        await Assert.ThrowsAsync<UnauthorizedException>(() => app.RunAsync(sp => sp.GetRequiredService<IPhoneLoginService>()
            .LoginAsync(new PhoneLoginDto { Phone = Phone, Code = "123456" })));

        // Có mã đúng (ghi trực tiếp như sender đã gửi) → đăng nhập được, SĐT thành đã xác minh
        await using (var db = app.CreateDbContext())
        {
            var salt = OtpRules.NewSalt();
            db.Add(new PhoneOtp
            {
                Phone = Normalized, Purpose = OtpPurpose.Login, Salt = salt, CodeHash = OtpRules.Hash(salt, Normalized, OtpPurpose.Login, "246810"),
                ExpiresAt = DateTime.UtcNow.AddMinutes(5), CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<UnauthorizedException>(() => app.RunAsync(sp => sp.GetRequiredService<IPhoneLoginService>()
            .LoginAsync(new PhoneLoginDto { Phone = Phone, Code = "135790" })));
        var token = await app.RunAsync(sp => sp.GetRequiredService<IPhoneLoginService>().LoginAsync(new PhoneLoginDto { Phone = Phone, Code = "246810" }));
        Assert.False(string.IsNullOrEmpty(token.AccessToken));
        await using (var db = app.CreateDbContext())
            Assert.NotNull((await db.Users.AsNoTracking().SingleAsync(x => x.Id == CustomerId)).PhoneVerifiedAt);
        // Mã đã dùng
        await Assert.ThrowsAsync<UnauthorizedException>(() => app.RunAsync(sp => sp.GetRequiredService<IPhoneLoginService>()
            .LoginAsync(new PhoneLoginDto { Phone = Phone, Code = "246810" })));
    }

    [Fact]
    public async Task Online_account_links_its_phone_with_an_otp_and_a_taken_phone_is_refused()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            (await db.Users.SingleAsync(x => x.Id == 2)).PhoneNumber = "0911000111";   // SĐT đã thuộc tài khoản khác
            var salt = OtpRules.NewSalt();
            db.Add(new PhoneOtp
            {
                Phone = Normalized, Purpose = OtpPurpose.LinkPhone, Salt = salt, CodeHash = OtpRules.Hash(salt, Normalized, OtpPurpose.LinkPhone, "777888"),
                ExpiresAt = DateTime.UtcNow.AddMinutes(5), CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        app.ActAs(CustomerId, "Customer");
        var links = (IServiceProvider sp) => sp.GetRequiredService<IPhoneLoginService>();
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => links(sp).RequestLinkCodeAsync("0911 000 111")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => links(sp).LinkAsync(new PhoneLoginDto { Phone = Phone, Code = "000000" })));
        await app.RunAsync(sp => links(sp).LinkAsync(new PhoneLoginDto { Phone = Phone, Code = "777888" }));
        await using (var db = app.CreateDbContext())
        {
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == CustomerId);
            Assert.Equal(Normalized, user.PhoneNumber);
            Assert.NotNull(user.PhoneVerifiedAt);
        }
    }

    [Fact]
    public void Message_template_carries_only_the_code()
    {
        Assert.Equal("123456 la ma", OtpRules.Message("{code} la ma", "123456"));
        Assert.Equal(6, OtpRules.NewCode().Length);
    }
}

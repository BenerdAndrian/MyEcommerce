using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// 2026-11-06 (user): Admin không thể gán tay 1000 voucher → khách tự lưu voucher ở trang ưu đãi, mỗi người một lần,
// không vượt số lượt lưu; voucher đã lưu dùng ở checkout như voucher được cấp.
public class VoucherClaimTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;

    private static IVoucherClaimService Claims(IServiceProvider sp) => sp.GetRequiredService<IVoucherClaimService>();

    private static async Task<int> ClaimableVoucherAsync(AppHarness app, int claimLimit, bool claimable = true)
    {
        app.ActAs(1, "Admin");
        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(5);
        var promotion = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "CLAIM" + claimLimit,
            PromotionName = $"Giảm 20k ({claimLimit}, {claimable})",
            IsUserAppliedPromotion = true,
            IsActive = true,
            Priority = 1,
            StartedAt = start,
            EndedAt = end,
            UsageLimit = 100,
            PromotionRules = [new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 1 }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = 20_000 }]
        }));
        var voucher = await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().CreateVoucher(new CreateVoucherDto
        {
            PromotionId = promotion.PromotionId, VoucherName = "Lưu ngay " + claimLimit, VoucherCode = "SAVE" + claimLimit,
            StartedAt = start, EndedAt = end, IsClaimable = claimable, ClaimLimit = claimLimit
        }));
        Assert.Equal((claimable, claimLimit, 0), (voucher.IsClaimable, voucher.ClaimLimit, voucher.ClaimedCount));
        return voucher.PromotionVoucherId;
    }

    [Fact]
    public async Task Customers_save_a_public_voucher_once_until_the_limit_and_use_it_at_checkout()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        var voucherId = await ClaimableVoucherAsync(app, claimLimit: 1);
        await ClaimableVoucherAsync(app, claimLimit: 5, claimable: false);   // không mở cho tự lưu

        // Khách chưa đăng nhập vẫn xem được; voucher không mở cho tự lưu thì không hiện
        app.CurrentUser.Anonymous = true;
        var listed = Assert.Single(await app.RunAsync(sp => Claims(sp).ListAsync()));
        Assert.Equal((voucherId, 1, false), (listed.VoucherId, listed.Remaining, listed.IsClaimed));

        app.ActAs(CustomerId, "Customer");
        var claimed = await app.RunAsync(sp => Claims(sp).ClaimAsync(voucherId));
        Assert.Equal((true, 0), (claimed.IsClaimed, claimed.Remaining));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Claims(sp).ClaimAsync(voucherId)));   // lần hai

        // Hết lượt: khách khác không lưu được và không còn thấy voucher; khách đã lưu vẫn thấy (đã lưu)
        app.ActAs(OtherCustomerId, "Customer");
        var full = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Claims(sp).ClaimAsync(voucherId)));
        Assert.Equal("Voucher đã hết lượt lưu.", full.Message);
        Assert.Empty(await app.RunAsync(sp => Claims(sp).ListAsync()));
        app.ActAs(CustomerId, "Customer");
        Assert.True(Assert.Single(await app.RunAsync(sp => Claims(sp).ListAsync())).IsClaimed);

        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(1, (await db.Set<es.PromotionVoucher>().SingleAsync(x => x.Id == voucherId)).ClaimedCount);
            Assert.Equal(1, await db.Set<es.UserVoucher>().CountAsync(x => x.PromotionVoucherId == voucherId));
        }

        // Dùng ở checkout như voucher trong ví
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var option = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().GetVoucherOptionsAsync(checkout.CheckoutSessionId)));
        Assert.Equal((voucherId, true, 20_000m), (option.VoucherId, option.CanApply, option.EstimatedSaving));
    }

    [Fact]
    public async Task Limit_cannot_drop_below_saved_count_and_closed_vouchers_cannot_be_saved()
    {
        await using var app = new AppHarness();
        var voucherId = await ClaimableVoucherAsync(app, claimLimit: 10);
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Claims(sp).ClaimAsync(voucherId));
        app.ActAs(OtherCustomerId, "Customer");
        await app.RunAsync(sp => Claims(sp).ClaimAsync(voucherId));

        app.ActAs(1, "Admin");
        var voucher = await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().GetVoucherById(voucherId));
        var update = new UpdateVoucherDto
        {
            VoucherName = voucher.VoucherName, VoucherCode = voucher.VoucherCode, StartedAt = voucher.StartedAt, EndedAt = voucher.EndedAt,
            IsActive = true, IsClaimable = true, ClaimLimit = 1
        };
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().UpdateVoucher(voucherId, update)));

        update.IsClaimable = false;
        update.ClaimLimit = 10;
        await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().UpdateVoucher(voucherId, update));
        // Đã tắt tự lưu: không còn hiện, không lưu thêm được (khách đã lưu vẫn giữ trong ví)
        app.ActAs(OtherCustomerId, "Customer");
        Assert.Empty(await app.RunAsync(sp => Claims(sp).ListAsync()));
        await using var db = app.CreateDbContext();
        await db.Set<es.UserVoucher>().Where(x => x.UserId == OtherCustomerId).ExecuteDeleteAsync();
        var closed = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Claims(sp).ClaimAsync(voucherId)));
        Assert.Equal("Voucher này không mở cho khách tự lưu.", closed.Message);
    }

    [Fact]
    public void Remaining_and_issue_rules()
    {
        var now = new DateTime(2026, 11, 6, 0, 0, 0, DateTimeKind.Utc);
        var voucher = new es.PromotionVoucher
        {
            Id = 7, IsClaimable = true, IsActive = true, StartedAt = now.AddDays(-1), ClaimLimit = 3, ClaimedCount = 3, ValidTimeDays = TimeSpan.FromDays(7)
        };
        Assert.Equal(0, VoucherClaimRules.Remaining(voucher));
        Assert.Equal("Voucher đã hết lượt lưu.", VoucherClaimRules.Blocker(voucher, now, false));
        voucher.ClaimLimit = 0;
        Assert.Null(VoucherClaimRules.Remaining(voucher));
        Assert.Null(VoucherClaimRules.Blocker(voucher, now, false));
        Assert.Equal("Bạn đã lưu voucher này.", VoucherClaimRules.Blocker(voucher, now, true));
        // Không có ngày kết thúc → hạn N ngày từ lúc lưu
        Assert.Equal(now.AddDays(7), VoucherClaimRules.Issue(voucher, 3, now).ExpiredAt);
    }
}

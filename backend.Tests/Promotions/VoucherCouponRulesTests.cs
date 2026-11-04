using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// Voucher/coupon do khách tự áp (s13, coverage CouponService/VoucherService ~4 %): áp hợp lệ thì giảm theo
// promotion; mỗi lý do không hợp lệ bị từ chối khi áp mới; mã đã áp mà nay hết hợp lệ thì bị bỏ khi tính lại
// (không làm hỏng checkout). Trạng thái khó tạo qua API (hết hạn/hết lượt/đã dùng) được dựng trực tiếp trong DB test.
public class VoucherCouponRulesTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;
    private const decimal Discount = 1000m;

    private sealed record Setup(AppHarness App, int CouponId, int VoucherId);

    private static async Task<Setup> SetupAsync()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(5);   // mã không được kết thúc sau promotion

        var promotion = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "USER1K",
            PromotionName = "Giảm 1k bằng mã",
            IsUserAppliedPromotion = true,
            IsActive = true,
            Priority = 1,
            StartedAt = start,
            EndedAt = end,
            UsageLimit = 100,
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = Discount }]
        }));

        var coupon = await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
        {
            PromotionId = promotion.PromotionId,
            Code = "CPN1K",
            UsageLimit = 10,
            StartedAt = start,
            EndedAt = end
        }));

        var voucher = await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().CreateVoucher(new CreateVoucherDto
        {
            PromotionId = promotion.PromotionId,
            VoucherName = "Voucher 1k",
            VoucherCode = "VCH1K",
            StartedAt = start,
            EndedAt = end
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().AssignVoucherToUser(CustomerId, voucher.PromotionVoucherId));

        return new Setup(app, coupon.PromotionCouponId, voucher.PromotionVoucherId);
    }

    private static readonly List<OrderItemDto> Items = [new() { ProductVariantId = 1, Quantity = 1 }];

    private static Task<UserAppliedPromotionEvaluationResult> ApplyAsync(AppHarness app, PromotionImplementation implementation, int userId = CustomerId) =>
        app.RunAsync(sp => sp.GetRequiredService<IPromotionEngine>().ApplyUserPromotionAsync(Items, [], [], implementation, userId));

    private static async Task MutateAsync(AppHarness app, Func<es.PromotionCoupon, Task>? coupon = null, Func<es.PromotionVoucher, Task>? voucher = null, Func<es.UserVoucher, Task>? userVoucher = null)
    {
        await using var db = app.CreateDbContext();
        if (coupon != null) await coupon(await db.Set<es.PromotionCoupon>().SingleAsync());
        if (voucher != null) await voucher(await db.Set<es.PromotionVoucher>().SingleAsync());
        if (userVoucher != null) await userVoucher(await db.Set<es.UserVoucher>().SingleAsync(x => x.UserId == CustomerId));
        await db.SaveChangesAsync();
    }

    // C2: voucher / coupon của khuyến mại chỉ dành cho cửa hàng bị từ chối ở checkout online, kèm lý do
    [Fact]
    public async Task Store_only_codes_are_refused_online_with_a_clear_reason()
    {
        var (app, couponId, voucherId) = await SetupAsync();
        await using var _ = app;
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<es.Promotion>().SingleAsync()).Channels = PromotionChannels.Store;
            await db.SaveChangesAsync();
        }

        var voucher = await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new PromotionImplementation { VoucherId = voucherId }));
        var coupon = await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new PromotionImplementation { CouponId = couponId }));
        Assert.Equal(PromotionChannelRules.NotForChannelMessage(SalesChannel.Online), voucher.Message);
        Assert.Equal(voucher.Message, coupon.Message);
    }

    [Fact]
    public async Task Valid_coupon_and_owned_voucher_apply_their_promotion_and_auto_evaluation_ignores_them()
    {
        var (app, couponId, voucherId) = await SetupAsync();
        await using var _ = app;

        // Promotion "do user áp" không tự áp
        var auto = await app.RunAsync(sp => sp.GetRequiredService<IPromotionEngine>().EvaluateAsync(Items, CustomerId));
        Assert.Equal(0m, auto.TotalDiscountAmount);

        var withCoupon = await ApplyAsync(app, new() { CouponId = couponId });
        Assert.Equal(Discount, withCoupon.Evaluation.TotalDiscountAmount);
        Assert.Single(withCoupon.ActiveUserPromotions);

        var withVoucher = await ApplyAsync(app, new() { VoucherId = voucherId });
        Assert.Equal(Discount, withVoucher.Evaluation.TotalDiscountAmount);
    }

    public static TheoryData<string> InvalidCoupons => ["inactive", "notStarted", "expired", "exhausted", "reservedOut", "promotionOff"];

    [Theory]
    [MemberData(nameof(InvalidCoupons))]
    public async Task Invalid_coupons_are_refused(string state)
    {
        var (app, couponId, _) = await SetupAsync();
        await using var _d = app;

        await MutateAsync(app, coupon: c =>
        {
            switch (state)
            {
                case "inactive": c.IsActive = false; break;
                case "notStarted": c.StartedAt = DateTime.UtcNow.AddDays(1); break;
                case "expired": c.EndedAt = DateTime.UtcNow.AddMinutes(-1); break;
                case "exhausted": c.UsedCount = c.UsageLimit!.Value; break;
                case "reservedOut": c.ReservedCount = c.UsageLimit!.Value; break;   // lượt đang giữ chỗ cũng tính
            }
            return Task.CompletedTask;
        });
        if (state == "promotionOff")
        {
            await using var db = app.CreateDbContext();
            (await db.Set<es.Promotion>().SingleAsync()).IsActive = false;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new() { CouponId = couponId }));
    }

    [Fact]
    public async Task Vouchers_must_be_owned_unused_unexpired_and_have_uses_left()
    {
        var (app, _, voucherId) = await SetupAsync();
        await using var _d = app;

        // Không sở hữu
        await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new() { VoucherId = voucherId }, OtherCustomerId));

        // Đã dùng
        await MutateAsync(app, userVoucher: uv => { uv.IsUsed = true; return Task.CompletedTask; });
        await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new() { VoucherId = voucherId }));

        // Hết hạn riêng của user
        await MutateAsync(app, userVoucher: uv => { uv.IsUsed = false; uv.ExpiredAt = DateTime.UtcNow.AddMinutes(-1); return Task.CompletedTask; });
        await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new() { VoucherId = voucherId }));

        // Hết lượt toàn cục (UsageLimit > 0)
        await MutateAsync(app,
            userVoucher: uv => { uv.ExpiredAt = null; return Task.CompletedTask; },
            voucher: v => { v.UsageLimit = 1; v.UsedCount = 1; return Task.CompletedTask; });
        await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new() { VoucherId = voucherId }));

        // Không tồn tại
        await Assert.ThrowsAsync<NotFoundException>(() => ApplyAsync(app, new() { VoucherId = 999_999 }));
    }

    [Fact]
    public async Task A_code_that_became_invalid_is_dropped_on_recalculation_instead_of_failing_checkout()
    {
        var (app, couponId, _) = await SetupAsync();
        await using var _d = app;

        var applied = await ApplyAsync(app, new() { CouponId = couponId });
        Assert.Equal(Discount, applied.Evaluation.TotalDiscountAmount);

        await MutateAsync(app, coupon: c => { c.IsActive = false; return Task.CompletedTask; });

        var recalculated = await app.RunAsync(sp => sp.GetRequiredService<IPromotionEngine>()
            .RecalculatePromotionsAsync(Items, [new() { CouponId = couponId }], CustomerId));
        Assert.Equal(0m, recalculated.Evaluation.TotalDiscountAmount);
        Assert.Empty(recalculated.ActiveUserPromotions);
    }

    // s13: Description tuỳ chọn ở DTO nhưng NOT NULL ở DB → tạo voucher / sửa coupon/voucher không mô tả trả 500
    [Fact]
    public async Task Codes_without_a_description_can_be_created_and_updated()
    {
        var (app, couponId, voucherId) = await SetupAsync();   // voucher đã được tạo không có mô tả
        await using var _d = app;

        await using (var db = app.CreateDbContext())
        {
            var promotion = await db.Set<es.Promotion>().AsNoTracking().SingleAsync();
            var coupon = await db.Set<es.PromotionCoupon>().AsNoTracking().SingleAsync();
            var voucher = await db.Set<es.PromotionVoucher>().AsNoTracking().SingleAsync();
            Assert.Equal(string.Empty, voucher.Description);

            await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().UpdateCoupon(couponId, new UpdateCouponDto
            {
                PromotionCouponId = couponId, PromotionId = promotion.Id, Code = coupon.Code, UsageLimit = coupon.UsageLimit,
                Description = null, StartedAt = coupon.StartedAt, EndedAt = coupon.EndedAt, IsActive = true
            }));
            await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().UpdateVoucher(voucherId, new UpdateVoucherDto
            {
                VoucherName = voucher.VoucherName, VoucherCode = voucher.VoucherCode, Description = null,
                StartedAt = voucher.StartedAt, EndedAt = voucher.EndedAt, IsActive = true
            }));
        }

        await using var check = app.CreateDbContext();
        Assert.Equal(string.Empty, (await check.Set<es.PromotionCoupon>().AsNoTracking().SingleAsync()).Description);
        Assert.Equal(string.Empty, (await check.Set<es.PromotionVoucher>().AsNoTracking().SingleAsync()).Description);
    }

    // s15: GET api/vouchers/me dùng cùng luật với lúc áp ở checkout (VoucherService.GetUnusableReason)
    [Fact]
    public async Task My_vouchers_list_only_the_customers_own_vouchers_with_the_same_usability_rule_as_checkout()
    {
        var s = await SetupAsync();
        await using var app = s.App;

        app.ActAs(CustomerId, "Customer");
        var mine = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().GetMyVouchersAsync(false)));
        Assert.Equal(s.VoucherId, mine.VoucherId);
        Assert.Equal("VCH1K", mine.VoucherCode);
        Assert.True(mine.IsUsable);
        Assert.Null(mine.UnusableReason);

        app.ActAs(OtherCustomerId, "Customer");
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().GetMyVouchersAsync(false)));

        await MutateAsync(app, userVoucher: uv => { uv.IsUsed = true; uv.UsedAt = DateTime.UtcNow; return Task.CompletedTask; });
        app.ActAs(CustomerId, "Customer");
        var used = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().GetMyVouchersAsync(false)));
        Assert.False(used.IsUsable);
        Assert.Equal("Bạn đã sử dụng voucher này.", used.UnusableReason);
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().GetMyVouchersAsync(true)));

        // Áp ở checkout bị từ chối với đúng lý do đó
        var error = await Assert.ThrowsAsync<BadRequestException>(() => ApplyAsync(app, new PromotionImplementation { VoucherId = s.VoucherId }));
        Assert.Equal(used.UnusableReason, error.Message);
    }

    // s15c: khách gõ mã coupon (không biết id); mã duy nhất, không phân biệt hoa/thường, khoảng trắng thừa bị bỏ
    [Fact]
    public async Task Customers_apply_a_coupon_by_its_code_and_codes_are_unique()
    {
        var s = await SetupAsync();
        await using var app = s.App;

        // Trùng mã khi tạo / sửa → 409
        await using (var db = app.CreateDbContext())
        {
            var promotionId = (await db.Set<es.Promotion>().SingleAsync()).Id;
            var coupon = await db.Set<es.PromotionCoupon>().AsNoTracking().SingleAsync();
            await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            {
                PromotionId = promotionId, Code = " cpn1k ", UsageLimit = 1, StartedAt = coupon.StartedAt, EndedAt = coupon.EndedAt
            })));
            var second = await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            {
                PromotionId = promotionId, Code = "OTHER1K", UsageLimit = 1, StartedAt = coupon.StartedAt, EndedAt = coupon.EndedAt
            }));
            await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => sp.GetRequiredService<ICouponService>().UpdateCoupon(second.PromotionCouponId, new UpdateCouponDto
            {
                PromotionCouponId = second.PromotionCouponId, PromotionId = promotionId, Code = "CPN1K", UsageLimit = 1,
                StartedAt = coupon.StartedAt, EndedAt = coupon.EndedAt, IsActive = true
            })));
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            {
                PromotionId = promotionId, Code = new string('X', CouponCodes.MaxLength + 1), UsageLimit = 1, StartedAt = coupon.StartedAt, EndedAt = coupon.EndedAt
            })));
        }

        // Giỏ hàng: chọn hàng rồi áp mã (chữ thường, khoảng trắng) → giảm đúng promotion của coupon
        app.ActAs(CustomerId, "Customer");
        var items = await app.RunAsync(sp => sp.GetRequiredService<ICartService>().GetCartItemsAsync());
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync(items.Select(x => x.CartItemID).ToList(), []));
        var applied = await app.RunAsync(sp => sp.GetRequiredService<ICartService>().ApplyVoucherOrCouponAsync([], new PromotionImplementation { CouponCode = "  cpn1k " }));
        Assert.Equal(Discount, applied.TotalDiscountAmount);

        var unknown = await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => sp.GetRequiredService<ICartService>()
            .ApplyVoucherOrCouponAsync([], new PromotionImplementation { CouponCode = "KHONGCO" })));
        Assert.Equal("Mã giảm giá không tồn tại.", unknown.Message);
    }

    // Admin quản lý voucher (s15c coverage): danh sách, chi tiết, cấp / thu hồi, không cấp trùng hay cho tài khoản đã đóng,
    // không xóa voucher đã cấp, trùng mã → 409
    [Fact]
    public async Task Admin_manages_vouchers_through_their_lifecycle()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        var vouchers = (IServiceProvider sp) => sp.GetRequiredService<IVoucherService>();

        var page = await app.RunAsync(sp => vouchers(sp).GetAllVouchers(new QueryVoucherDto()));
        Assert.Contains(page.Items, x => x.PromotionVoucherId == s.VoucherId);
        Assert.NotNull(await app.RunAsync(sp => vouchers(sp).GetVoucherById(s.VoucherId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => vouchers(sp).GetVoucherById(999_999)));
        Assert.Contains(await app.RunAsync(sp => vouchers(sp).GetVoucherUsers(s.VoucherId)), x => x.UserId == CustomerId);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => vouchers(sp).AssignVoucherToUser(CustomerId, s.VoucherId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => vouchers(sp).AssignVoucherToUser(999_999, s.VoucherId)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => vouchers(sp).DeleteVoucher(s.VoucherId)));

        await using (var db = app.CreateDbContext())
        {
            var voucher = await db.Set<es.PromotionVoucher>().AsNoTracking().SingleAsync();
            await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => vouchers(sp).CreateVoucher(new CreateVoucherDto
            {
                PromotionId = voucher.PromotionId, VoucherName = "Khác", VoucherCode = "VCH1K", StartedAt = voucher.StartedAt, EndedAt = voucher.EndedAt
            })));

            // Tài khoản đã đóng không nhận voucher
            var closed = await db.Users.SingleAsync(x => x.Id == OtherCustomerId);
            closed.DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => vouchers(sp).AssignVoucherToUser(OtherCustomerId, s.VoucherId)));

        // Thu hồi rồi mới xóa được
        await app.RunAsync(sp => vouchers(sp).RemoveVoucherFromUser(CustomerId, s.VoucherId));
        Assert.Empty(await app.RunAsync(sp => vouchers(sp).GetVoucherUsers(s.VoucherId)));
        await app.RunAsync(sp => vouchers(sp).DeleteVoucher(s.VoucherId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => vouchers(sp).GetVoucherById(s.VoucherId)));
    }

    // s15h: Admin quản lý coupon — danh sách + kiểm tham số, chi tiết, đơn dùng coupon, bật / tắt, xóa coupon chưa dùng;
    // sửa coupon không được "mượn" promotion khác để nới thời hạn (trước đây kiểm theo promotion trong request).
    [Fact]
    public async Task Admin_manages_coupons_and_cannot_borrow_another_promotions_window()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        var coupons = (IServiceProvider sp) => sp.GetRequiredService<ICouponService>();

        // Danh sách coupon trả PagedResult như mọi danh sách khác
        var page = await app.RunAsync(sp => coupons(sp).GetAllCoupons(new QueryCouponDto { SortBy = "UsedCount", Descending = true }));
        Assert.Contains(page.Items, x => x.PromotionCouponId == s.CouponId);
        Assert.Equal(1, page.CurrentPage);
        Assert.True(page.TotalItems >= 1);

        // Danh sách khuyến mãi có trạng thái / thời gian / ưu tiên cho màn quản trị
        var promotions = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().GetAllPromotions(new QueryPromotionDto { Search = "USER1K" }));
        var listed = Assert.Single(promotions.Items);
        Assert.True(listed.IsActive);
        Assert.True(listed.IsUserAppliedPromotion);
        Assert.Equal(1, listed.Priority);
        Assert.Equal(100, listed.UsageLimit);
        Assert.NotNull(listed.EndedAt);
        Assert.True(listed.StartedAt < listed.EndedAt);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).GetAllCoupons(new QueryCouponDto { SortBy = "Password" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).GetAllCoupons(new QueryCouponDto { PageSize = 0 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).GetAllCoupons(new QueryCouponDto { CurrentPage = 0 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).GetAllCoupons(new QueryCouponDto { FromDate = DateTime.UtcNow, ToDate = DateTime.UtcNow.AddDays(-1) })));

        var detail = await app.RunAsync(sp => coupons(sp).GetCouponById(s.CouponId));
        Assert.Equal("CPN1K", detail.Code);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => coupons(sp).GetCouponById(999_999)));
        Assert.Empty(await app.RunAsync(sp => coupons(sp).GetCouponOrders(s.CouponId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => coupons(sp).GetCouponOrders(999_999)));

        await app.RunAsync(sp => coupons(sp).DeActivateCoupon(s.CouponId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).DeActivateCoupon(s.CouponId)));
        await app.RunAsync(sp => coupons(sp).ActivateCoupon(s.CouponId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).ActivateCoupon(s.CouponId)));

        // Promotion khác chạy 1 năm: không dùng được để gia hạn coupon quá promotion thật (kết thúc sau 5 ngày)
        var longer = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "LONG1K", PromotionName = "Dài hạn", IsUserAppliedPromotion = true, IsActive = true, Priority = 2,
            StartedAt = DateTime.UtcNow.AddDays(-1), EndedAt = DateTime.UtcNow.AddYears(1), UsageLimit = 100,
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = Discount }]
        }));
        UpdateCouponDto Update(int promotionId, DateTime endedAt) => new()
        {
            PromotionCouponId = s.CouponId, PromotionId = promotionId, Code = "CPN1K", UsageLimit = 10,
            StartedAt = detail.StartedAt, EndedAt = endedAt, IsActive = true
        };
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).UpdateCoupon(s.CouponId, Update(longer.PromotionId, DateTime.UtcNow.AddMonths(6)))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => coupons(sp).UpdateCoupon(s.CouponId, Update(0, DateTime.UtcNow.AddMonths(6)))));
        var updated = await app.RunAsync(sp => coupons(sp).UpdateCoupon(s.CouponId, Update(0, DateTime.UtcNow.AddDays(2))));
        Assert.Equal(10, updated.UsageLimit);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => coupons(sp).UpdateCoupon(999_999, Update(0, DateTime.UtcNow.AddDays(2)))));

        // Coupon chưa ai dùng xóa được; xóa lần 2 → 404
        await app.RunAsync(sp => coupons(sp).DeleteCoupon(s.CouponId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => coupons(sp).DeleteCoupon(s.CouponId)));
        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<es.PromotionCoupon>().AnyAsync(x => x.Id == s.CouponId));
    }
}

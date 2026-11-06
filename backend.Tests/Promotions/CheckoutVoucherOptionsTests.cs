using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// 2026-11-05 (user): voucher được phát cho khách, khách chọn từ ví ở checkout (không gõ mã), hệ thống gợi ý voucher tốt nhất.
public class CheckoutVoucherOptionsTests
{
    private const int CustomerId = 3;

    private static async Task<int> IssueVoucherAsync(AppHarness app, string code, decimal discount, decimal minSubtotal)
    {
        app.ActAs(1, "Admin");
        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(5);
        var promotion = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = code,
            PromotionName = "Giảm " + code,
            IsUserAppliedPromotion = true,
            IsActive = true,
            IsStackable = true,
            Priority = 1,
            StartedAt = start,
            EndedAt = end,
            UsageLimit = 100,
            PromotionRules = [new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = minSubtotal }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = discount }]
        }));
        var voucher = await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().CreateVoucher(new CreateVoucherDto
        {
            PromotionId = promotion.PromotionId, VoucherName = "Voucher " + code, VoucherCode = "V" + code, StartedAt = start, EndedAt = end
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().AssignVoucherToUser(CustomerId, voucher.PromotionVoucherId));
        app.ActAs(CustomerId, "Customer");
        return voucher.PromotionVoucherId;
    }

    [Fact]
    public async Task Wallet_vouchers_show_saving_or_reason_and_the_best_one_is_suggested_then_marked_applied()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        var small = await IssueVoucherAsync(app, "SMALL", 10_000, 1);
        var big = await IssueVoucherAsync(app, "BIG", 50_000, 1);
        var unreachable = await IssueVoucherAsync(app, "HUGE", 90_000, 999_999_999);

        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var service = (IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
        var options = await app.RunAsync(sp => service(sp).GetVoucherOptionsAsync(checkout.CheckoutSessionId));

        Assert.Equal([big, small, unreachable], options.Select(x => x.VoucherId));
        Assert.Equal((true, 50_000m, true), (options[0].CanApply, options[0].EstimatedSaving, options[0].IsBest));
        Assert.Equal((true, 10_000m, false), (options[1].CanApply, options[1].EstimatedSaving, options[1].IsBest));
        Assert.False(options[2].CanApply);
        Assert.False(string.IsNullOrEmpty(options[2].Reason));

        // Mô phỏng không đổi phiên thật
        var unchanged = await app.RunAsync(sp => service(sp).GetCheckoutAsync(checkout.CheckoutSessionId));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, unchanged.TotalPromotionAppliedOrderPrice);

        var applied = await app.RunAsync(sp => service(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { VoucherId = big }));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice - 50_000m, applied.TotalPromotionAppliedOrderPrice);
        options = await app.RunAsync(sp => service(sp).GetVoucherOptionsAsync(checkout.CheckoutSessionId));
        Assert.True(options[0] is { VoucherId: var id, IsApplied: true } && id == big);
        Assert.DoesNotContain(options, x => x.IsBest);
    }

    [Fact]
    public async Task Wallet_savings_include_the_cod_fee_reduction_without_changing_the_session_or_requoting()
    {
        await using var app = await backend.Tests.Payments.CodWorkflowTests.CodAppAsync();
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>()
            .UpdateAsync(BusinessSettingKeys.CodFeeFixed, 5_000, "test phí thu hộ cố định"));
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>()
            .UpdateAsync(BusinessSettingKeys.CodFeePerMille, 5, "test phí thu hộ theo tổng"));
        var voucherId = await IssueVoucherAsync(app, "CODFEE", 10_000, 1);
        var service = (IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
        var checkout = await app.RunAsync(sp => service(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        Assert.True(checkout.CodFeeAmount > 5_000m);
        var quoteCount = app.Carrier.RateRequests.Count;

        var option = Assert.Single(await app.RunAsync(sp => service(sp).GetVoucherOptionsAsync(checkout.CheckoutSessionId)));
        Assert.Equal(10_050m, option.EstimatedSaving); // giảm 10.000 tiền hàng + 50 phí thu hộ (5‰)
        Assert.True(option.CanApply && option.IsBest);
        var unchanged = await app.RunAsync(sp => service(sp).GetCheckoutAsync(checkout.CheckoutSessionId));
        Assert.Equal((checkout.TotalPromotionAppliedOrderPrice, checkout.CodFeeAmount),
            (unchanged.TotalPromotionAppliedOrderPrice, unchanged.CodFeeAmount));
        Assert.Equal(quoteCount, app.Carrier.RateRequests.Count);

        var applied = await app.RunAsync(sp => service(sp).ApplyPromotionAsync(checkout.CheckoutSessionId,
            new PromotionImplementation { VoucherId = voucherId }));
        Assert.Equal(option.EstimatedSaving, checkout.TotalPromotionAppliedOrderPrice - applied.TotalPromotionAppliedOrderPrice);
        Assert.Equal(checkout.CodFeeAmount - 50m, applied.CodFeeAmount);
    }

    [Fact]
    public void Best_voucher_is_the_largest_saving_and_none_when_one_is_already_applied()
    {
        var options = new List<CheckoutVoucherOptionDto>
        {
            new() { VoucherId = 1, CanApply = true, EstimatedSaving = 5 },
            new() { VoucherId = 2, CanApply = true, EstimatedSaving = 9, ExpiresAt = DateTime.UtcNow.AddDays(9) },
            new() { VoucherId = 3, CanApply = true, EstimatedSaving = 9, ExpiresAt = DateTime.UtcNow.AddDays(1) },
            new() { VoucherId = 4, CanApply = false, EstimatedSaving = 0 }
        };
        VoucherSuggestionRules.MarkBest(options);
        Assert.Equal(3, Assert.Single(options, x => x.IsBest).VoucherId);

        options[0].IsApplied = true;
        VoucherSuggestionRules.MarkBest(options);
        Assert.DoesNotContain(options, x => x.IsBest);
    }
}

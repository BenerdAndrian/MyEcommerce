using System.Text.Json;

// Voucher trong ví của khách cho phiên checkout (user 2026-11-05): voucher được phát cho khách, khách bấm chọn (không gõ mã;
// coupon vẫn gõ mã). Mỗi voucher: đang áp / áp được + tiết kiệm bao nhiêu / chưa áp được + lý do; gợi ý voucher tốt nhất.
// Tiết kiệm tính bằng đúng luồng tính giá của phiên (CheckoutCalculationService) trên một BẢN SAO phiên, không lưu,
// không gọi hãng vận chuyển (phí ship đã báo giá nằm sẵn trong phiên) → không có công thức giá thứ hai.
public class CheckoutVoucherOptionDto
{
    public int VoucherId { get; set; }
    public int UserVoucherId { get; set; }
    public string VoucherName { get; set; } = "";
    public string? Description { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public bool IsApplied { get; set; }
    public bool CanApply { get; set; }
    public string? Reason { get; set; }
    // Số tiền khách trả bớt đi nếu áp voucher này (gồm giảm phí ship); 0 = không lợi gì thêm
    public decimal EstimatedSaving { get; set; }
    public bool IsBest { get; set; }
}

public static class VoucherSuggestionRules
{
    public const string NoExtraSavingReason = "Đơn hiện tại không được giảm thêm khi dùng voucher này.";

    // Gợi ý: voucher áp được tiết kiệm nhiều nhất (> 0); hòa → hết hạn sớm hơn trước. Đang áp voucher thì không gợi ý thêm.
    public static void MarkBest(List<CheckoutVoucherOptionDto> options)
    {
        foreach (var option in options)
            option.IsBest = false;
        if (options.Any(x => x.IsApplied))
            return;
        var best = options
            .Where(x => x.CanApply && x.EstimatedSaving > 0)
            .OrderByDescending(x => x.EstimatedSaving)
            .ThenBy(x => x.ExpiresAt ?? DateTime.MaxValue)
            .FirstOrDefault();
        if (best != null)
            best.IsBest = true;
    }

    // Thứ tự hiển thị: đang áp → áp được (lợi nhiều trước) → chưa áp được
    public static List<CheckoutVoucherOptionDto> Order(IEnumerable<CheckoutVoucherOptionDto> options) =>
        options
            .OrderByDescending(x => x.IsApplied)
            .ThenByDescending(x => x.CanApply)
            .ThenByDescending(x => x.EstimatedSaving)
            .ThenBy(x => x.ExpiresAt ?? DateTime.MaxValue)
            .ToList();
}

namespace Checkout
{
    public partial class CheckoutService
    {
        public async Task<List<CheckoutVoucherOptionDto>> GetVoucherOptionsAsync(Guid checkoutSessionId)
        {
            var session = await GetSessionOrThrowAsync(checkoutSessionId);
            var applied = session.UserAppliedImplementations
                .Where(x => x.VoucherId.HasValue)
                .Select(x => x.VoucherId!.Value)
                .ToHashSet();
            var currentTotal = session.TotalPromotionAppliedOrderPrice;

            var options = new List<CheckoutVoucherOptionDto>();
            foreach (var voucher in (await _vouchers.GetMyVouchersAsync(usableOnly: false)).Where(x => !x.IsUsed))
            {
                var option = new CheckoutVoucherOptionDto
                {
                    VoucherId = voucher.VoucherId,
                    UserVoucherId = voucher.UserVoucherId,
                    VoucherName = voucher.VoucherName,
                    Description = string.IsNullOrWhiteSpace(voucher.Description) ? null : voucher.Description,
                    ExpiresAt = MinDate(voucher.ExpiredAt, voucher.EndedAt),
                    IsApplied = applied.Contains(voucher.VoucherId)
                };
                options.Add(option);

                if (option.IsApplied)
                {
                    option.CanApply = true;
                    continue;
                }
                if (!voucher.IsUsable)
                {
                    option.Reason = voucher.UnusableReason;
                    continue;
                }

                var (saving, reason) = await SimulateVoucherAsync(session, voucher.VoucherId, currentTotal);
                option.CanApply = reason == null;
                option.Reason = reason;
                option.EstimatedSaving = saving;
            }

            VoucherSuggestionRules.MarkBest(options);
            return VoucherSuggestionRules.Order(options);
        }

        private async Task<(decimal Saving, string? Reason)> SimulateVoucherAsync(CheckoutSession session, int voucherId, decimal currentTotal)
        {
            var implementation = new PromotionImplementation { VoucherId = voucherId };
            try
            {
                // Cùng kiểm tra như khi khách bấm áp (ApplyPromotionAsync): xung đột / chưa đủ điều kiện → lý do
                var check = await _promotionEngine.ApplyUserPromotionAsync(
                    CheckoutLineRules.ByVariant(session.CheckoutItems),
                    session.AutoPromotions,
                    session.UserAppliedImplementations,
                    implementation,
                    session.UserId);
                if (check.NewImplementationNotAppliedReason is { } notApplied)
                    return (0m, notApplied);

                var copy = JsonSerializer.Deserialize<CheckoutSession>(JsonSerializer.Serialize(session))!;
                copy.UserAppliedImplementations.Add(implementation);
                await _checkoutCalculationService.ApplyVoucherCalculationAsync(copy);
                // Cùng bước chốt phí/phương thức như khi áp thật; tỷ lệ phí COD thay đổi theo tiền sau voucher.
                await ReconcileCodAsync(copy);
                var saving = Math.Max(0m, currentTotal - copy.TotalPromotionAppliedOrderPrice);
                return saving > 0 ? (saving, null) : (0m, VoucherSuggestionRules.NoExtraSavingReason);
            }
            catch (BadRequestException e)
            {
                return (0m, e.Message);
            }
        }

        private static DateTime? MinDate(DateTime? a, DateTime? b) =>
            a is null ? b : b is null ? a : (a < b ? a : b);
    }
}

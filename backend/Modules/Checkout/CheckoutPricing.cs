using es;
// Tính phí ship/tổng tiền dùng chung cho checkout lần đầu (CheckoutService),
// rebuild/reconcile (CheckoutCalculationService) và đặt hàng (OrderService),
// để 3 luồng ra cùng một con số.
public static class CheckoutPricing
{
    // Áp reward shipping của promotion theo item lên từng shipping method.
    // Method của item không có reward giữ nguyên phí gốc.
    public static void ApplyShippingPromotions(
        int productVariantId,
        List<ItemShippingMethodDto> shippingMethods,
        PromotionEvaluationResultDto? promotion)
    {
        var shippingRewards =
            promotion?.Items
                .FirstOrDefault(x => x.ProductVariantId == productVariantId)?
                .Promotions
                .SelectMany(x => x.Rewards)
                .Where(IsShippingReward)
                .ToList()
            ?? [];

        foreach (var shippingMethod in shippingMethods)
        {
            // Giảm theo % có thể ra số lẻ: làm tròn theo tiền tệ của phí ship
            shippingMethod.TotalPromotionAppliedShippingFee =
                CurrencyPrecision.Round(
                    ApplyShippingRewards(
                        shippingMethod.TotalShippingFee,
                        shippingRewards),
                    shippingMethod.Currency);
        }
    }

    public static bool IsShippingReward(
        PromotionRewardResultDto reward)
    {
        return reward.RewardType == PromotionRewardTypes.FreeShipping
            || reward.RewardType == PromotionRewardTypes.DiscountPercentageOnShipping
            || reward.RewardType == PromotionRewardTypes.DiscountFixedPriceOnShipping;
    }

    public static decimal ApplyShippingRewards(
        decimal shippingFee,
        List<PromotionRewardResultDto> rewards)
    {
        var fee = shippingFee;

        foreach (var reward in rewards)
        {
            switch (reward.RewardType)
            {
                case PromotionRewardTypes.FreeShipping:
                    fee = 0m;
                    break;

                case PromotionRewardTypes.DiscountPercentageOnShipping:
                    fee -= fee * reward.DiscountAmount / 100m;
                    break;

                case PromotionRewardTypes.DiscountFixedPriceOnShipping:
                    fee -= reward.DiscountAmount;
                    break;
            }

            if (fee <= 0m)
            {
                return 0m;
            }
        }

        return Math.Max(0m, fee);
    }

    // Chọn shipping method cho item: giữ method user đã chọn nếu còn,
    // không thì method mặc định hệ thống, không thì method rẻ nhất.
    public static void SelectShippingMethod(
        int productVariantId,
        List<ItemShippingMethodDto> shippingMethods,
        ShippingMethodType? preferredMethod,
        ShippingMethodType? defaultMethod)
    {
        foreach (var method in shippingMethods)
        {
            method.IsSelected = false;
        }

        var selected =
            (preferredMethod.HasValue
                ? shippingMethods.FirstOrDefault(x => x.Method == preferredMethod)
                : null)
            ?? (defaultMethod.HasValue
                ? shippingMethods.FirstOrDefault(x => x.Method == defaultMethod)
                : null)
            ?? shippingMethods
                .OrderBy(x => x.TotalPromotionAppliedShippingFee)
                .FirstOrDefault();

        if (selected == null)
        {
            throw new BadRequestException(
                $"Sản phẩm {productVariantId} không có phương thức vận chuyển phù hợp.");
        }

        selected.IsSelected = true;
    }

    public static ItemShippingMethodDto GetSelectedMethod(
        int productVariantId,
        List<ItemShippingMethodDto> shippingMethods)
    {
        return shippingMethods.SingleOrDefault(x => x.IsSelected)
            ?? throw new BadRequestException(
                $"Sản phẩm {productVariantId} chưa có phương thức vận chuyển được chọn.");
    }

    // Phí ship gốc và phí sau promotion của các method đang được chọn
    public static (decimal ShippingFee, decimal ShippingDiscount) CalculateSelectedShippingFee(
        IEnumerable<(int ProductVariantId, List<ItemShippingMethodDto> Methods)> items)
    {
        decimal shippingFee = 0m;
        decimal discountedFee = 0m;

        foreach (var (productVariantId, methods) in items)
        {
            var selected = GetSelectedMethod(productVariantId, methods);

            shippingFee += selected.TotalShippingFee;
            discountedFee += selected.TotalPromotionAppliedShippingFee;
        }

        return (shippingFee, Math.Max(0m, shippingFee - discountedFee));
    }

    // Giảm giá hàng từ PromotionEngine (có thể lẻ do %) làm tròn theo tiền tệ của order,
    // để tổng tiền là số hợp lệ cho cổng thanh toán (VNPay chỉ nhận VND nguyên)
    public static decimal RoundDiscount(
        decimal discount,
        string currency)
    {
        return CurrencyPrecision.Round(Math.Max(0m, discount), currency);
    }

    // Tổng phải trả = (tiền hàng - giảm giá hàng) + (phí ship - giảm phí ship)
    public static decimal CalculateOrderTotal(
        decimal subtotal,
        decimal discountOnTotal,
        decimal shippingFee,
        decimal shippingDiscount,
        string currency)
    {
        return CurrencyPrecision.Round(
            Math.Max(0m, subtotal - discountOnTotal)
                + Math.Max(0m, shippingFee - shippingDiscount),
            currency);
    }

    // COD mặc định khi thị trường/provider hỗ trợ (ICodAvailabilityPolicy), còn lại online
    public static int GetDefaultPaymentMethodId(
        bool isCodAvailable,
        List<PaymentMethods> paymentMethods)
    {
        var activePaymentMethods = paymentMethods
            .Where(x => x.isActive)
            .ToList();

        var defaultPayment =
            (isCodAvailable
                ? activePaymentMethods.FirstOrDefault(x => x.PaymentMethodType == PaymentMethodType.Cod)
                : null)
            ?? activePaymentMethods.FirstOrDefault(x => x.PaymentMethodType == PaymentMethodType.Online);

        if (defaultPayment == null)
        {
            throw new NotFoundException(
                "Không tìm thấy phương thức thanh toán mặc định khả dụng.");
        }

        return defaultPayment.Id;
    }

    public static List<GiftedItem> BuildGiftedItems(
        IEnumerable<PromotionRewardResultDto>? rewards)
    {
        return (rewards ?? [])
            .Where(x => x.Gift != null)
            .Select(x => new GiftedItem
            {
                ProductId = x.Gift!.ProductId,
                ProductVariantId = x.Gift.ProductVariantId,
                PrimaryImageUrl = x.Gift.PrimaryImageUrl,
                Quantity = x.Gift.Quantity
            })
            .ToList();
    }
}

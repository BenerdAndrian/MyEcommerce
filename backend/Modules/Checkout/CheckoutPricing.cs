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
            // Tính lại từ phí gốc: phần freeship cấp đơn được áp lại sau (ApplyOrderShippingPromotions)
            shippingMethod.OrderShippingDiscount = 0m;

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

    // Áp lần lượt các reward shipping lên một khoản phí. Giá trị % / số tiền lấy từ
    // ShippingPromotion.DiscountOnShippingFee (PromotionEngine để DiscountAmount = 0 cho reward
    // shipping: trước đây giảm %/cố định trên phí ship không bao giờ có tác dụng). Trần giảm
    // MaxDiscountShippingFee (nếu có) áp cho mọi loại, kể cả "freeship tối đa X".
    public static decimal ApplyShippingRewards(
        decimal shippingFee,
        List<PromotionRewardResultDto> rewards)
    {
        var fee = Math.Max(0m, shippingFee);

        foreach (var reward in rewards)
        {
            var value = reward.ShippingPromotion?.DiscountOnShippingFee ?? reward.DiscountAmount;

            var discount = reward.RewardType switch
            {
                PromotionRewardTypes.FreeShipping => fee,
                PromotionRewardTypes.DiscountPercentageOnShipping => fee * value / 100m,
                PromotionRewardTypes.DiscountFixedPriceOnShipping => value,
                _ => 0m
            };

            var max = reward.ShippingPromotion?.MaxDiscountShippingFee;

            if (max is > 0m)
                discount = Math.Min(discount, max.Value);

            fee -= Math.Min(fee, Math.Max(0m, discount));

            if (fee <= 0m)
            {
                return 0m;
            }
        }

        return fee;
    }

    // Reward shipping của promotion cấp đơn (không có target item): freeship/giảm phí ship cho
    // cả checkout. Reward shipping cấp item nằm ở Items[].Promotions, không lẫn vào đây.
    public static List<PromotionRewardResultDto> GetOrderShippingRewards(
        PromotionEvaluationResultDto? evaluation)
    {
        return evaluation?.Order?.Promotions
                .SelectMany(x => x.Rewards)
                .Where(IsShippingReward)
                .ToList()
            ?? [];
    }

    // Policy 5.2: freeship/giảm phí ship cấp đơn.
    //  1. Phí đủ điều kiện của mỗi item = phí ship (gốc, đã chia theo shipment) sau reward cấp item.
    //  2. Tổng giảm = reward cấp đơn áp trên tổng phí đủ điều kiện, làm tròn theo tiền tệ.
    //  3. Phân bổ tổng giảm theo tỷ lệ phí đủ điều kiện (largest remainder ở đơn vị nhỏ nhất,
    //     hòa thì theo thứ tự item): tổng phần chia = đúng tổng giảm, không phần nào vượt phí của item.
    // Ghi vào method đang chọn: OrderShippingDiscount và TotalPromotionAppliedShippingFee (đã trừ).
    // Idempotent: luôn khôi phục phần giảm cũ trước khi tính lại; method không chọn trả về 0.
    // Trả về tổng giảm cấp đơn.
    public static decimal ApplyOrderShippingPromotions(
        IReadOnlyList<(int ProductVariantId, List<ItemShippingMethodDto> Methods)> items,
        PromotionEvaluationResultDto? evaluation,
        string currency)
    {
        var eligible = new List<(int ProductVariantId, ItemShippingMethodDto Method, decimal Fee)>();

        foreach (var (productVariantId, methods) in items)
        {
            foreach (var method in methods.Where(x => x.OrderShippingDiscount != 0m))
            {
                method.TotalPromotionAppliedShippingFee += method.OrderShippingDiscount;
                method.OrderShippingDiscount = 0m;
            }

            var selected = GetSelectedMethod(productVariantId, methods);
            eligible.Add((productVariantId, selected, Math.Max(0m, selected.TotalPromotionAppliedShippingFee)));
        }

        var rewards = GetOrderShippingRewards(evaluation);
        var baseFee = eligible.Sum(x => x.Fee);

        if (rewards.Count == 0 || baseFee <= 0m)
            return 0m;

        var discount = Math.Min(
            baseFee,
            CurrencyPrecision.Round(baseFee - ApplyShippingRewards(baseFee, rewards), currency));

        if (discount <= 0m)
            return 0m;

        var shares = MoneyAllocator.Allocate(
            discount,
            eligible.Select((x, index) => (index, x.Fee)).ToList(),
            currency);

        for (var i = 0; i < eligible.Count; i++)
        {
            var share = Math.Min(shares[i], eligible[i].Fee);
            eligible[i].Method.OrderShippingDiscount = share;
            eligible[i].Method.TotalPromotionAppliedShippingFee -= share;
        }

        return discount;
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

    // Phí ship gốc và tổng giảm phí ship (reward cấp item + freeship cấp đơn, policy 5.2) của các
    // method đang được chọn. Luôn áp lại phần cấp đơn trước khi cộng (idempotent).
    public static (decimal ShippingFee, decimal ShippingDiscount) CalculateSelectedShippingFee(
        IEnumerable<(int ProductVariantId, List<ItemShippingMethodDto> Methods)> items,
        PromotionEvaluationResultDto? evaluation,
        string currency)
    {
        var list = items.ToList();

        ApplyOrderShippingPromotions(list, evaluation, currency);

        decimal shippingFee = 0m;
        decimal discountedFee = 0m;

        foreach (var (productVariantId, methods) in list)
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

    // Tổng phải trả = (tiền hàng - giảm giá hàng - giảm bằng điểm) + (phí ship - giảm phí ship).
    // s15q: điểm áp sau mọi khuyến mại / voucher và chỉ trừ vào tiền hàng (LoyaltyRedeemRules).
    public static decimal CalculateOrderTotal(
        decimal subtotal,
        decimal discountOnTotal,
        decimal addOnAmount,
        decimal loyaltyDiscount,
        decimal shippingFee,
        decimal shippingDiscount,
        string currency)
    {
        return CurrencyPrecision.Round(
            Math.Max(0m, GoodsAmount(subtotal, discountOnTotal, addOnAmount) - loyaltyDiscount)
                + Math.Max(0m, shippingFee - shippingDiscount),
            currency);
    }

    // s15v phụ phí tại cửa hàng (ngày lễ / phục vụ thêm) = làm tròn(tiền hàng sau khuyến mại / giảm tay + add-on, trước điểm × %).
    // Cộng vào tổng phải trả (CalculateOrderTotal + phụ phí) — một công thức cho bán tại quầy, hóa đơn bàn và tạm tính.
    public static decimal PercentSurcharge(decimal goodsAmount, int percent, string currency) =>
        percent <= 0 ? 0m : CurrencyPrecision.Round(Math.Max(0m, goodsAmount) * percent / 100m, currency);

    // s15r: id add-on đổi quy cách đóng gói của dòng (sắp xếp, để so sánh / gửi vào phương án ship)
    public static List<int> PackagingAddOnIds(IEnumerable<CheckoutItemAddOn> addOns) =>
        addOns.Where(x => x.PackagingEffect != AddOnPackagingEffect.None).Select(x => x.AddOnId).OrderBy(x => x).ToList();

    // s15r: tiền hàng khách trả trước điểm thưởng = hàng sau khuyến mại + add-on (giá đầy đủ, D5).
    // Cũng là cơ sở giới hạn dùng điểm (D6: add-on trả được bằng điểm).
    public static decimal GoodsAmount(decimal subtotal, decimal discountOnTotal, decimal addOnAmount) =>
        Math.Max(0m, subtotal - discountOnTotal) + Math.Max(0m, addOnAmount);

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

    // Quà của các khuyến mãi (cấp dòng hoặc cấp đơn) → dòng quà hiển thị ở checkout. Một chỗ cho mọi đường dựng phiên.
    public static List<GiftedItem> BuildGiftedItems(
        IEnumerable<PromotionResultDto>? promotions)
    {
        return (promotions ?? [])
            .SelectMany(promotion => promotion.Rewards
                .Where(x => x.Gift is { Quantity: > 0 })
                .Select(x => new GiftedItem
                {
                    ProductId = x.Gift!.ProductId,
                    ProductVariantId = x.Gift.ProductVariantId,
                    PrimaryImageUrl = x.Gift.PrimaryImageUrl,
                    Quantity = x.Gift.Quantity,
                    ProductName = x.Gift.ProductName,
                    VariantLabel = x.Gift.VariantLabel,
                    PromotionId = promotion.PromotionId,
                    PromotionName = promotion.PromotionName
                }))
            .ToList();
    }
}

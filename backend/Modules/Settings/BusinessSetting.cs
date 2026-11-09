using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Cấu hình nghiệp vụ admin đổi được lúc chạy (không nằm trong appsettings, không cần deploy).
// Chỉ key có trong BusinessSettingDefinitions mới hợp lệ; chưa có dòng = giá trị mặc định đã chốt.
public class BusinessSetting : Entity
{
    public string Key { get; set; } = null!;
    public string Value { get; set; } = null!;
    public DateTime UpdatedAt { get; set; }
    public int? UpdatedByUserId { get; set; }
}

// Lịch sử thay đổi (append-only): ai đổi, lúc nào, từ giá trị nào sang giá trị nào, lý do
public class BusinessSettingChange : Entity
{
    public string Key { get; set; } = null!;
    public string? OldValue { get; set; }
    public string NewValue { get; set; } = null!;
    public DateTime ChangedAt { get; set; }
    public int? ChangedByUserId { get; set; }
    public string? Reason { get; set; }
}

public class BusinessSettingConfiguration :
    IEntityTypeConfiguration<BusinessSetting>,
    IEntityTypeConfiguration<BusinessSettingChange>
{
    public void Configure(EntityTypeBuilder<BusinessSetting> builder)
    {
        builder.ToTable("BusinessSettings");
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
    }

    public void Configure(EntityTypeBuilder<BusinessSettingChange> builder)
    {
        builder.ToTable("BusinessSettingChanges");
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.OldValue).HasMaxLength(500);
        builder.Property(x => x.NewValue).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => new { x.Key, x.ChangedAt });
    }
}

public sealed record BusinessSettingDefinition(
    string Key,
    int DefaultValue,
    int MinValue,
    int MaxValue,
    string Unit,
    string Description);

// Danh mục key hợp lệ. Mặc định = giá trị người dùng đã chốt (2026-10-14); admin đổi qua API.
// Nhóm cài đặt (tiền tố khóa) của module tùy chọn: chỉ hiện ở màn cài đặt khi module đăng ký nhóm đó
public sealed record OptionalSettingGroup(string Prefix)
{
    // Bán tại cửa hàng: nhận tại cửa hàng, quầy POS, phục vụ tại bàn, món / phụ thu (module InStoreModules đăng ký)
    public static readonly IReadOnlySet<string> InStore = new HashSet<string>(StringComparer.Ordinal) { "Pickup", "Pos", "DineIn", "Food" };

    public static string PrefixOf(string key) => key.Split('.')[0];
}

public static class BusinessSettingKeys
{
    // Đơn thanh toán online hết hạn nếu chưa thanh toán thành công (chỉ áp cho đơn tạo sau khi đổi)
    public const string UnpaidOnlineOrderTimeoutMinutes = "Orders.UnpaidOnlineTimeoutMinutes";

    // Hạn mở yêu cầu trả/đổi tính từ lúc giao thành công (snapshot vào item lúc giao)
    public const string AfterSalesRequestWindowDays = "AfterSales.RequestWindowDays";

    // Hạn khách bàn giao hàng trả cho carrier sau khi yêu cầu được duyệt (snapshot vào request)
    public const string AfterSalesReturnHandoverDays = "AfterSales.ReturnHandoverDays";
    // 2026-11-01 (CM4): hạn trả hàng vì đổi ý / không giống hình, tính từ lúc giao; 0 = shop không nhận loại trả này
    public const string AfterSalesChangeOfMindWindowDays = "AfterSales.ChangeOfMindWindowDays";
    // 2026-11-01: phạm vi hàng được đổi sang (ExchangeScopeRules): 0 cùng sản phẩm, 1 cùng danh mục, 2 bất kỳ
    public const string AfterSalesExchangeScope = "AfterSales.ExchangeScope";
    // 2026-11-01: ai trả phí ship khi đổi hàng vì đổi ý (ExchangeShippingRules): 0 shop, 1 khách chiều gửi về, 2 khách cả hai chiều
    public const string AfterSalesChangeOfMindExchangeShipping = "AfterSales.ChangeOfMindExchangeShipping";
    // 2026-11-01 (khoản thu gộp): 0 giá đã báo là giá chốt, 1 theo phí thật (bù / hoàn); ngưỡng an toàn %; hạn hiệu lực báo phí (giờ)
    public const string AfterSalesExchangeShippingPricing = "AfterSales.ExchangeShippingPricing";
    public const string AfterSalesShippingVarianceTolerancePercent = "AfterSales.ShippingVarianceTolerancePercent";
    public const string AfterSalesExchangeQuoteValidHours = "AfterSales.ExchangeQuoteValidHours";
    // POS (R2): hạn yêu cầu đổi / trả của đơn mua tại cửa hàng (SalesChannelRules)
    public const string AfterSalesStoreRequestWindowDays = "AfterSales.Store.RequestWindowDays";

    // Tích điểm hạng (s15e): số tiền hàng đã trả (không gồm phí ship, tiền tệ của shop) cho 1 điểm
    public const string LoyaltyMoneyPerPoint = "Loyalty.MoneyPerPoint";

    // P4: 1 = phải quét đủ mã mọi đơn vị trong kiện mới xác nhận đóng gói được; 0 = quét là tùy chọn (mặc định)
    public const string PackingRequireScanBeforeConfirm = "Packing.RequireScanBeforeConfirm";
    // 2026-10-31: label đã mua quá N giờ mà hãng chưa lấy hàng → báo kho + Admin (0 = không báo)
    public const string ShippingPickupDelayAlertHours = "Shipping.PickupDelayAlertHours";
    // 2026-11-01 (DF6): đơn giao thất bại chưa ai xử lý quá N giờ → nhắc kho + Admin (0 = không nhắc)
    public const string ShippingFailedDeliveryReminderHours = "Shipping.FailedDeliveryReminderHours";
    // 2026-11-01 (DF3): khách từ chối nhận → trừ phí hoàn này vào tiền hàng hoàn lại (theo tiền tệ đơn)
    public const string ShippingRefusedDeliveryReturnFee = "Shipping.RefusedDeliveryReturnFee";
    // 2026-11-01 (OF5): gói offline của máy POS dùng được bao nhiêu giờ / tổng tiền tối đa bán offline mỗi gói
    public const string PosOfflineMaxHours = "Pos.OfflineMaxHours";
    public const string PosOfflineMaxAmount = "Pos.OfflineMaxAmount";
    // 2026-11-01 (OF1 b): chuyển khoản offline chưa thấy tiền về sau N ngày → báo quản lý
    public const string PosOfflineTransferVerifyDays = "Pos.OfflineTransferVerifyDays";
    public const string ChatEnabled = "Chat.Enabled";
    public const string ChatRetentionMonths = "Chat.RetentionMonths";
    public const string ChatMessagesPerMinute = "Chat.MessagesPerMinute";
    public const string ChatMaxImages = "Chat.MaxImagesPerMessage";
    public const string ChatImageMaxMb = "Chat.ImageMaxMb";
    public const string ChatDownloadMinutes = "Chat.DownloadLinkMinutes";
    public const string ChatAutoReplyMinutes = "Chat.AutoReplyCooldownMinutes";

    // P6: thuế suất VAT (%) tách từ giá bán đã gồm thuế khi lập hóa đơn (snapshot trên hóa đơn) — CHỜ kế toán xác nhận
    public const string InvoiceVatRatePercent = "Invoices.VatRatePercent";
    // E5: nhắc lại hóa đơn điều chỉnh phải làm tay mỗi N giờ
    public const string InvoiceManualAdjustmentReminderHours = "Invoices.ManualAdjustmentReminderHours";

    // s15q: nhắc khách trước khi hết kỳ hạng thành viên N ngày (khi sẽ xuống / mất hạng); 0 = không nhắc
    public const string LoyaltyRankExpiryReminderDays = "Loyalty.RankExpiryReminderDays";

    // s15q: điểm tiêu được hết hạn sau N tháng kể từ lúc cộng (snapshot trên lô điểm); 0 = không hết hạn
    public const string LoyaltyPointLifetimeMonths = "Loyalty.PointLifetimeMonths";

    // s15q (loyalty-extras A, user 2026-10-22/23): dùng điểm giảm giá khi checkout — mọi giá trị Admin đổi được
    public const string LoyaltyRedeemEnabled = "Loyalty.RedeemEnabled";
    public const string LoyaltyPointValue = "Loyalty.PointValue";
    public const string LoyaltyMaxRedeemPercent = "Loyalty.MaxRedeemPercent";
    public const string LoyaltyMinRedeemPoints = "Loyalty.MinRedeemPoints";
    // Thứ tự áp dụng: cố định 0 = sau mọi khuyến mại và voucher/coupon (user 2026-10-23: chỉ hiển thị, không đổi được)
    public const string LoyaltyRedeemOrder = "Loyalty.RedeemOrder";
    public const string LoyaltyPointExpiryReminderDays = "Loyalty.PointExpiryReminderDays";

    // s15u (user 2026-10-24: "làm nếu thấy hợp lý"): khách yêu cầu xóa tài khoản → chờ N ngày rồi mới đóng (snapshot
    // lúc yêu cầu); đăng nhập lại trong thời gian chờ = hủy yêu cầu. 0 = đóng ngay (như trước s15u)
    public const string AccountDeletionGraceDays = "Accounts.DeletionGraceDays";
    // POS H3: chênh lệch tiền mặt cuối ca tối đa không cần duyệt (tiền tệ gốc)
    public const string PosShiftCashVarianceLimit = "Pos.ShiftCashVarianceLimit";
    // P2: chờ khách chuyển khoản tại quầy tối đa bao nhiêu phút (hết hạn → trả hàng giữ)
    public const string PosTransferWaitMinutes = "Pos.TransferWaitMinutes";
    // C3: thu ngân tự giảm giá tay tối đa bao nhiêu % tiền hàng sau khuyến mại (vượt → StoreManager); 0 = chỉ StoreManager
    public const string PosCashierManualDiscountMaxPercent = "Pos.CashierManualDiscountMaxPercent";
    // s15v (user 2026-10-30): một đơn tại quầy / hóa đơn bàn trả bằng nhiều phần (tiền mặt + chuyển khoản…) — công tắc của shop
    public const string PosSplitPaymentEnabled = "Pos.SplitPaymentEnabled";
    // Chuyển khoản tay chưa thấy giao dịch ngân hàng khớp: 1 = thu ngân tự xác nhận (shop chịu rủi ro, đối soát cuối ca); 0 = cần quản lý (mặc định)
    public const string PosManualTransferCashierConfirmEnabled = "Pos.ManualTransferCashierConfirmEnabled";
    // s15v (user 2026-10-30): phụ phí POS ngành F&B (module FoodService) — phụ phí ngày lễ (lịch ngày lễ + công tắc tổng) và phí phục vụ
    // thêm (quản lý thỏa thuận với khách, % ≤ mức tối đa; thu ngân tự thêm chỉ trong ngưỡng)
    public const string FoodHolidaySurchargeEnabled = "Food.HolidaySurchargeEnabled";
    public const string FoodExtraServiceFeeEnabled = "Food.ExtraServiceFeeEnabled";
    public const string FoodExtraServiceFeeMaxPercent = "Food.ExtraServiceFeeMaxPercent";
    public const string FoodExtraServiceFeeCashierMaxPercent = "Food.ExtraServiceFeeCashierMaxPercent";
    // R3b: phiếu hẹn nhận hàng đổi tại cửa hàng — chờ hàng về tối đa / giữ hàng chờ khách tới tối đa (ngày)
    public const string PosReplacementPickupWaitDays = "Pos.ReplacementPickupWaitDays";
    public const string PosReplacementPickupHoldDays = "Pos.ReplacementPickupHoldDays";
    // s15v CC3 (design/store-fulfilment.md): đơn online nhận tại cửa hàng — giữ hàng bao nhiêu ngày sau khi sẵn sàng
    // (đã trả trước / trả khi nhận); snapshot vào phiếu lúc sẵn sàng
    public const string PickupHoldDays = "Pickup.HoldDays";
    public const string PickupUnpaidHoldDays = "Pickup.UnpaidHoldDays";
    // s15v CC1d: nhắc khách tới lấy hàng bao nhiêu giờ trước khi hết hạn giữ (0 = không nhắc)
    public const string PickupReminderHoursBefore = "Pickup.ReminderHoursBefore";
    // User 2026-11-06: bán online có 2 chế độ — 0 = chỉ giao tận nơi, 1 = giao tận nơi + cho chọn nhận tại cửa hàng.
    // Không bao giờ chỉ có nhận tại cửa hàng (hàng chỉ còn ở kho cửa hàng = hết hàng online, VariantPurchaseRules).
    public const string PickupOnlineEnabled = "Pickup.OnlineEnabled";
    // COD (design/cod.md, user 2026-11-06): tổng đơn tối đa được COD (0 = không giới hạn); bom hàng N đơn trong M ngày → tắt COD của khách
    public const string CodMaxOrderAmount = "Payments.CodMaxOrderAmount";
    public const string CodRefusalLimit = "Payments.CodRefusalLimit";
    public const string CodRefusalWindowDays = "Payments.CodRefusalWindowDays";
    // COD: phí thu hộ khách trả = cố định + ‰ tổng đơn (0 + 0 = shop chịu)
    public const string CodFeeFixed = "Payments.CodFeeFixed";
    public const string CodFeePerMille = "Payments.CodFeePerMille";
    // s15v HH2: phiếu báo khi có hàng — chờ tối đa bao nhiêu ngày; hàng đang chuyển chưa có ngày → gợi ý hẹn sau bao nhiêu ngày
    public const string PosBackInStockWaitDays = "Pos.BackInStockWaitDays";
    // VX8: báo cáo ngoại lệ theo nhân viên — cờ khi tỷ lệ một loại > N% tỷ lệ chung cửa hàng và đủ số lần tối thiểu
    public const string PosStaffExceptionRateMultiplierPercent = "Pos.StaffExceptionRateMultiplierPercent";
    public const string PosStaffExceptionMinCount = "Pos.StaffExceptionMinCount";
    // s15v E6e: hộ kinh doanh khai dưới 1 tỷ — báo khi doanh thu năm đạt bao nhiêu % ngưỡng
    public const string InvoiceRevenueAlertPercent = "Invoice.RevenueAlertPercent";
    public const string PosIncomingTransitDays = "Pos.IncomingTransitDays";
    // s15v TD2 (design/refund-payouts.md): chuyển khoản hoàn tự động — công tắc (mặc định tắt), ngưỡng quản lý cửa hàng tự duyệt, hạn mức / ngày
    public const string RefundsAutoPayoutEnabled = "Refunds.AutoPayoutEnabled";
    public const string RefundsAutoPayoutMaxAmount = "Refunds.AutoPayoutMaxAmount";
    public const string RefundsAutoPayoutDailyLimit = "Refunds.AutoPayoutDailyLimit";
    // s15v (T8): ngưỡng tồn tối thiểu mặc định khi variant / sản phẩm không cấu hình riêng (0 = không cảnh báo);
    // công tắc chung cảnh báo chạm ngưỡng (độc lập với cấu hình ngưỡng; từng người còn tự tắt được cho mình)
    public const string InventoryDefaultReorderPoint = "Inventory.DefaultReorderPoint";
    public const string InventoryLowStockAlertsEnabled = "Inventory.LowStockAlertsEnabled";
    public const string AccountDeletionReminderDays = "Accounts.DeletionReminderDays";
    // s15v F&B 1e-2 (FB21): phiếu mua nhanh lớn hơn mức này vẫn ghi ngay nhưng chờ Admin duyệt (0 = không cần duyệt)
    public const string PurchasingQuickPurchaseReviewAmount = "Purchasing.QuickPurchaseReviewAmount";
    // s15v F&B 1e-3 (FB20d): khoản ứng chưa hoàn quá bao nhiêu ngày thì nhắc (nhắc lại mỗi N ngày; 0 = không nhắc)
    public const string PurchasingAdvanceReminderDays = "Purchasing.AdvanceReminderDays";
    // s15v F&B 1f: món còn làm được ≤ N phần → cảnh báo (mặc định khi món / sản phẩm không có ngưỡng riêng; 0 = không cảnh báo)
    public const string FoodLowPortionsDefault = "Food.LowPortionsDefault";
    // F&B 3c (KK7): bật → đóng ca POS cần phiếu kiểm kê cuối ca đã nộp cho hàng "đếm mỗi ca" của kho cửa hàng
    public const string FoodShiftStocktakeRequired = "Food.ShiftStocktakeRequired";
    // F&B 3a (design/food-step3.md LT0, LT9): lô + hạn sử dụng — tắt = kho như cũ (shop nhỏ); cảnh báo sắp hết hạn trong N ngày
    public const string InventoryLotTrackingEnabled = "Inventory.LotTrackingEnabled";
    public const string InventoryExpiryAlertDays = "Inventory.ExpiryAlertDays";
    // F&B 3b (KK4): phiếu kiểm kê có tổng giá trị chênh lệch (thiếu + thừa, theo giá vốn) lớn hơn mức này → chỉ Admin duyệt
    public const string InventoryStocktakeAdminApprovalAmount = "Inventory.StocktakeAdminApprovalAmount";
    public const string DineInReservationDurationMinutes = "DineIn.ReservationDurationMinutes";
    public const string DineInReservationHoldBeforeMinutes = "DineIn.ReservationHoldBeforeMinutes";
    public const string DineInReservationLateReleaseMinutes = "DineIn.ReservationLateReleaseMinutes";
    // Khách tự đặt: tối đa N lượt đang chờ quán xác nhận (mọi cửa hàng) — chống spam lịch
    public const string DineInReservationMaxPendingPerCustomer = "DineIn.ReservationMaxPendingPerCustomer";
    // 2e-2 cọc đặt bàn (design/dine-in.md §5.1): công tắc (tắt = không cần cọc), mức, trừ vào hóa đơn, hạn trả, ngưỡng hủy được hoàn
    public const string DineInReservationDepositEnabled = "DineIn.ReservationDepositEnabled";
    public const string DineInReservationDepositMode = "DineIn.ReservationDepositMode";
    public const string DineInReservationDepositAmount = "DineIn.ReservationDepositAmount";
    public const string DineInReservationDepositOnBillEnabled = "DineIn.ReservationDepositOnBillEnabled";
    public const string DineInReservationDepositPayMinutes = "DineIn.ReservationDepositPayMinutes";
    public const string DineInReservationFreeCancelHours = "DineIn.ReservationFreeCancelHours";
    // 2f chia đều hóa đơn (design/dine-in.md §6): công tắc (tắt = không hỗ trợ chia) + bước làm tròn mỗi phần
    public const string DineInSplitEvenlyEnabled = "DineIn.SplitEvenlyEnabled";
    public const string DineInSplitRoundingStep = "DineIn.SplitRoundingStep";
    // Cho quản lý hủy chia khi đã có phần thanh toán (0 = không cho, mặc định — user 2026-10-30)
    public const string DineInSplitCancelAfterPaymentEnabled = "DineIn.SplitCancelAfterPaymentEnabled";

    public static readonly IReadOnlyDictionary<string, BusinessSettingDefinition> All =
        new[]
        {
            new BusinessSettingDefinition(DineInReservationDurationMinutes, 120, 15, 1440, "minutes", "Thời lượng một lượt đặt bàn (chụp lúc tạo)"),
            new BusinessSettingDefinition(DineInReservationHoldBeforeMinutes, 30, 0, 1440, "minutes", "Giữ bàn trước giờ hẹn bao nhiêu phút (chụp lúc tạo)"),
            new BusinessSettingDefinition(DineInReservationLateReleaseMinutes, 15, 1, 240, "minutes", "Quá giờ hẹn bao nhiêu phút thì ghi không đến và nhả bàn (chụp lúc tạo)"),
            new BusinessSettingDefinition(DineInReservationMaxPendingPerCustomer, 3, 1, 20, "count", "Khách tự đặt: số lượt đặt bàn chờ xác nhận tối đa của một khách"),
            new BusinessSettingDefinition(DineInReservationDepositEnabled, 0, 0, 1, "flag", "Đặt bàn cần cọc (0 = không cần cọc)"),
            new BusinessSettingDefinition(DineInReservationDepositMode, 0, 0, 1, "flag", "Mức cọc: 0 = cố định một lượt, 1 = nhân số khách"),
            new BusinessSettingDefinition(DineInReservationDepositAmount, 100_000, 0, 100_000_000, "currency", "Tiền cọc đặt bàn (một lượt hoặc mỗi khách)"),
            new BusinessSettingDefinition(DineInReservationDepositOnBillEnabled, 1, 0, 1, "flag", "Trừ cọc vào hóa đơn bàn khi khách đến ăn"),
            new BusinessSettingDefinition(DineInReservationDepositPayMinutes, 30, 5, 1440, "minutes", "Hạn trả cọc sau khi quán xác nhận (quá hạn tự hủy)"),
            new BusinessSettingDefinition(DineInReservationFreeCancelHours, 24, 0, 720, "hours", "Hủy trước giờ hẹn bao nhiêu giờ thì được hoàn cọc"),
            new BusinessSettingDefinition(DineInSplitEvenlyEnabled, 1, 0, 1, "flag", "Cho phép chia đều một hóa đơn bàn cho nhiều người (0 = không hỗ trợ)"),
            new BusinessSettingDefinition(DineInSplitRoundingStep, 1, 1, 1_000_000, "currency", "Bước làm tròn mỗi phần khi chia đều (phần dư dồn vào phần cuối)"),
            new BusinessSettingDefinition(DineInSplitCancelAfterPaymentEnabled, 0, 0, 1, "flag", "Cho quản lý hủy chia đều khi đã có phần thanh toán (hoàn qua sổ hoàn)"),
            new BusinessSettingDefinition(UnpaidOnlineOrderTimeoutMinutes, 60, 5, 7 * 24 * 60, "minutes",
                "Thời hạn thanh toán online trước khi đơn bị hủy tự động"),
            new BusinessSettingDefinition(AfterSalesRequestWindowDays, 15, 1, 90, "days",
                "Thời hạn mở yêu cầu trả/đổi sau khi giao thành công (đơn online)"),
            new BusinessSettingDefinition(AfterSalesStoreRequestWindowDays, 15, 1, 90, "days",
                "Thời hạn mở yêu cầu trả/đổi của đơn mua tại cửa hàng, tính từ lúc khách nhận hàng tại quầy"),
            new BusinessSettingDefinition(AfterSalesReturnHandoverDays, 6, 1, 30, "days",
                "Thời hạn bàn giao hàng trả cho đơn vị vận chuyển sau khi yêu cầu được duyệt"),
            new BusinessSettingDefinition(AfterSalesChangeOfMindWindowDays, 7, 0, 90, "days",
                "Thời hạn trả hàng vì đổi ý / không giống hình (khách chịu phí gửi trả), tính từ lúc giao; 0 = không nhận loại trả này"),
            new BusinessSettingDefinition(AfterSalesExchangeScope, 2, 0, 2, "mode",
                "Phạm vi hàng được đổi sang: 0 = phân loại khác của cùng sản phẩm, 1 = sản phẩm cùng danh mục, 2 = sản phẩm bất kỳ"),
            new BusinessSettingDefinition(AfterSalesChangeOfMindExchangeShipping, 2, 0, 2, "mode",
                "Phí ship khi đổi hàng vì đổi ý: 0 = shop chịu, 1 = khách chịu chiều gửi hàng về, 2 = khách chịu cả hai chiều (trả trước khi mua nhãn)"),
            new BusinessSettingDefinition(AfterSalesExchangeShippingPricing, 0, 0, 1, "mode",
                "Phí gửi hàng đổi khách trả: 0 = giá đã báo là giá chốt (lệch nhỏ shop chịu, ghi sổ chênh lệch), 1 = theo phí thật (khách bù / được hoàn phần lệch)"),
            new BusinessSettingDefinition(AfterSalesShippingVarianceTolerancePercent, 10, 0, 100, "percent",
                "Ngưỡng an toàn của giá chốt: nhãn thật vượt giá đã báo quá % này thì phải Admin duyệt mới mua được"),
            new BusinessSettingDefinition(AfterSalesExchangeQuoteValidHours, 24, 1, 168, "hours",
                "Hiệu lực báo phí gửi hàng đổi: quá hạn mà khách chưa thanh toán thì báo giá lại khi khách mở link"),
            new BusinessSettingDefinition(LoyaltyMoneyPerPoint, 10_000, 1, 100_000_000, "currency",
                "Số tiền hàng khách đã trả (không gồm phí ship) để được 1 điểm hạng thành viên"),
            new BusinessSettingDefinition(LoyaltyRedeemEnabled, 1, 0, 1, "flag",
                "Cho phép khách dùng điểm để giảm giá khi đặt hàng (1 = bật, 0 = tắt)"),
            new BusinessSettingDefinition(LoyaltyPointValue, 100, 1, 1_000_000, "currency",
                "Giá trị quy đổi: 1 điểm = bao nhiêu tiền (VNĐ) khi dùng để giảm giá"),
            new BusinessSettingDefinition(LoyaltyMaxRedeemPercent, 50, 1, 100, "percent",
                "Giảm tối đa bằng điểm, tính trên tiền sản phẩm sau khuyến mại và voucher (%)"),
            new BusinessSettingDefinition(LoyaltyMinRedeemPoints, 10, 1, 1_000_000, "points",
                "Số điểm tối thiểu mỗi lần sử dụng"),
            new BusinessSettingDefinition(LoyaltyRedeemOrder, 0, 0, 0, "fixed",
                "Thứ tự áp dụng điểm: sau khuyến mại và voucher (cố định)"),
            new BusinessSettingDefinition(LoyaltyPointExpiryReminderDays, 7, 0, 60, "days",
                "Nhắc khách trước khi điểm hết hạn bao nhiêu ngày; 0 = không nhắc"),
            new BusinessSettingDefinition(LoyaltyPointLifetimeMonths, 12, 0, 120, "months",
                "Thời hạn điểm thưởng (tháng, tính từ lúc cộng; áp cho điểm cộng sau khi đổi); 0 = không hết hạn"),
            new BusinessSettingDefinition(LoyaltyRankExpiryReminderDays, 7, 0, 60, "days",
                "Nhắc khách trước khi hết kỳ hạng thành viên (khi sẽ xuống / mất hạng); 0 = không nhắc"),
            new BusinessSettingDefinition(InvoiceVatRatePercent, 10, 0, 20, "percent",
                "Thuế suất VAT áp khi lập hóa đơn điện tử (giá bán đã gồm thuế); cần kế toán xác nhận"),
            new BusinessSettingDefinition(InvoiceManualAdjustmentReminderHours, 24, 0, 168, "hours",
                "Nhắc lại kế toán mỗi bao nhiêu giờ khi hóa đơn điều chỉnh / thay thế phải làm tay chưa xong; 0 = không nhắc"),
            new BusinessSettingDefinition(AccountDeletionGraceDays, 30, 0, 90, "days",
                "Thời gian chờ trước khi xóa tài khoản theo yêu cầu của khách (đăng nhập lại để hủy); 0 = xóa ngay"),
            new BusinessSettingDefinition(PosCashierManualDiscountMaxPercent, 0, 0, 100, "percent",
                "Thu ngân tự giảm giá tay tối đa bao nhiêu % tiền hàng (sau khuyến mại); vượt mức cần quản lý cửa hàng; 0 = chỉ quản lý"),
            new BusinessSettingDefinition(PosManualTransferCashierConfirmEnabled, 0, 0, 1, "flag",
                "Thu ngân tự xác nhận chuyển khoản tay khi hệ thống chưa thấy giao dịch ngân hàng khớp (0 = cần quản lý)"),
            new BusinessSettingDefinition(PosSplitPaymentEnabled, 1, 0, 1, "flag",
                "Cho phép trả một đơn tại quầy / hóa đơn bàn bằng nhiều phần (tiền mặt + chuyển khoản…) (1 = bật, 0 = mỗi đơn một phương thức)"),
            new BusinessSettingDefinition(FoodHolidaySurchargeEnabled, 0, 0, 1, "flag",
                "POS F&B: bật phụ phí ngày lễ cho đơn tại cửa hàng theo lịch ngày lễ (1 = bật, 0 = tắt)"),
            new BusinessSettingDefinition(FoodExtraServiceFeeEnabled, 0, 0, 1, "flag",
                "POS F&B: cho phép thêm phí phục vụ thêm vào đơn tại cửa hàng khi khách đồng ý (1 = bật, 0 = tắt)"),
            new BusinessSettingDefinition(FoodExtraServiceFeeMaxPercent, 10, 1, 50, "percent",
                "Phí phục vụ thêm tối đa bao nhiêu % tiền hàng (sau khuyến mại / giảm giá)"),
            new BusinessSettingDefinition(FoodExtraServiceFeeCashierMaxPercent, 0, 0, 50, "percent",
                "Thu ngân tự thêm phí phục vụ thêm tối đa bao nhiêu %; vượt mức cần quản lý cửa hàng; 0 = chỉ quản lý"),
            new BusinessSettingDefinition(InventoryDefaultReorderPoint, 5, 0, 1_000_000, "units",
                "Ngưỡng tồn tối thiểu mặc định (bán được ≤ ngưỡng = sắp hết) khi variant / sản phẩm không có ngưỡng riêng; 0 = không cảnh báo"),
            new BusinessSettingDefinition(InventoryLowStockAlertsEnabled, 1, 0, 1, "flag",
                "Bật / tắt cảnh báo hàng chạm ngưỡng tồn tối thiểu cho toàn hệ thống (danh sách hàng sắp hết vẫn xem được)"),
            new BusinessSettingDefinition(PosReplacementPickupWaitDays, 14, 1, 90, "days",
                "Phiếu hẹn nhận hàng đổi tại cửa hàng: chờ hàng về tối đa bao nhiêu ngày; quá hạn → giao tới địa chỉ khách (nếu có) hoặc Admin xử lý"),
            new BusinessSettingDefinition(PosReplacementPickupHoldDays, 7, 1, 30, "days",
                "Phiếu hẹn nhận hàng đổi: giữ hàng chờ khách tới tối đa bao nhiêu ngày sau khi báo có hàng"),
            new BusinessSettingDefinition(PickupOnlineEnabled, 1, 0, 1, "flag",
                "Đơn online cho chọn thêm nhận tại cửa hàng (1 = giao tận nơi + nhận tại cửa hàng, 0 = chỉ giao tận nơi). Hàng chỉ còn ở cửa hàng không bán online"),
            new BusinessSettingDefinition(CodMaxOrderAmount, 5_000_000, 0, 2_000_000_000, "currency",
                "Thanh toán khi nhận hàng (COD): tổng đơn tối đa được chọn COD; lớn hơn phải trả trước (0 = không giới hạn)"),
            new BusinessSettingDefinition(CodRefusalLimit, 2, 0, 100, "count",
                "COD: khách có từng ấy đơn COD bị hoàn vì không nhận hàng (trong số ngày bên dưới) thì chỉ được trả trước (0 = không chặn)"),
            new BusinessSettingDefinition(CodFeeFixed, 0, 0, 1_000_000, "currency",
                "COD: phí thu hộ khách trả, phần cố định mỗi đơn (0 cùng phần ‰ bằng 0 = shop chịu phí thu hộ)"),
            new BusinessSettingDefinition(CodFeePerMille, 0, 0, 100, "permille",
                "COD: phí thu hộ khách trả, phần theo ‰ tổng đơn (5 = 0,5%); không hoàn khi trả hàng"),
            new BusinessSettingDefinition(CodRefusalWindowDays, 180, 1, 3650, "days",
                "COD: đếm số đơn bị hoàn vì khách không nhận trong bao nhiêu ngày gần nhất"),
            new BusinessSettingDefinition(PickupHoldDays, 3, 1, 30, "days",
                "Đơn online nhận tại cửa hàng ĐÃ TRẢ TRƯỚC: giữ hàng tối đa bao nhiêu ngày sau khi sẵn sàng; quá hạn → hủy đơn, hoàn đủ"),
            new BusinessSettingDefinition(PickupUnpaidHoldDays, 1, 1, 30, "days",
                "Đơn online nhận tại cửa hàng TRẢ KHI NHẬN: giữ hàng tối đa bao nhiêu ngày sau khi sẵn sàng; quá hạn → hủy đơn, nhả hàng"),
            new BusinessSettingDefinition(RefundsAutoPayoutEnabled, 0, 0, 1, "flag",
                "Tự động chuyển khoản hoàn tiền cho khách qua nhà cung cấp chi hộ (1 = bật, 0 = Admin tự chuyển rồi xác nhận)"),
            new BusinessSettingDefinition(RefundsAutoPayoutMaxAmount, 2_000_000, 0, 1_000_000_000, "currency",
                "Khoản hoàn chuyển khoản tối đa quản lý cửa hàng tự duyệt; lớn hơn → chờ Admin duyệt"),
            new BusinessSettingDefinition(RefundsAutoPayoutDailyLimit, 20_000_000, 0, 2_000_000_000, "currency",
                "Tổng tiền chuyển hoàn tự động tối đa mỗi ngày; vượt → giữ lại, báo Admin"),
            new BusinessSettingDefinition(InvoiceRevenueAlertPercent, 90, 50, 99, "percent",
                "Hộ kinh doanh khai doanh thu dưới 1 tỷ / năm: báo Admin + kế toán khi doanh thu năm đạt bao nhiêu % ngưỡng (và khi vượt 1 tỷ)"),
            new BusinessSettingDefinition(PosBackInStockWaitDays, 30, 1, 180, "days",
                "Phiếu báo khi có hàng tại cửa hàng: chờ tối đa bao nhiêu ngày, quá hạn thì hết hiệu lực"),
            new BusinessSettingDefinition(PosIncomingTransitDays, 3, 1, 30, "days",
                "Hàng điều chuyển đang trên đường chưa có ngày dự kiến: quầy gợi ý hẹn khách sau bao nhiêu ngày"),
            new BusinessSettingDefinition(PickupReminderHoursBefore, 12, 0, 168, "hours",
                "Đơn online nhận tại cửa hàng: nhắc khách tới lấy hàng bao nhiêu giờ trước khi hết hạn giữ; 0 = không nhắc"),
            new BusinessSettingDefinition(PosTransferWaitMinutes, 15, 1, 120, "minutes",
                "Chờ khách chuyển khoản tại quầy tối đa bao nhiêu phút; hết hạn → hủy yêu cầu và trả hàng đang giữ"),
            new BusinessSettingDefinition(PosShiftCashVarianceLimit, 50_000, 0, 10_000_000, "currency",
                "Chênh lệch tiền mặt cuối ca (thừa hoặc thiếu) tối đa không cần quản lý cửa hàng duyệt"),
            new BusinessSettingDefinition(AccountDeletionReminderDays, 3, 0, 30, "days",
                "Nhắc khách bao nhiêu ngày trước khi xóa tài khoản theo yêu cầu (đăng nhập để hủy); 0 = không nhắc"),
            new BusinessSettingDefinition(PurchasingQuickPurchaseReviewAmount, 2_000_000, 0, 1_000_000_000, "currency",
                "Phiếu mua nhanh (đi chợ) có tổng tiền lớn hơn mức này: vẫn nhập kho ngay nhưng chờ Admin duyệt; 0 = không cần duyệt"),
            new BusinessSettingDefinition(PurchasingAdvanceReminderDays, 7, 0, 90, "days",
                "Khoản tiền ứng đi chợ chưa hoàn quá bao nhiêu ngày thì nhắc Admin + người phụ trách kho (nhắc lại mỗi chừng ấy ngày); 0 = không nhắc"),
            new BusinessSettingDefinition(InventoryLotTrackingEnabled, 0, 0, 1, "flag", "Quản lý lô + hạn sử dụng (0 = không dùng lô, kho như cũ)"),
            new BusinessSettingDefinition(InventoryExpiryAlertDays, 3, 0, 60, "days", "Cảnh báo lô sắp hết hạn trong N ngày"),
            new BusinessSettingDefinition(InventoryStocktakeAdminApprovalAmount, 1_000_000, 0, 1_000_000_000, "currency",
                "Phiếu kiểm kê có tổng chênh lệch (thiếu + thừa, theo giá vốn) lớn hơn mức này: chỉ Admin duyệt; 0 = quản lý kho / cửa hàng duyệt mọi phiếu"),
            new BusinessSettingDefinition(PosStaffExceptionRateMultiplierPercent, 200, 100, 1000, "percent",
                "Báo cáo ngoại lệ theo nhân viên: gắn cờ khi tỷ lệ một loại (lần / đơn bán) vượt bao nhiêu % tỷ lệ chung của cửa hàng"),
            new BusinessSettingDefinition(PosStaffExceptionMinCount, 3, 1, 1000, "count",
                "Báo cáo ngoại lệ theo nhân viên: số lần tối thiểu của một loại mới gắn cờ (tránh cờ do quá ít dữ liệu)"),
            new BusinessSettingDefinition(FoodShiftStocktakeRequired, 0, 0, 1, "flag",
                "Đóng ca bán cần phiếu kiểm kê cuối ca đã nộp (hàng \"đếm mỗi ca\" của kho cửa hàng); 0 = không bắt buộc"),
            new BusinessSettingDefinition(FoodLowPortionsDefault, 5, 0, 10_000, "portions",
                "Món làm khi gọi còn làm được bao nhiêu phần trở xuống thì cảnh báo quầy + người phụ trách kho cửa hàng (món / sản phẩm có ngưỡng riêng thì dùng ngưỡng riêng); 0 = không cảnh báo"),
            new BusinessSettingDefinition(PackingRequireScanBeforeConfirm, 0, 0, 1, "flag",
                "1 = kho phải quét mã đủ mọi sản phẩm trong kiện trước khi xác nhận đóng gói"),
            new BusinessSettingDefinition(ShippingPickupDelayAlertHours, 24, 0, 720, "hours",
                "Đã mua nhãn vận chuyển quá bao nhiêu giờ mà hãng chưa lấy hàng thì báo kho + Admin (một lần mỗi nhãn); 0 = không báo"),
            new BusinessSettingDefinition(ShippingFailedDeliveryReminderHours, 24, 0, 720, "hours",
                "Đơn giao thất bại quá bao nhiêu giờ mà chưa ai yêu cầu giao lại / cho hoàn / nhận hàng hoàn thì nhắc kho + Admin; 0 = không nhắc"),
            new BusinessSettingDefinition(ShippingRefusedDeliveryReturnFee, 0, 0, 10_000_000, "currency",
                "Khách từ chối nhận hàng (lỗi phía khách): phí hoàn trừ vào tiền hàng hoàn lại; phí ship lượt giao không hoàn"),
            new BusinessSettingDefinition(PosOfflineMaxHours, 12, 1, 72, "hours",
                "Gói dữ liệu offline của máy POS dùng được bao nhiêu giờ (hết hạn → máy khóa bán offline; bán sau hạn → ngoại lệ khi đồng bộ)"),
            new BusinessSettingDefinition(PosOfflineTransferVerifyDays, 3, 1, 30, "days",
                "Chuyển khoản bán offline chưa thấy tiền về sau số ngày này → báo quản lý cửa hàng (xác minh / thỏa thuận / ghi thất thu)"),
            new BusinessSettingDefinition(PosOfflineMaxAmount, 20_000_000, 0, 2_000_000_000, "currency",
                "Tổng tiền tối đa bán offline mỗi gói (vượt → máy khóa; đơn vượt khi đồng bộ → ngoại lệ cho quản lý)"),
            new BusinessSettingDefinition(ChatEnabled, 0, 0, 1, "flag", "Bật chat khách hàng với brand; mặc định tắt"),
            new BusinessSettingDefinition(ChatRetentionMonths, 24, 1, 120, "months", "Số tháng giữ nội dung và ảnh chat"),
            new BusinessSettingDefinition(ChatMessagesPerMinute, 30, 1, 120, "messages", "Tin nhắn tối đa mỗi người mỗi phút (mọi hội thoại)"),
            new BusinessSettingDefinition(ChatMaxImages, 5, 1, 5, "images", "Ảnh tối đa mỗi tin nhắn chat"),
            new BusinessSettingDefinition(ChatImageMaxMb, 5, 1, 5, "MB", "Dung lượng tối đa mỗi ảnh chat"),
            new BusinessSettingDefinition(ChatDownloadMinutes, 5, 1, 15, "minutes", "Thời hạn link ký để tải ảnh chat"),
            new BusinessSettingDefinition(ChatAutoReplyMinutes, 60, 1, 1440, "minutes", "Khoảng cách tối thiểu giữa hai tin tự động ngoài giờ"),
        }.ToDictionary(x => x.Key, StringComparer.Ordinal);
}

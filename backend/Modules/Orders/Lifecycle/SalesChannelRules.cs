// Khác biệt theo kênh bán gom ở một chỗ (design/pos.md §7): service hỏi luật này thay vì tự rẽ nhánh theo kênh.
public static class SalesChannelRules
{
    // R2 (user 2026-10-27): hạn yêu cầu đổi / trả tách riêng cho online và tại cửa hàng; snapshot vào
    // OrderItem.AfterSalesDeadline lúc item được giao (như trước)
    public static string AfterSalesRequestWindowKey(SalesChannel channel) => channel switch
    {
        SalesChannel.Store => BusinessSettingKeys.AfterSalesStoreRequestWindowDays,
        _ => BusinessSettingKeys.AfterSalesRequestWindowDays
    };
}

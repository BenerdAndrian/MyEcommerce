// Giới hạn parcel thường (ParcelSystemConfig, admin chỉnh): vượt bất kỳ giới hạn nào là phải tách / quá khổ.
// Một nơi duy nhất cho ParcelSplitter (ước tính lúc checkout) và PackingService (kho sửa parcel / nhập spec).
public static class ParcelLimitRules
{
    public static bool ExceedsLimits(
        decimal height,
        decimal weight,
        decimal length,
        decimal width,
        ParcelSystemConfig config)
    {
        return height > config.MaxParcelHeight
            || weight > config.MaxParcelWeight
            || length > config.MaxParcelLength
            || width > config.MaxParcelWidth
            // Tổng 3 chiều (dài + rộng + cao); 0 = không giới hạn
            || (config.MaxParcelDimensionSum > 0 &&
                length + width + height > config.MaxParcelDimensionSum);
    }
}

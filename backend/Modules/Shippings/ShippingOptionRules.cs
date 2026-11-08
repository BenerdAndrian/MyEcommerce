// Luật thuần cho các lựa chọn giao hàng ở checkout
public static class ShippingOptionRules
{
    // "Giao nhanh" chỉ có nghĩa khi đến sớm hơn "Tiết kiệm": không có "Tiết kiệm" → vẫn hiện;
    // cùng số ngày hoặc không biết số ngày → không hiện (hai lựa chọn giống nhau làm khách khó chọn)
    public static bool OfferFastest(int? economyDays, int? fastestDays, bool hasEconomy) =>
        !hasEconomy || (fastestDays is int fast && economyDays is int economy && fast < economy);
}

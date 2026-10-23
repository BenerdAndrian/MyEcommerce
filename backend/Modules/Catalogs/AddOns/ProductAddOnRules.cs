// Luật thuần của add-on (user duyệt 2026-10-23, design/product-addons.md): kiểm định nghĩa, giá, số lần tính phí,
// lựa chọn của khách, vật tư cần dùng. Mọi nơi (admin, giỏ, checkout, đặt hàng) gọi các hàm này — một luật, một chỗ.
public static class ProductAddOnRules
{
    public const int MaxText = 200;

    public sealed record Definition(
        string? Name, string? Description, decimal Price, AddOnInputType InputType, int? MaxTextLength, AddOnPricingBasis PricingBasis,
        int? ProductId, int? CategoryId, int? MaterialVariantId, int MaterialQuantity,
        IReadOnlyCollection<(string? Label, decimal Price, bool IsActive)> Choices);

    // Lỗi tiếng Việt của định nghĩa add-on; null = hợp lệ
    public static string? ValidateDefinition(Definition d)
    {
        if (string.IsNullOrWhiteSpace(d.Name) || d.Name.Trim().Length > 100)
            return "Tên add-on bắt buộc, tối đa 100 ký tự.";
        if (d.Description?.Trim().Length > 500)
            return "Mô tả add-on tối đa 500 ký tự.";
        if ((d.ProductId == null) == (d.CategoryId == null))
            return "Add-on phải gắn với đúng một sản phẩm hoặc một danh mục.";
        if (d.Price < 0)
            return "Giá add-on không được âm.";
        if (!Enum.IsDefined(d.InputType) || !Enum.IsDefined(d.PricingBasis))
            return "Loại add-on không hợp lệ.";
        if (d.InputType == AddOnInputType.Text && d.MaxTextLength is not (>= 1 and <= MaxText))
            return $"Add-on nhập chữ cần độ dài tối đa từ 1 đến {MaxText} ký tự.";
        if (d.InputType == AddOnInputType.Choice)
        {
            if (!d.Choices.Any(c => c.IsActive))
                return "Add-on dạng lựa chọn cần ít nhất một lựa chọn đang bật.";
            if (d.Choices.Any(c => string.IsNullOrWhiteSpace(c.Label) || c.Label.Trim().Length > 100))
                return "Tên lựa chọn bắt buộc, tối đa 100 ký tự.";
            if (d.Choices.Any(c => c.Price < 0))
                return "Giá lựa chọn không được âm.";
            if (d.Choices.Select(c => c.Label!.Trim().ToUpperInvariant()).Distinct().Count() != d.Choices.Count)
                return "Tên lựa chọn bị trùng.";
        }
        else if (d.Choices.Count > 0)
        {
            return "Chỉ add-on dạng lựa chọn mới có danh sách lựa chọn.";
        }
        if (d.MaterialVariantId != null && d.MaterialQuantity < 1)
            return "Số vật tư tiêu hao mỗi lần phải từ 1.";
        return null;
    }

    // Số lần tính phí cho dòng có `quantity` đơn vị
    public static int ChargeQuantity(AddOnPricingBasis basis, int quantity) =>
        basis == AddOnPricingBasis.PerLine ? 1 : Math.Max(0, quantity);

    // Tiền add-on của dòng: giá đầy đủ (không khuyến mại — D5) × số lần tính phí
    public static decimal Amount(decimal unitPrice, AddOnPricingBasis basis, int quantity) =>
        unitPrice * ChargeQuantity(basis, quantity);

    // Vật tư cần cho dòng (0 nếu add-on không dùng vật tư)
    public static int MaterialNeeded(int? materialVariantId, int materialQuantity, AddOnPricingBasis basis, int quantity) =>
        materialVariantId == null ? 0 : materialQuantity * ChargeQuantity(basis, quantity);

    // Lựa chọn của khách cho một add-on: lỗi tiếng Việt hoặc null. choiceIsActive = null khi không tìm thấy lựa chọn.
    public static string? ValidateSelection(AddOnInputType inputType, int? maxTextLength, int? choiceId, bool? choiceIsActive, string? text)
    {
        switch (inputType)
        {
            case AddOnInputType.Text:
                if (string.IsNullOrWhiteSpace(text))
                    return "Vui lòng nhập nội dung cho add-on.";
                if (text.Trim().Length > (maxTextLength ?? MaxText))
                    return $"Nội dung add-on tối đa {maxTextLength ?? MaxText} ký tự.";
                return choiceId == null ? null : "Add-on này không có lựa chọn.";
            case AddOnInputType.Choice:
                if (choiceId == null || choiceIsActive != true)
                    return "Vui lòng chọn một lựa chọn hợp lệ cho add-on.";
                return string.IsNullOrEmpty(text) ? null : "Add-on này không nhận nội dung nhập.";
            default:
                return choiceId == null && string.IsNullOrEmpty(text) ? null : "Add-on này không nhận lựa chọn hay nội dung nhập.";
        }
    }
}

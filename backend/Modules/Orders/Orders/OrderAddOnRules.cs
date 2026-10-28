using es;

// Add-on trên đơn — một chỗ cho mọi kênh bán (đặt online, bán tại quầy): bản chụp add-on lên dòng đơn, dòng vật tư giá 0 gắn
// dòng cha. Kiểm + tính tiền add-on vẫn ở IAddOnSelectionResolver (giỏ, checkout, đặt hàng, quầy cùng gọi).
internal static class OrderAddOnRules
{
    // Bản chụp add-on lên dòng đơn (đổi add-on sau này không đổi đơn cũ)
    public static OrderItemAddOn ToOrderItemAddOn(CheckoutItemAddOn x) => new()
    {
        AddOnId = x.AddOnId,
        ChoiceId = x.ChoiceId,
        Name = x.Name,
        ChoiceLabel = x.ChoiceLabel,
        Text = x.Text,
        UnitPrice = x.UnitPrice,
        ChargeQuantity = x.ChargeQuantity,
        Amount = x.Amount,
        IsRefundable = x.IsRefundable,
        IsPersonalised = x.IsPersonalised,
        MaterialVariantId = x.MaterialVariantId,
        MaterialQuantity = x.MaterialQuantity
    };

    // Dòng vật tư (giấy gói, ruy băng…): giá 0, gắn dòng cha, xuất kho như hàng thường; hóa đơn không tách dòng (đã trong tiền add-on)
    public static OrderItem NewMaterialItem(OrderItem parent, int materialVariantId, int quantity, int warehouseId) => new()
    {
        ProductVariantID = materialVariantId,
        Quantity = quantity,
        UnitPrice = 0m,
        IsAddOnMaterial = true,
        AddOnParent = parent,
        WarehouseId = warehouseId
    };

    // Vật tư cần theo (dòng cha, vật tư), cộng các add-on cùng vật tư
    public static List<(int ParentVariantId, int MaterialVariantId, int Quantity)> MaterialNeeds(
        IReadOnlyDictionary<int, List<CheckoutItemAddOn>> addOnsByVariant) =>
        addOnsByVariant
            .SelectMany(line => line.Value
                .Where(x => x.MaterialVariantId != null && x.MaterialQuantity > 0)
                .Select(x => (Parent: line.Key, Material: x.MaterialVariantId!.Value, x.MaterialQuantity)))
            .GroupBy(x => (x.Parent, x.Material))
            .Select(g => (g.Key.Parent, g.Key.Material, g.Sum(x => x.MaterialQuantity)))
            .ToList();
}

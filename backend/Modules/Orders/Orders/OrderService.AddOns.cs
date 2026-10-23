using es;

// Add-on phase 2 (s15r, design/product-addons.md): đặt hàng kiểm lại add-on theo DB, chụp vào OrderItemAddOn; vật tư add-on
// (giấy gói, ruy băng…) là dòng giá 0 lấy từ tồn kho thật của kho giao dòng cha, giữ/xuất/hủy như quà tặng.
// Khác quà: vật tư là BẮT BUỘC — không kho nào đủ → 400 (không bỏ âm thầm như quà).
public partial class OrderService
{
    internal sealed record MaterialRequest(int MaterialVariantId, int Quantity, int ParentVariantId);

    internal sealed record MaterialAllocation(MaterialRequest Request, int WarehouseId);

    internal const string MaterialOutOfStockMessage =
        "Vật tư của add-on (giấy gói, ruy băng…) không còn đủ ở kho giao hàng. Vui lòng bỏ add-on đó hoặc checkout lại.";

    // Không tin phiên: kiểm + tính lại add-on của từng dòng theo DB; tiền mỗi dòng phải khớp phiên (Admin đổi giá → checkout lại)
    private async Task<Dictionary<int, List<CheckoutItemAddOn>>> ResolveSessionAddOnsAsync(CheckoutSession session)
    {
        var result = new Dictionary<int, List<CheckoutItemAddOn>>();

        foreach (var item in session.CheckoutItems.Where(x => x.AddOns.Count > 0))
        {
            var resolved = await _addOnResolver.ResolveAsync(
                item.ProductId,
                item.Quantity,
                item.AddOns
                    .Select(x => new AddOnSelectionInput { AddOnId = x.AddOnId, ChoiceId = x.ChoiceId, Text = x.Text })
                    .ToList());

            EnsureSameAmount(resolved.Sum(x => x.Amount), item.AddOnAmount);
            result[item.ProductVariantId] = resolved;
        }

        return result;
    }

    // Vật tư cần theo (dòng cha, vật tư)
    internal static List<MaterialRequest> CollectMaterialRequests(Dictionary<int, List<CheckoutItemAddOn>> addOnsByVariant) =>
        addOnsByVariant
            .SelectMany(line => line.Value
                .Where(x => x.MaterialVariantId != null && x.MaterialQuantity > 0)
                .Select(x => (Parent: line.Key, Material: x.MaterialVariantId!.Value, x.MaterialQuantity)))
            .GroupBy(x => (x.Parent, x.Material))
            .Select(g => new MaterialRequest(g.Key.Material, g.Sum(x => x.MaterialQuantity), g.Key.Parent))
            .ToList();

    // Đổi địa chỉ: vật tư đã có trên đơn được phân bổ lại theo kho mới
    internal static List<MaterialRequest> MaterialRequestsOf(Order order) =>
        order.OrderItems
            .Where(x => x.IsAddOnMaterial && x.AddOnParent != null)
            .Select(x => new MaterialRequest(x.ProductVariantID, x.Quantity, x.AddOnParent!.ProductVariantID))
            .ToList();

    private async Task<List<MaterialAllocation>> AllocateMaterialsAsync(List<MaterialRequest> requests, FulfillmentDraft draft)
    {
        if (requests.Count == 0)
            return [];

        var stocks = await _stockRepository.GetAllProductVariantStocks(
            requests.Select(x => x.MaterialVariantId).Distinct().ToList());

        return AllocateMaterials(requests, draft, stocks);
    }

    // Mỗi vật tư vào một kho đang giao đơn (ưu tiên kho giao dòng cha) còn đủ tồn sau phần đơn đã dùng; thiếu → 400
    internal static List<MaterialAllocation> AllocateMaterials(List<MaterialRequest> requests, FulfillmentDraft draft, List<Stock> stocks)
    {
        var used = UsedStock(draft);

        return requests
            .Select(request => new MaterialAllocation(
                request,
                PickWarehouse(request.MaterialVariantId, request.Quantity, request.ParentVariantId, draft, stocks, used)
                    ?? throw new BadRequestException(MaterialOutOfStockMessage)))
            .ToList();
    }

    // Dòng vật tư (giá 0) gắn với dòng cha; dùng lúc dựng đơn
    private static IEnumerable<OrderItem> BuildMaterialItems(List<MaterialAllocation> materials, List<OrderItem> lines) =>
        materials.Select(x => new OrderItem
        {
            ProductVariantID = x.Request.MaterialVariantId,
            Quantity = x.Request.Quantity,
            UnitPrice = 0m,
            IsAddOnMaterial = true,
            AddOnParent = lines.First(l => !l.IsFreeLine && l.ProductVariantID == x.Request.ParentVariantId),
            WarehouseId = x.WarehouseId
        });

    internal static void AttachMaterials(Order order, List<MaterialAllocation> materials)
    {
        foreach (var allocation in materials)
        {
            var item = order.OrderItems.First(x =>
                x.IsAddOnMaterial &&
                x.ProductVariantID == allocation.Request.MaterialVariantId &&
                x.AddOnParent?.ProductVariantID == allocation.Request.ParentVariantId);

            AttachExtraLine(order, item, allocation.WarehouseId, allocation.Request.Quantity, OrderWarehouseItemType.AddOnMaterial);
        }
    }

    // Bản chụp add-on lên dòng đơn (đổi add-on sau này không đổi đơn cũ)
    private static OrderItemAddOn ToOrderItemAddOn(CheckoutItemAddOn x) => new()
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
}

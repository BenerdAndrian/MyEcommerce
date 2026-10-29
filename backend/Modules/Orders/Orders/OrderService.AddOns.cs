using es;

// Add-on phase 2 (s15r, design/product-addons.md): đặt hàng kiểm lại add-on theo DB, chụp vào OrderItemAddOn; vật tư add-on
// (giấy gói, ruy băng…) là dòng giá 0 lấy từ tồn kho thật của kho giao dòng cha, giữ/xuất/hủy như quà tặng.
// Khác quà: vật tư là BẮT BUỘC — không kho nào đủ → 400 (không bỏ âm thầm như quà).
public partial class OrderService
{
    // s15v 1d-online: vật tư gắn DÒNG cha (một variant có thể nhiều dòng): ParentLine = vị trí dòng trong phiên khi đặt hàng;
    // Existing = dòng vật tư đã có trên đơn (đổi địa chỉ)
    internal sealed record MaterialRequest(int MaterialVariantId, int Quantity, int ParentVariantId, int ParentLine = -1, OrderItem? Existing = null);

    internal sealed record MaterialAllocation(MaterialRequest Request, int WarehouseId)
    {
        // Dòng vật tư đã tạo cho phân bổ này (BuildMaterialItems) — AttachMaterials gắn kho cho đúng dòng
        public OrderItem? Item { get; set; }
    }

    internal const string MaterialOutOfStockMessage =
        "Vật tư của add-on (giấy gói, ruy băng…) không còn đủ ở kho giao hàng. Vui lòng bỏ add-on đó hoặc checkout lại.";

    // Không tin phiên: kiểm + tính lại add-on của từng dòng theo DB; tiền mỗi dòng phải khớp phiên (Admin đổi giá → checkout lại)
    // Khóa kết quả = vị trí dòng trong phiên (1d-online: nhiều dòng / variant)
    private async Task<Dictionary<int, List<CheckoutItemAddOn>>> ResolveSessionAddOnsAsync(CheckoutSession session)
    {
        var result = new Dictionary<int, List<CheckoutItemAddOn>>();

        foreach (var (item, line) in session.CheckoutItems.Select((x, i) => (x, i)).Where(x => x.x.AddOns.Count > 0))
        {
            var resolved = await _addOnResolver.ResolveAsync(
                item.ProductId,
                item.Quantity,
                item.AddOns
                    .Select(x => new AddOnSelectionInput { AddOnId = x.AddOnId, ChoiceId = x.ChoiceId, Text = x.Text })
                    .ToList());

            EnsureSameAmount(resolved.Sum(x => x.Amount), item.AddOnAmount);
            result[line] = resolved;
        }

        return result;
    }

    // Vật tư cần theo (dòng cha, vật tư) — luật chung OrderAddOnRules.MaterialNeeds
    internal static List<MaterialRequest> CollectMaterialRequests(Dictionary<int, List<CheckoutItemAddOn>> addOnsByLine, IReadOnlyList<CheckoutItem> lines) =>
        OrderAddOnRules.MaterialNeeds(addOnsByLine)
            .Select(x => new MaterialRequest(x.MaterialVariantId, x.Quantity, lines[x.ParentVariantId].ProductVariantId, x.ParentVariantId))
            .ToList();

    // Đổi địa chỉ: vật tư đã có trên đơn được phân bổ lại theo kho mới
    internal static List<MaterialRequest> MaterialRequestsOf(Order order) =>
        order.OrderItems
            .Where(x => x.IsAddOnMaterial && x.AddOnParent != null)
            .Select(x => new MaterialRequest(x.ProductVariantID, x.Quantity, x.AddOnParent!.ProductVariantID, Existing: x))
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
        materials.Select(x => x.Item = OrderAddOnRules.NewMaterialItem(
            lines[x.Request.ParentLine], x.Request.MaterialVariantId, x.Request.Quantity, x.WarehouseId)).ToList();

    internal static void AttachMaterials(Order order, List<MaterialAllocation> materials)
    {
        foreach (var allocation in materials)
        {
            var item = allocation.Item ?? allocation.Request.Existing
                ?? throw new InvalidOperationException("Phân bổ vật tư chưa gắn dòng vật tư.");

            AttachExtraLine(order, item, allocation.WarehouseId, allocation.Request.Quantity, OrderWarehouseItemType.AddOnMaterial);
        }
    }
}

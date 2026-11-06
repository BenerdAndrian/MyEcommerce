using System.Linq.Expressions;

// Luật thuần: kho nào được nhận phân bổ đơn online (một chỗ cho phân bổ checkout / đổi địa chỉ / hỏa tốc / nhận tại cửa hàng).
// SF2 (design/store-fulfilment.md, user duyệt 2026-10-29): kho tổng, kho cửa hàng hay kho bất kỳ đều có công tắc riêng;
// shop chỉ bán online không phải làm gì (mặc định bật).
public static class WarehouseFulfilmentRules
{
    // Dạng biểu thức để lọc ngay trong truy vấn (CC1a: danh sách cửa hàng nhận tại chỗ)
    public static readonly Expression<Func<Warehouse, bool>> AcceptsOnlineOrders =
        warehouse => warehouse.IsActive && warehouse.AcceptsOnlineOrders;

    private static readonly Func<Warehouse, bool> Compiled = AcceptsOnlineOrders.Compile();

    public static bool CanFulfilOnlineOrders(Warehouse warehouse) => Compiled(warehouse);

    // Giao tận nơi từ kho: nhận đơn online VÀ có ít nhất một phương thức vận chuyển dùng được
    // (kho cửa hàng chỉ bán tại quầy / nhận tại chỗ không vào phương án giao hàng). Một luật cho phân bổ kho và trang sản phẩm.
    public static bool CanShipOnlineOrders(Warehouse warehouse, IReadOnlySet<int> warehousesWithShippingMethods) =>
        CanFulfilOnlineOrders(warehouse) && warehousesWithShippingMethods.Contains(warehouse.Id);
}

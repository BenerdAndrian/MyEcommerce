// Kết quả tính shipping đầy đủ cho một tập item: lựa chọn theo item (hiển thị/tính phí)
// + allocation gốc theo từng kiểu tối ưu + allocation hỏa tốc theo item (để tạo shipment khi đặt hàng)
public class ShippingPlan
{
    public List<ItemShippingOptionDto> ItemOptions { get; set; } = [];

    public List<BestWarehouseAllocation> BestAllocations { get; set; } = [];

    public List<SuperFastItemShippingOptionDto> SuperFastOptions { get; set; } = [];
}

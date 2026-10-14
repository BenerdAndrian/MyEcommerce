public class OrderItemAvailable
{
    public int ProductId{set;get;}
    public int productVariantId{set;get;}

    // Số lượng được phân bổ để giao từ warehouse này
    public int Quantity{set;get;}

    // Tồn kho khả dụng của warehouse (chỉ dùng khi tính phân bổ)
    public int AvailableQuantity{set;get;}

    public ParcelClassification Classification{set;get;}
}

using es;

public class OrderWarehouseItem : Entity
{
    public int OrderWarehouseId { get; set; }
    public virtual OrderWarehouse OrderWarehouse { get; set; }

    public int OrderItemId { get; set; }
    public int ProductVariantId{set;get;}
    public virtual OrderItem OrderItem { get; set; }
    public int CheckoutShippingDataId{set;get;}
    public virtual CheckoutShippingData CheckoutShippingData{set;get;}
    // Phí ship sau reward / số lượng (khách đã trả)
    public decimal CheckoutShippingRatePerUnit{set;get;}
    // Tổng phần phí ship được chia cho item này (trước reward) và phần giảm của reward
    public decimal CheckoutShippingFee{set;get;}
    public decimal CheckoutShippingDiscount{set;get;}
    public ShippingMethodType CheckoutShippingType{set;get;}
    public int Quantity { get; set; }

    public OrderWarehouseItemType Type { get; set; }

    public int? ParentOrderWarehouseItemId { get; set; }
    public virtual OrderWarehouseItem ParentOrderWarehouseItem { get; set; }
}
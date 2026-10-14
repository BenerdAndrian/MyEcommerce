public class ItemShippingOptionDto
{
    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }

    public bool IsSplitShipment { get; set; }
    
    //sp bị chia ra theo các shipment của một wh
    public List<ItemShipmentDto> Shipments { get; set; } = [];

    //shipment tổng hợp của 1 sp ở 1 allocation
    public List<ItemShippingMethodDto> ShippingMethods { get; set; } = [];
}

public class ItemShippingMethodDto
{
    public ShippingMethodType Method { get; set; }

    // Phần phí của item trong các shipment chứa nó (đã quy đổi sang tiền tệ của order)
    public decimal TotalShippingFee { get; set; }
    // Phí sau mọi giảm phí ship (reward cấp item rồi freeship cấp đơn)
    public decimal TotalPromotionAppliedShippingFee{set;get;}
    // Phần giảm của promotion shipping cấp đơn phân bổ cho item (policy 5.2; chỉ method đang chọn)
    public decimal OrderShippingDiscount { get; set; }

    public string Currency { get; set; } = string.Empty;

    public int? MaxDeliveryDays { get; set; }

    public DateTime? DeliveryDate { get; set; }

    public bool DeliveryDateGuaranteed { get; set; }
    public bool IsSelected { get; set; } = false;
}
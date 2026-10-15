

public class FulfillmentParcel
{
    public WarehouseResponseDto Warehouse { get; set; } = null!;

    public List<OrderItemAvailable> Items { get; set; } = [];

    public List<ParcelFullfillment> Parcels { get; set; } = [];
    public ShippingRateResponse ShippingReponse{set;get;} 
}

public class ParcelFullfillment
{
    public int ParcelId{set;get;}
    public ParcelClassification Classification{set;get;}
    public ParcelSpecDto ParcelSpecDto{set;get;} = null!;
    public List<FulfillmentItem> Items{set;get;} = [];
}

public class FulfillmentItem
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }

    // Cân nặng 1 đơn vị theo PackagingSpec (gram): trọng số chia phí ship của shipment
    public decimal UnitWeight { get; set; }
}

public class ParcelSpecDto
{
    public decimal TotalWeight { get; set; }
    public decimal Height { get; set; }
    public decimal Width { get; set; }
    public decimal Length { get; set; }

    // Giá trị khai báo bảo hiểm của kiện (tiền tệ đơn hàng); null = không mua bảo hiểm.
    // Báo giá và label dùng cùng giá trị để phí khách trả = phí carrier thu.
    public decimal? DeclaredValue { get; set; }
}

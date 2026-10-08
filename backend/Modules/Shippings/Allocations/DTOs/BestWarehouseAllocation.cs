//một tổ hợp warehouse
public class BestWarehouseAllocation
{
    public ShippingOptimizationType OptimizeType{set;get;}
    public List<FulfillmentShipments> FulfillmentShipments{set;get;}=[];
}

//đại diện cho mỗi warehouse (gồm tổng shipping fee, max delivery, số shipment của một warehouse đó)
public class WarehouseAllocationEvaluation
{
    public List<FulfillmentShipments> FulfillmentShipments { get; set; }
        = new();

    public decimal TotalShippingCost { get; set; }

    public int? MaxDeliveryDays { get; set; }

    public int ShipmentCount { get; set; }
}
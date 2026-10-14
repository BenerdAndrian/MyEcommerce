// Trạng thái 1 shipment, tính từ các parcel bởi ShipmentStatusCalculator.
public enum OrderWarehouseShipmentStatus
{
    Packing,
    PackingConfirmed,
    LabelPurchased,
    PickedUp,
    InTransit,
    OutForDelivery,
    PartiallyDelivered,
    Delivered,
    PartiallyFailed,
    DeliveryFailed,
    PartiallyCancelled,
    Cancelled,
    PartiallyReturned,
    Returned,
}

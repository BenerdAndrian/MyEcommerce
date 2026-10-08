public enum ShipmentStatus
{
    //khi admin confirm order
    Packing,
    PackingConfirmed,
    //chờ carrier đến lấy hàng
    PickUpScheduled,
    
    PickedUp = 1,
    InTransit = 2,
    OutForDelivery = 3,
    Delivered = 4,
    DeliveryFailed = 5,
    Returned = 6,
    Cancelled = 7
}
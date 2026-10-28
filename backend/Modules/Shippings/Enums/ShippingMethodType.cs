//kiểu để chọn rate theo tiêu chí nào của một shipment cụ thể
public enum ShippingMethodType
{
    //tiết kiệm
    Economy,
    //hỏa tốc
    Superfast,
    //giao nhanh
    Fastest,
    Standard,
    NotClassiFied,
    // s15v CC1a (design/store-fulfilment.md §9): khách nhận tại cửa hàng — phí 0, không carrier, không label
    StorePickup
}
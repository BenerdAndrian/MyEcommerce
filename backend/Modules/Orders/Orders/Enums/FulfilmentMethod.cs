// s15v CC1a (design/store-fulfilment.md §1, §9): đơn đến tay khách bằng cách nào. Delivery = như trước (mặc định, mọi đơn cũ);
// StorePickup = khách nhận tại cửa hàng (module Stores; tắt module thì không chọn được).
public enum FulfilmentMethod
{
    Delivery = 0,
    StorePickup = 1
}

//[Flags] là một attribute trong C# dùng để nói rằng enum này được thiết kế để chứa nhiều giá trị cùng lúc
//ví dụ enum bthg chỉ có 1 giá trị tại 1 thời điểm, còn flag có thể là nhiều giá trị/kiểu tại cùng 1 thời điểm
// << phép dịch bit sang trái : 1<<1 là dịch bit sang trái 1 đơn vị, 1<<3 là dịch sang trái 3 đơn vị(0000 0001 -> 0000 1000)
// ví dụ affected property là Product | Pricing | promotion thì (0000 0001 + 0000 0010 +0000 0100 = 0000 0111)  dấu | là or
[Flags]
public enum CheckoutRebuildImpact
{
    None = 0,

    Product = 1 << 0,

    Pricing = 1 << 1,

    Promotion = 1 << 2,

    Voucher = 1 << 3,

    Coupon = 1 << 4,

    Inventory = 1 << 5,

    Allocation = 1 << 6,

    Parcel = 1 << 7,

    Shipment = 1 << 8,

    Shipping = 1 << 9,

    Payment = 1 << 10,

    Total = 1 << 11
}
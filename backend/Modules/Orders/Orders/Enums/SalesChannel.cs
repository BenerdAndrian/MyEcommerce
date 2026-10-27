// Kênh bán của đơn (POS, business rule 39): phân biệt đơn online / tại cửa hàng ở mọi danh sách, thống kê, báo cáo.
// Mặc định Online: shop không dùng module cửa hàng chỉ có đơn Online (đơn cũ trước cột này cũng là Online).
public enum SalesChannel
{
    Online = 0,
    Store = 1
}

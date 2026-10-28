// s15v CC1a: PUT api/checkout/{id}/fulfilment — giao tận nơi hoặc nhận tại cửa hàng
public class ChangeCheckoutFulfilmentRequest
{
    public FulfilmentMethod Method { get; set; }
    // Bắt buộc khi StorePickup (một cửa hàng trong GET api/checkout/{id}/pickup-stores)
    public int? StoreId { get; set; }
    // Người nhận tại quầy; bỏ trống = lấy từ địa chỉ mặc định của khách
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
}

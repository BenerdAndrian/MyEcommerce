
using System.ComponentModel.DataAnnotations;
using es;

public class CreateOrderDto
{
    // Snapshot thông tin giao hàng
    [Required(ErrorMessage = "tên người nhận hàng phải có")]
    public string ReceiverName { get; set; } = null!;
    [Phone]
    [Required(ErrorMessage = "số điện thoại là bắt buộc")]
    public string ReceiverPhone { get; set; } = null!;
    [Required(ErrorMessage = "phải có địa chỉ nhận hàng")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "địa chỉ giao hàng cần dài khoảng 2 - 100 ký tự")]
    public string ShippingAddress { get; set; } = null!;

    public string CountryName { get; set; } = null!;

    // Dùng cho quốc tế
    public string? StateProvince { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }

    // Dùng riêng cho Việt Nam
    public int? ProvinceID { get; set; }

    public int? WardID { get; set; }

    public int PaymentMethodId{set;get;}
    public int ShippingMethodId{set;get;}

    public List<OrderItemDto> Items { set; get; } = [];
}
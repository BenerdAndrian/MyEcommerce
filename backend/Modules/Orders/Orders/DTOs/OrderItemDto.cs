using System.ComponentModel.DataAnnotations;

public class OrderItemDto
{
    [Range(1, int.MaxValue)]
    public int ProductVariantId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }

    // s15r: add-on đổi quy cách đóng gói của dòng (báo giá ship dùng AddOnPackagingRules); rỗng = quy cách thường
    public List<int> PackagingAddOnIds { get; set; } = [];
}
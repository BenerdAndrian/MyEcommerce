public class AfterSaleImages : IImageEntity
{
    // Kho riêng tư (2026-11-07): tham chiếu để ký link xem; null = ảnh cũ lưu công khai (ImageUrl)
    [System.ComponentModel.DataAnnotations.MaxLength(30)]
    public string? ResourceType { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(30)]
    public string? DeliveryType { get; set; }
    public int AfterSaleId{set;get;}
    public virtual AfterSales AfterSale{set;get;}=null!;
}
using System.ComponentModel.DataAnnotations.Schema;

//bảng lưu lại thông tin id của provider map vào thực thể thực tế trong hệ thống của mình

[Table("OrderWarehouseShipmentParcelProviders")]
public class OrderWarehouseShipmentParcelProvider
{
    public int Id { get; set; }

    public int OrderWarehouseShipmentProviderId { get; set; }

    public int OrderWarehouseShipmentParcelId { get; set; }

    public string ExternalShipmentId { get; set; } = null!;

    public string? ExternalRateId { get; set; }

    public decimal? ActualRate { get; set; }

    public string? Currency { get; set; }

    public string? Carrier { get; set; }

    public string? Service { get; set; }

    public string? TrackingNumber { get; set; }

    public string? TrackingUrl { get; set; }

    public string? LabelUrl { get; set; }

    public virtual OrderWarehouseShipmentProvider
        OrderWarehouseShipmentProvider { get; set; } = null!;

    [ForeignKey(nameof(OrderWarehouseShipmentParcelId))]
    public virtual Parcel Parcel { get; set; } = null!;
}
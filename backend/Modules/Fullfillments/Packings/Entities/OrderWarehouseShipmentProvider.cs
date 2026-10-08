using System.ComponentModel.DataAnnotations.Schema;

//bảng lưu Id của hệ thống provider áp vào thực thể của hệ thống mình

[Table("OrderWarehouseShipmentProviders")]
public class OrderWarehouseShipmentProvider
{
    public int Id { get; set; }
    //id của thực thể của hệ thống
    public int OrderWarehouseShipmentId { get; set; }
    public virtual OrderWarehouseShipment OrderWarehouseShipment{set;get;}    
    //tên shipping provider
    public string Provider { get; set; } = null!;
    //id của order của hệ thống provider áp vô thực thể của hệ thống
    //dành cho lấy rates của multiparcel
    //(tiện cho webhook)
    public string? ExternalOrderId { get; set; } = null!;

    public ICollection<OrderWarehouseShipmentParcelProvider> Parcels { get; set; }
        = new List<OrderWarehouseShipmentParcelProvider>();
}
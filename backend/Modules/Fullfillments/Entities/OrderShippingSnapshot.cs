using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

//Jeans1 - size - M
//Jeans1 - color - white

[Table("OrderShippingSnapshots")]
//các thông tin snapshot của order (trừ promotion và allocation)
public class OrderShippingSnapshot : Entity
{
    public int OrderId { set; get; }
    public virtual Order Order{ set; get; } =null!;
    public int WarehouseId{set;get;}
    public virtual Warehouse Warehouse{set;get;} =null!;
    //thông tin snapshot shipping khi user place order
    public int ShipmentId{set;get;}
    public virtual EstimatedShipment Shipment{set;get;}=null!;
    public decimal ShippingRate { set; get; }
    public int ShippingMethodId { set; get; }
    public virtual ShippingMethod ShippingMethod { set; get; } = null!;
    public double? WarehouseLatitude { get; set; }
    public double? WarehouseLongitude { get; set; }
}
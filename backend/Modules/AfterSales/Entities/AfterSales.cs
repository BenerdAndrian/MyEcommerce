using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("AfterSales")]
public class AfterSales : Entity
{
    public int UserId{set;get;}
    public virtual User User{set;get;} = null!;
    public int OrderId { get; set; }
    public virtual Order Order{set;get;}=null!;
    
    public AfterSaleType AfterSaleType { get; set; }

    public ReturnReason? ReturnReason { get; set; }

    public ExchangeReason? ExchangeReason { get; set; }

    public string? Note { get; set; }

    public DateTime? InspectedAt { get; set; }

    public InspectionStatus InspectionStatus{set;get;}

    public InspectionReason InspectionReason{set;get;}
    public string? InspectionNote{set;get;}


    public AfterSalesItem Item { get; set; } =null!;
    public AfterSaleRequestStatus AfterSaleRequestStatus{set;get;}
    
    public AfterSalesExchangeItem? ExchangeItem { get; set; }

    public AfterSaleAddressSnapshot AfterSalePickUpAddressSnapshot{set;get;} =null!;
    
    public AfterSaleAddressSnapshot? AfterSaleDeliveryAddressSnapshot{set;get;}
    public int? OptedWarehouseId{set;get;}
    public virtual Warehouse? Warehouse{set;get;}
    public bool IsPriceGapProcessed{set;get;} = false;
    public decimal ReturnShipmentRate{set;get;}
    public DateTime RequestedAt{set;get;}

    public ICollection<AfterSaleShipment> AfterSaleShipments = new List<AfterSaleShipment>();
}
public class ReturnRequestModel
{
    public int OrderId{set;get;}
    public int OrderItemId{set;get;}
    public int ProductVariantId{set;get;}
    public int Quantity{set;get;}
    public ReturnReason Reason{set;get;}
    public string? Note{set;get;}
    public List<IFormFile> ImageFiles{set;get;}
     public int PickUpAddressId{set;get;}

}
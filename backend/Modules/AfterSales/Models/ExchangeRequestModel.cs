public class ExchangeRequestModel
{
    public ProductExchangeFrom ProductExchangeFrom{set;get;}
    public ProductExchangeTo ProductExchangeTo{set;get;}
    public ExchangeReason Reason{set;get;}
    public List<IFormFile>? ImageFiles{set;get;}
    public string? Note{set;get;}
    public int PickUpAddressId{set;get;}
    public int DeliveryAddressId{set;get;}
}

public class ProductExchangeFrom
{
    public int OrderId{set;get;}
    public int ProductVariantId{set;get;}
    public int Quantity{set;get;}
    
}

public class ProductExchangeTo
{
    public int ProductVariantId{set;get;}
    public int Quantity{set;get;}
    // s15t: add-on cho món thay thế (multipart: ProductExchangeTo.AddOns[0].AddOnId, …ChoiceId, …Text)
    public List<AddOnSelectionInput> AddOns{set;get;} = [];
    
}
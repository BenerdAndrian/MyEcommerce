public class ExchangeRequestModel
{
    public ProductExchangeFrom ProductExchangeFrom{set;get;}
    public ProductExchangeTo ProductExchangeTo{set;get;}
    public ExchangeReason Reason{set;get;}
    public List<IFormFile>? ImageFiles{set;get;}
    public string? Note{set;get;}
    // R3: bỏ trống khi mang tới cửa hàng; địa chỉ nhận hàng đổi chỉ bắt buộc khi gửi trả qua hãng vận chuyển
    public int? PickUpAddressId{set;get;}
    public int? DeliveryAddressId{set;get;}
    // R3: 0 Carrier (vận đơn trả hàng) | 1 InStore (mang tới cửa hàng, ReturnStoreId = cửa hàng dự kiến)
    public ReturnMethod ReturnMethod{set;get;}
    public int? ReturnStoreId{set;get;}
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
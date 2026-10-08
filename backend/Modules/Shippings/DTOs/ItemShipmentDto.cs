public class ItemShipmentDto
{
    // ID tạm dùng để liên kết về fulfillment shipment trong CheckoutSession
    public Guid FulfillmentShipmentId { get; set; }

    public int WarehouseId { get; set; }

    public string WarehouseName { get; set; } = null!;

    public AddressSnapshot WarehouseAddress { get; set; } = null!;

    // Chỉ dùng để hiển thị/thứ tự, không dùng làm identity
    public int ShipmentNumber { get; set; }

    // Quantity của ProductVariant này trong shipment
    public int Quantity { get; set; }

    // Provider response của shipment này
    public ShippingRateResponse ShippingResponse { get; set; } = new();
}

public class AddressSnapshot
{
    public string AddressDetail { get; set; } = null!;

    public string? StateProvince { get; set; }

    public string? City { get; set; }

    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }
  
    public int? WardId { get; set; }
  
    public int CountryId { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

}
class ItemShipmentData
{
    public int Quantity { get; set; }

    public List<ShippingRateResult> ShippingRates { get; set; }
        = [];
}
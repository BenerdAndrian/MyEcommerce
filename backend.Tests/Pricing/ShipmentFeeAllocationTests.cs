namespace backend.Tests.Pricing;

public class ShipmentFeeAllocationTests
{
    internal static FulfillmentParcel Shipment(
        int warehouseId,
        decimal rate,
        string currency,
        params (int VariantId, int Quantity, decimal UnitWeight)[] items)
    {
        return Shipment(warehouseId, [Rate(ShippingMethodType.Economy, rate, currency)], items);
    }

    internal static FulfillmentParcel Shipment(
        int warehouseId,
        List<ShippingRateResultClassified> rates,
        params (int VariantId, int Quantity, decimal UnitWeight)[] items)
    {
        return new FulfillmentParcel
        {
            Warehouse = new WarehouseResponseDto
            {
                WarehouseID = warehouseId,
                WarehouseName = "W" + warehouseId,
                AddressDetail = "addr",
                CountryCode = "VN"
            },
            Parcels =
            [
                new ParcelFullfillment
                {
                    ParcelSpecDto = new ParcelSpecDto(),
                    Items = items
                        .Select(x => new FulfillmentItem
                        {
                            ProductVariantId = x.VariantId,
                            Quantity = x.Quantity,
                            UnitWeight = x.UnitWeight
                        })
                        .ToList()
                }
            ],
            ShippingReponse = new ShippingRateResponse { Rates = rates }
        };
    }

    internal static ShippingRateResultClassified Rate(
        ShippingMethodType method,
        decimal rate,
        string currency,
        int deliveryDays = 3)
    {
        return new ShippingRateResultClassified
        {
            RateId = $"rate_{method}_{rate}",
            Method = method,
            Service = "svc",
            Carrier = "carrier",
            Rate = rate,
            Currency = currency,
            DeliveryDays = deliveryDays
        };
    }

    [Fact]
    public void Single_item_shipment_pays_the_full_rate()
    {
        var shipment = Shipment(1, 42_000m, "VND", (10, 2, 500m));

        var shares = ShipmentFeeAllocation.Allocate(shipment, shipment.ShippingReponse.Rates[0]);

        Assert.Equal(42_000m, shares[10]);
    }

    [Fact]
    public void Shared_shipment_is_split_by_packaging_weight_times_quantity()
    {
        // variant 10: 2 x 500 g = 1000 g, variant 20: 1 x 3000 g = 3000 g
        var shipment = Shipment(1, 40_000m, "VND", (10, 2, 500m), (20, 1, 3000m));

        var shares = ShipmentFeeAllocation.Allocate(shipment, shipment.ShippingReponse.Rates[0]);

        Assert.Equal(10_000m, shares[10]);
        Assert.Equal(30_000m, shares[20]);
        Assert.Equal(40_000m, shares.Values.Sum());
    }

    [Fact]
    public void Same_variant_in_several_parcels_is_summed()
    {
        var shipment = Shipment(1, 30_000m, "VND", (10, 1, 100m), (20, 1, 100m));
        shipment.Parcels.Add(new ParcelFullfillment
        {
            ParcelSpecDto = new ParcelSpecDto(),
            Items = [new FulfillmentItem { ProductVariantId = 10, Quantity = 1, UnitWeight = 100m }]
        });

        var shares = ShipmentFeeAllocation.Allocate(shipment, shipment.ShippingReponse.Rates[0]);

        Assert.Equal(20_000m, shares[10]);
        Assert.Equal(10_000m, shares[20]);
    }

    [Fact]
    public void Missing_weights_fall_back_to_quantity()
    {
        var shipment = Shipment(1, 30_000m, "VND", (10, 1, 0m), (20, 2, 0m));

        var shares = ShipmentFeeAllocation.Allocate(shipment, shipment.ShippingReponse.Rates[0]);

        Assert.Equal(10_000m, shares[10]);
        Assert.Equal(20_000m, shares[20]);
    }

    [Fact]
    public void Odd_amount_reconciles_exactly()
    {
        var shipment = Shipment(1, 50_001m, "VND", (10, 1, 1m), (20, 1, 1m), (30, 1, 1m));

        var shares = ShipmentFeeAllocation.Allocate(shipment, shipment.ShippingReponse.Rates[0]);

        Assert.Equal(50_001m, shares.Values.Sum());
        Assert.All(shares.Values, x => Assert.Equal(decimal.Truncate(x), x));
    }
}

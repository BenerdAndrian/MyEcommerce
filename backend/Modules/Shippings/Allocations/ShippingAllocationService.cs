namespace YourProject.Features.Shipping.Allocation;

public class ShippingAllocationService : IShippingAllocationService
{
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IWarehouseAllocationService _warehouseAllocationService;
    private readonly IFulfillmentService _parcelFulfillmentService;
    private readonly IShippingRateService _shippingRateService;
    private readonly IShippingCalculationService _shippingCalculationService;
    private readonly IShippingMethodIntegrateCalculation
        _shippingMethodIntegrationCalculationService;

    public ShippingAllocationService(
        IShipmentMethodRepository shipmentMethodRepository,
        IWarehouseAllocationService warehouseAllocationService,
        IFulfillmentService parcelFulfillmentService,
        IShippingRateService shippingRateService,
        IShippingCalculationService shippingCalculationService,
        IShippingMethodIntegrateCalculation
            shippingMethodIntegrationCalculationService)
    {
        _shipmentMethodRepository =
            shipmentMethodRepository;

        _warehouseAllocationService =
            warehouseAllocationService;

        _parcelFulfillmentService =
            parcelFulfillmentService;

        _shippingRateService =
            shippingService;

        _shippingCalculationService =
            shippingCalculationService;

        _shippingMethodIntegrationCalculationService =
            shippingMethodIntegrationCalculationService;
    }

    // =========================================================
    // 1. CALCULATE SHIPPING ALLOCATIONS
    // =========================================================

    public async Task<List<List<FulfillmentShipments>>>
        CalculateShippingAllocationsAsync(
            List<OrderItemDto> items,
            UserAddress userAddress)
    {
        // ------------------------------------------
        // Warehouse allocation
        // ------------------------------------------

        var fulfillmentPlan =
            await _warehouseAllocationService
                .GenerateFullfillmentPlanAsync(items);

        // ------------------------------------------
        // Classify shipment methods
        // ------------------------------------------

        var classifiedShipments =
            await _shippingMethodIntegrationCalculationService
                .ShipmentClassified(
                    fulfillmentPlan,
                    userAddress);

        // ------------------------------------------
        // Integrate parcel specifications
        // ------------------------------------------

        var parcelFulfillment =
            await _parcelFulfillmentService
                .IntegrateParcelSpecs(
                    classifiedShipments);

        // ------------------------------------------
        // Split into actual shipments
        // Normal / Oversized
        // ------------------------------------------

        var shipmentFulfillment =
            FulfillShipments(
                parcelFulfillment);

        // ------------------------------------------
        // Get shipping rates
        // ------------------------------------------

        var shippingRates =
            await _shippingRateService
                .GetShippingRatesAsync(
                    shipmentFulfillment,
                    userAddress);

        // ------------------------------------------
        // Optimize shipping rates
        // ------------------------------------------

        var optimizedShipments =
            await FindBestShipmentSolutionAsync(
                shippingRates,
                userAddress);

        return optimizedShipments;
    }

    // =========================================================
    // 2. RECALCULATE LATEST SHIPPING RATES
    // =========================================================

    public async Task<ShippingRateResponse>
        GetAndRecalculateLatestShippingRates(
            UserAddress userAddress,
            Warehouse warehouse,
            List<ParcelSpecDto> parcelSpecs)
    {
        var shippingRates =
            await _shippingRateService
                .GetRatesForShipment(
                    userAddress,
                    warehouse,
                    parcelSpecs);

        var optimizedRates =
            await FindBestShippingRatesForShipment(
                shippingRates,
                userAddress,
                warehouse);

        return optimizedRates;
    }

    // =========================================================
    // 3. OPTIMIZE EACH SHIPMENT
    // =========================================================

    private async Task<List<List<FulfillmentShipments>>>
        FindBestShipmentSolutionAsync(
            List<List<FulfillmentShipments>> rates,
            UserAddress userAddress)
    {
        var superFastMethod =
            await _shipmentMethodRepository
                .GetSuperFastMethod();

        foreach (var warehouseGroup in rates)
        {
            foreach (var warehouse in warehouseGroup)
            {
                foreach (var shipment in warehouse.FulfillmentParcels)
                {
                    var shippingResponse =
                        shipment.ShippingReponse;

                    // ----------------------------------
                    // Economy
                    // ----------------------------------

                    var economicalRate =
                        await _shippingCalculationService
                            .OptimizeEconomicalShipping(
                                shippingResponse.Rates);

                    if (economicalRate != null)
                    {
                        shippingResponse.Rates.Add(
                            economicalRate);
                    }

                    // ----------------------------------
                    // Fastest
                    // ----------------------------------

                    var fastestRate =
                        await _shippingCalculationService
                            .OptimizeSpeedShipping(
                                shippingResponse.Rates);

                    if (fastestRate != null)
                    {
                        shippingResponse.Rates.Add(
                            fastestRate);
                    }

                    // ----------------------------------
                    // SuperFast
                    // ----------------------------------

                    var superFastRate =
                        await _shippingCalculationService
                            .FindSuperFastShipping(
                                shippingResponse.Rates,
                                userAddress,
                                shipment.Warehouse,
                                superFastMethod);

                    if (superFastRate != null)
                    {
                        shippingResponse.Rates.Add(
                            superFastRate);
                    }

                    // ----------------------------------
                    // Remove raw / unclassified rates
                    // ----------------------------------

                    shippingResponse.Rates.RemoveAll(
                        x => x.Method ==
                             ShippingMethodType.NotClassiFied);
                }
            }
        }

        return rates;
    }

    // =========================================================
    // 4. OPTIMIZE LATEST RATES FOR ONE SHIPMENT
    // =========================================================

    private async Task<ShippingRateResponse>
        FindBestShippingRatesForShipment(
            ShippingRateResponse response,
            UserAddress userAddress,
            Warehouse warehouse)
    {
        var optimizedRates =
            new List<ShippingRateResultClassified>();

        // ------------------------------------------
        // Economy
        // ------------------------------------------

        var economicalRate =
            _shippingCalculationService
                .OptimizeEconomicalShipping(
                    response.Rates);

        if (economicalRate != null)
        {
            optimizedRates.Add(
                economicalRate);
        }

        // ------------------------------------------
        // Fastest
        // ------------------------------------------

        var fastestRate =
            _shippingCalculationService
                .OptimizeSpeedShipping(
                    response.Rates);

        if (fastestRate != null)
        {
            optimizedRates.Add(
                fastestRate);
        }

        // ------------------------------------------
        // SuperFast
        // ------------------------------------------

        var superFastMethod =
            await _shipmentMethodRepository
                .GetSuperFastMethod();

        var superFastRate =
            await _shippingCalculationService
                .FindSuperFastShipping(
                    response.Rates,
                    userAddress,
                    warehouse,
                    superFastMethod);

        if (superFastRate != null)
        {
            optimizedRates.Add(
                superFastRate);
        }

        response.Rates = optimizedRates;

        return response;
    }

    // =========================================================
    // 5. SPLIT NORMAL / OVERSIZED SHIPMENTS
    // =========================================================

    private List<List<FulfillmentShipments>>
        FulfillShipments(
            List<List<FulfillmentParcel>> fulfillmentParcels)
    {
        var result =
            new List<List<FulfillmentShipments>>();

        foreach (var fulfillmentGroup in fulfillmentParcels)
        {
            var shipments =
                new List<FulfillmentShipments>();

            foreach (var fulfillmentParcel in fulfillmentGroup)
            {
                var oversizedParcels =
                    fulfillmentParcel.Parcels
                        .Where(x =>
                            x.Classification ==
                            ParcelClassification.Oversized)
                        .ToList();

                var normalParcels =
                    fulfillmentParcel.Parcels
                        .Where(x =>
                            x.Classification ==
                            ParcelClassification.Normal)
                        .ToList();

                // ----------------------------------
                // Normal shipment
                // ----------------------------------

                if (normalParcels.Count > 0)
                {
                    shipments.Add(
                        new FulfillmentShipments
                        {
                            FulfillmentParcels =
                            [
                                new FulfillmentParcel
                                {
                                    Warehouse =
                                        fulfillmentParcel.Warehouse,

                                    Items =
                                        fulfillmentParcel.Items,

                                    Parcels =
                                        normalParcels
                                }
                            ]
                        });
                }

                // ----------------------------------
                // Oversized shipment
                // ----------------------------------

                if (oversizedParcels.Count > 0)
                {
                    shipments.Add(
                        new FulfillmentShipments
                        {
                            FulfillmentParcels =
                            [
                                new FulfillmentParcel
                                {
                                    Warehouse =
                                        fulfillmentParcel.Warehouse,

                                    Items =
                                        fulfillmentParcel.Items,

                                    Parcels =
                                        oversizedParcels
                                }
                            ]
                        });
                }
            }

            result.Add(shipments);
        }

        return result;
    }
    public async Task<List<List<FulfillmentShipments>>> AllocatingWarehouses(List<OrderItemDto> items,UserAddress deliveryAddress)
    {
         var fulfillmentPlan =
        await _warehouseAllocationService
            .GenerateFullfillmentPlanAsync(items);

    var classifiedShipments =
        await _shippingMethodIntegrationCalculationService
            .ShipmentClassified(
                fulfillmentPlan,
                deliveryAddress);

    var parcelFulfillment =
        await _parcelFulfillmentService
            .IntegrateParcelSpecs(
                classifiedShipments);

    
        return FulfillShipments(parcelFulfillment);
    }

}
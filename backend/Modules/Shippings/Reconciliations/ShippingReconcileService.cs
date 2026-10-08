using System.Text.Json;

public class ShippingReconcileService
    : IShippingReconcileService
{
    private readonly IShipmentMethodRepository
        _shippingMethodRepository;

    private readonly IShippingProviderFactory
        _shippingProviderFactory;

    public ShippingReconcileService(
        IShipmentMethodRepository shippingMethodRepository,
        IShippingProviderFactory shippingProviderFactory)
    {
        _shippingMethodRepository =
            shippingMethodRepository;

        _shippingProviderFactory =
            shippingProviderFactory;
    }

    public async Task<List<ShippingChange>>
        CheckoutReconcileAsync(
            ShippingReconcileInput input)
    {
        var changes =
            new List<ShippingChange>();

        // =====================================================
        // 1. LOAD CURRENT SHIPPING METHODS
        // =====================================================

        var methodIds =
            input.Shipments
                .SelectMany(x => x.ShippingMethods)
                .Select(x => x.ShippingMethodId)
                .Distinct()
                .ToList();

        var shippingMethods =
            await _shippingMethodRepository
                .GetForCheckoutReconcileAsync(
                    methodIds);

        var methodDictionary =
            shippingMethods.ToDictionary(
                x => x.Id);

        // =====================================================
        // 2. RECONCILE SHIPPING METHODS
        // =====================================================

        foreach (var shipment in input.Shipments)
        {
            foreach (var method in shipment.ShippingMethods)
            {
                if (!methodDictionary.TryGetValue(
                        method.ShippingMethodId,
                        out var currentMethod))
                {
                    changes.Add(
                        new ShippingChange
                        {
                            Type =
                                ShippingChangeType
                                    .ShippingMethodNotFound,

                            WarehouseId =
                                shipment.WarehouseId,

                            ShipmentNumber =
                                shipment.ShipmentNumber,

                            ShippingMethodId =
                                method.ShippingMethodId,

                            ShippingCode =
                                method.ShippingCode,

                            Message =
                                "Shipping method no longer exists."
                        });

                    continue;
                }

                if (!currentMethod.IsActive)
                {
                    changes.Add(
                        new ShippingChange
                        {
                            Type =
                                ShippingChangeType
                                    .ShippingMethodUnavailable,

                            WarehouseId =
                                shipment.WarehouseId,

                            ShipmentNumber =
                                shipment.ShipmentNumber,

                            ShippingMethodId =
                                method.ShippingMethodId,

                            ShippingCode =
                                method.ShippingCode,

                            Message =
                                "Shipping method is no longer active."
                        });
                }
            }
        }

        // =====================================================
        // 3. RECONCILE PROVIDER RATE
        // =====================================================

        if (!ShouldValidateRate(input))
        {
            return changes;
        }

        var rateChanges =
            await ReconcileShippingRatesAsync(
                input);

        changes.AddRange(rateChanges);

        return changes;
    }

    private static bool ShouldValidateRate(
        ShippingReconcileInput input)
    {
        if (input.ForceRateValidation)
        {
            return true;
        }

        if (!input.ShippingRateCalculatedAt.HasValue)
        {
            return true;
        }

        var age =
            DateTime.UtcNow -
            input.ShippingRateCalculatedAt.Value;

        return age >
               TimeSpan.FromMinutes(10);
    }

    private async Task<List<ShippingChange>>
        ReconcileShippingRatesAsync(
            ShippingReconcileInput input)
    {
        var changes =
            new List<ShippingChange>();

        foreach (var shipment in input.Shipments)
        {
            var currentRates =
                await GetCurrentProviderRatesAsync(
                    shipment);

            foreach (var cachedRate
                in shipment.ShippingRates)
            {
                var currentRate =
                    currentRates.FirstOrDefault(
                        x =>
                            x.ShippingMethodId ==
                            cachedRate.ShippingMethodId);

                if (currentRate is null)
                {
                    changes.Add(
                        new ShippingChange
                        {
                            Type =
                                ShippingChangeType
                                    .ShippingMethodUnavailable,

                            WarehouseId =
                                shipment.WarehouseId,

                            ShipmentNumber =
                                shipment.ShipmentNumber,

                            ShippingMethodId =
                                cachedRate.ShippingMethodId,

                            ShippingCode =
                                cachedRate.ShippingCode,

                            OldRate =
                                cachedRate.Rate,

                            Message =
                                "Shipping method is no longer available from provider."
                        });

                    continue;
                }

                if (currentRate.Rate !=
                    cachedRate.Rate)
                {
                    changes.Add(
                        new ShippingChange
                        {
                            Type =
                                ShippingChangeType
                                    .ShippingRateChanged,

                            WarehouseId =
                                shipment.WarehouseId,

                            ShipmentNumber =
                                shipment.ShipmentNumber,

                            ShippingMethodId =
                                cachedRate.ShippingMethodId,

                            ShippingCode =
                                cachedRate.ShippingCode,

                            OldRate =
                                cachedRate.Rate,

                            NewRate =
                                currentRate.Rate,

                            OldValue =
                                JsonSerializer.Serialize(
                                    cachedRate),

                            NewValue =
                                JsonSerializer.Serialize(
                                    currentRate),

                            Message =
                                "Shipping rate has changed."
                        });
                }
            }
        }

        return changes;
    }

    private async Task<List<ShippingRateReconcileResult>>
        GetCurrentProviderRatesAsync(
            ShippingShipmentReconcileInput shipment)
    {
        var provider =
            _shippingProviderFactory
                .GetProvider(
                    shipment.ShippingMethods);

        // =====================================================
        // Build provider request từ:
        // - warehouse address
        // - destination address
        // - parcel specs
        // =====================================================

        var request =
            BuildProviderRequest(shipment);

        var shippingCode =
            shipment.ShippingMethods
                .First()
                .ShippingCode;

        var rates =
            await provider.GetShippingRatesAsync(
                request,
                shippingCode);

        return rates
            .Select(x =>
                new ShippingRateReconcileResult
                {
                    ShippingMethodId =
                        x.ShippingMethodId,

                    ShippingCode =
                        x.ShippingCode,

                    Rate =
                        x.Rate,

                    EstimatedDeliveryDate =
                        x.EstimatedDeliveryDate
                })
            .ToList();
    }

    private CreateShippingRateDto
        BuildProviderRequest(
            ShippingShipmentReconcileInput shipment)
    {
        // Map theo model ShippingShipmentReconcileInput
        // thực tế của project bạn.

        throw new NotImplementedException();
    }
}
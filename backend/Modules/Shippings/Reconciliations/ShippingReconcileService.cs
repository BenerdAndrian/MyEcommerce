using System.Text.Json;

public class ShippingReconcileService
    : IShippingReconcileService
{
    private readonly IShipmentMethodRepository
        _shippingMethodRepository;

    public ShippingReconcileService(
        IShipmentMethodRepository shippingMethodRepository)
    {
        _shippingMethodRepository =
            shippingMethodRepository;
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

        // Rates đã cũ: không tự gọi provider ở đây (input không có địa chỉ/parcel);
        // báo thay đổi để CheckoutCalculationService.RebuildAsync lấy lại rates.
        var rateChanges =
            new List<ShippingChange>
            {
                new ShippingChange
                {
                    Type =
                        ShippingChangeType
                            .ShippingRateExpired,

                    Message =
                        "Shipping rates are outdated and need to be recalculated."
                }
            };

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
}

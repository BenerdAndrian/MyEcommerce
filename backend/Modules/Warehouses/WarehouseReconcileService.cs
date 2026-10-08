public class WarehouseReconcileService
    : IWarehouseReconcileService
{
    private readonly IWarehouseRepository _warehouseRepository;

    public WarehouseReconcileService(
        IWarehouseRepository warehouseRepository)
    {
        _warehouseRepository = warehouseRepository;
    }

    public async Task<List<WarehouseReconcileResult>>
        ReconcileAsync(
            List<WarehouseSnapshot> snapshots)
    {
        if (snapshots == null || snapshots.Count == 0)
            return [];

        var warehouseIds =
            snapshots
                .Select(x => x.WarehouseId)
                .Distinct()
                .ToList();

        var warehouses =
            await _warehouseRepository
                .GetAllByIdsAsync(warehouseIds);

        var warehouseDict =
            warehouses.ToDictionary(x => x.Id);

        var results = new List<WarehouseReconcileResult>();

        foreach (var snapshot in snapshots)
        {
            var result =
                new WarehouseReconcileResult
                {
                    WarehouseId = snapshot.WarehouseId
                };

            /*
             * 1. Warehouse bị xóa
             */
            if (!warehouseDict.TryGetValue(
                    snapshot.WarehouseId,
                    out var warehouse))
            {
                result.IsChanged = true;
                result.IsUnavailable = true;
                result.IsShippingAffected = true;

                result.Changes.Add(
                    WarehouseChangeType.WarehouseDeleted);

                results.Add(result);

                continue;
            }

            /*
             * 2. Warehouse bị inactive
             */
            if (!warehouse.IsActive)
            {
                result.IsChanged = true;
                result.IsUnavailable = true;
                result.IsShippingAffected = true;

                result.Changes.Add(
                    WarehouseChangeType.WarehouseInactive);
            }

            /*
             * 3. Address thay đổi
             */
            if (HasAddressChanged(
                    snapshot.Address,
                    warehouse))
            {
                result.IsChanged = true;
                result.IsShippingAffected = true;

                result.Changes.Add(
                    WarehouseChangeType.WarehouseAddressChanged);
            }

            /*
             * 4. Name thay đổi
             *
             * Không ảnh hưởng shipping.
             * Chỉ ảnh hưởng display.
             */
            if (!string.Equals(
                    snapshot.WarehouseName,
                    warehouse.WarehouseName,
                    StringComparison.Ordinal))
            {
                result.IsChanged = true;

                result.Changes.Add(
                    WarehouseChangeType.WarehouseNameChanged);
            }

            results.Add(result);
        }

        return results;
    }

    private static bool HasAddressChanged(
        AddressSnapshot snapshot,
        Warehouse warehouse)
    {
        return
            !string.Equals(
                snapshot.AddressDetail,
                warehouse.AddressDetail,
                StringComparison.OrdinalIgnoreCase)

            ||

            !string.Equals(
                snapshot.StateProvince,
                warehouse.StateProvince,
                StringComparison.OrdinalIgnoreCase)

            ||

            !string.Equals(
                snapshot.City,
                warehouse.City,
                StringComparison.OrdinalIgnoreCase)

            ||

            !string.Equals(
                snapshot.PostalCode,
                warehouse.PostalCode,
                StringComparison.OrdinalIgnoreCase)

            ||

            snapshot.ProvinceId != warehouse.ProvinceId

            ||

            snapshot.WardId != warehouse.WardId

            ||

            snapshot.CountryId != warehouse.CountryId

            ||

            snapshot.Latitude != warehouse.Latitude

            ||

            snapshot.Longitude != warehouse.Longitude;
    }
}
public interface IWarehouseReconcileService
{
    Task<List<WarehouseReconcileResult>>
        ReconcileAsync(
            List<WarehouseSnapshot> snapshots);
}
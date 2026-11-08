using ef;
using Microsoft.EntityFrameworkCore;

// Hãng thay mã vận đơn của một kiện đang giao (Lalamove "cancel-and-clone": CS hủy đơn cũ, tạo đơn mới cùng hàng, báo ORDER_REPLACED).
// Kiện / vận đơn đang theo mã cũ chuyển sang mã mới để tracking, hủy, đối soát tiếp tục đúng đơn. Idempotent.
public interface ICarrierTrackingCodes
{
    // true = đã chuyển (hoặc đã ở mã mới từ trước); false = không có kiện nào theo mã cũ (vận đơn khác: điều chuyển kho...)
    Task<bool> ReplaceAsync(string oldCode, string newCode, CancellationToken cancellationToken);
}

public sealed class CarrierTrackingCodes(StoreDbContext db, TimeProvider time, ILogger<CarrierTrackingCodes> logger) : ICarrierTrackingCodes
{
    public async Task<bool> ReplaceAsync(string oldCode, string newCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(oldCode) || string.IsNullOrWhiteSpace(newCode) || oldCode == newCode)
            return false;

        var parcels = await db.Set<OrderWarehouseShipmentParcelProvider>()
            .Where(x => x.TrackingNumber == oldCode)
            .ToListAsync(cancellationToken);
        if (parcels.Count == 0)
            return await db.Set<OrderWarehouseShipmentParcelProvider>().AnyAsync(x => x.TrackingNumber == newCode, cancellationToken);

        foreach (var parcel in parcels)
            parcel.TrackingNumber = newCode;

        var now = time.GetUtcNow().UtcDateTime;
        foreach (var shipment in await db.Set<OrderWarehouseShipment>().Where(x => x.TrackingCode == oldCode).ToListAsync(cancellationToken))
        {
            shipment.TrackingCode = newCode;
            shipment.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Hãng thay mã vận đơn: {Count} kiện chuyển sang mã mới.", parcels.Count);
        return true;
    }
}

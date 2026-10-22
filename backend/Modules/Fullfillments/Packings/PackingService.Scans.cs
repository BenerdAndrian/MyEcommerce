using Ecommerce.Application.Interfaces.Services;

namespace Ecommerce.Application.Services;

// P4: quét mã xác nhận đúng hàng khi đóng gói (giảm giao nhầm SKU). Mã → variant qua IVariantLookupService.ResolveAsync
// (mã chính / mã phụ / SKU); quét sai hàng / quét dư → 400 ngay để người đóng gói biết.
public partial class PackingService
{
    public async Task<ParcelDto> ScanParcelItemAsync(
        int shipmentId,
        int parcelId,
        ScanParcelItemRequest request,
        CancellationToken cancellationToken)
    {
        var code = BarcodeRules.Normalize(request?.Code)
            ?? throw new BadRequestException("Cần quét hoặc nhập mã sản phẩm.");
        var resolved = await _variantLookup.ResolveAsync(request!.Code, cancellationToken);
        var quantity = request!.Quantity;
        if (quantity is < 1 or > 10_000)
            throw new BadRequestException("Số lượng quét phải từ 1 đến 10000.");

        var shipment = await GetShipmentForPackingAsync(shipmentId, cancellationToken);
        EnsurePackingEditable(shipment);
        var parcel = GetParcelOrThrow(shipment, parcelId);

        var matches = parcel.ParcelItems
            .Where(x => x.Quantity > 0 && resolved != null && x.ProductVariantId == resolved.VariantId)
            .OrderBy(x => x.Id)
            .ToList();
        if (matches.Count == 0)
            throw new BadRequestException($"Sai hàng: mã {code} không có trong kiện này.");

        var remaining = matches.Sum(x => x.Quantity - PackingScanRules.Effective(x));
        if (remaining <= 0)
            throw new BadRequestException($"Mã {code} đã quét đủ số lượng trong kiện.");
        if (quantity > remaining)
            throw new BadRequestException($"Quét dư: mã {code} chỉ còn {remaining} sản phẩm chưa quét trong kiện.");

        // Có thể có 2 dòng cùng variant (hàng mua + quà tặng): rải lần lượt
        var left = quantity;
        foreach (var item in matches)
        {
            var take = Math.Min(left, item.Quantity - PackingScanRules.Effective(item));
            if (take <= 0)
                continue;
            if (!await _packingRepository.TryAddScannedQuantityAsync(item.Id, take, cancellationToken))
                throw new ConflictException("Kiện vừa được quét / sửa ở nơi khác, tải lại kiện rồi quét tiếp.");
            item.ScannedQuantity = PackingScanRules.Effective(item) + take;   // chỉ để trả DTO (đã ghi bằng UPDATE)
            left -= take;
            if (left == 0)
                break;
        }

        return MapParcel(shipment, parcel);
    }

    // Quét nhầm / đóng lại kiện: xóa số đã quét của cả kiện
    public async Task<ParcelDto> ResetParcelScansAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var shipment = await GetShipmentForPackingAsync(shipmentId, cancellationToken);
        EnsurePackingEditable(shipment);
        var parcel = GetParcelOrThrow(shipment, parcelId);

        await _packingRepository.ResetScannedQuantityAsync(parcel.Id, cancellationToken);
        foreach (var item in parcel.ParcelItems)
            item.ScannedQuantity = 0;

        return MapParcel(shipment, parcel);
    }

    // Business setting Packing.RequireScanBeforeConfirm = 1 → chặn xác nhận khi còn kiện chưa quét đủ
    private async Task EnsureScannedIfRequiredAsync(OrderWarehouseShipment shipment, CancellationToken cancellationToken)
    {
        if (await _businessSettings.GetIntAsync(BusinessSettingKeys.PackingRequireScanBeforeConfirm, cancellationToken) != 1)
            return;

        var parcels = shipment.Parcels.OrderBy(x => x.Id).ToList();
        var missing = parcels
            .Select((parcel, index) => (Number: index + 1, Parcel: parcel))
            .Where(x => !PackingScanRules.IsComplete(x.Parcel))
            .Select(x => x.Number)
            .ToList();
        if (missing.Count > 0)
            throw new BadRequestException($"Cần quét đủ mã sản phẩm trước khi xác nhận đóng gói (kiện chưa đủ: {string.Join(", ", missing)}).");
    }
}

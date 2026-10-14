// Void label đã mua của 1 shipment ở đúng provider đã bán (mã shop theo kho). Dùng chung cho hủy đơn
// (CancelRequestService) và after-sale (vận đơn trả/đổi/gửi lại). Thành công → Voided, xóa dữ liệu label
// trên parcel mapping (giữ ExternalShipmentId = mã tham chiếu để truy vết). Caller SaveChanges.
public interface IShipmentLabelVoidService
{
    Task<VoidShippingPurchaseItemResult> VoidAsync(OrderWarehouseShipment shipment, CancellationToken cancellationToken);
}

public class ShipmentLabelVoidService : IShipmentLabelVoidService
{
    private readonly IOrderWarehouseShipmentProviderRepository _orderWarehouseShipmentProviderRepository;
    private readonly IShippingProviderFactory _shippingProviderFactory;
    private readonly IShippingProviderAvailability _providerAvailability;

    public ShipmentLabelVoidService(
        IOrderWarehouseShipmentProviderRepository orderWarehouseShipmentProviderRepository,
        IShippingProviderFactory shippingProviderFactory,
        IShippingProviderAvailability providerAvailability)
    {
        _orderWarehouseShipmentProviderRepository = orderWarehouseShipmentProviderRepository;
        _shippingProviderFactory = shippingProviderFactory;
        _providerAvailability = providerAvailability;
    }

    public Task<VoidShippingPurchaseItemResult> VoidAsync(OrderWarehouseShipment shipment, CancellationToken cancellationToken) =>
        VoidShipmentAsync(shipment, cancellationToken);

    // Void label của 1 shipment ở provider; thành công -> Voided, xóa dữ liệu label
    private async Task<VoidShippingPurchaseItemResult> VoidShipmentAsync(
        OrderWarehouseShipment shipment,
        CancellationToken cancellationToken)
    {
        var mapping =
            (await _orderWarehouseShipmentProviderRepository
                .GetByShipmentIdAsync(shipment.Id))
            .FirstOrDefault(x => x.Parcels.Any(p => p.TrackingNumber != null));

        if (mapping == null)
        {
            return Failed(shipment, "Không tìm thấy thông tin shipping purchase.");
        }

        var parcels = mapping.Parcels
            .Where(x => x.TrackingNumber != null)
            .ToList();

        var request = new ShippingPurchaseVoidRequest
        {
            OrderWarehouseShipmentId = shipment.Id,
            ExternalOrderId = mapping.ExternalOrderId,
            Carrier = shipment.Carrier ?? parcels[0].Carrier ?? string.Empty,
            Parcels = parcels
                .Select(x => new ParcelShipmentVoidRequest
                {
                    ParcelId = x.OrderWarehouseShipmentParcelId,
                    TrackingCode = x.TrackingNumber,
                    ExternalShipmentId = x.ExternalShipmentId
                })
                .ToList()
        };

        VoidShippingPurchaseResult result;

        try
        {
            // Mã shop của kho ở provider (GHN: đơn thuộc shop nào thì hủy bằng shop đó)
            request.ProviderShopId =
                (await _providerAvailability.GetProviderForWarehouseAsync(shipment.OrderWarehouse.WarehouseId, mapping.Provider)).ShopId;

            var provider = _shippingProviderFactory.Get(mapping.Provider);

            result = request.Parcels.Count == 1
                ? await provider.VoidSingleShippingPurchaseAsync(request, cancellationToken)
                : await provider.VoidMultiShippingPurchaseAsync(request, cancellationToken);
        }
        catch (Exception ex)
        {
            return Failed(shipment, ex.Message);
        }

        var succeeded =
            result.ExternalRefunds.Count == request.Parcels.Count &&
            result.ExternalRefunds.All(x => x.Success);

        if (!succeeded)
        {
            return Failed(shipment, "Hãng vận chuyển từ chối void một hoặc nhiều label.");
        }

        foreach (var parcelProvider in parcels)
        {
            parcelProvider.ExternalRateId = null;
            parcelProvider.ActualRate = null;
            parcelProvider.Currency = null;
            parcelProvider.Carrier = null;
            parcelProvider.Service = null;
            parcelProvider.TrackingNumber = null;
            parcelProvider.TrackingUrl = null;
            parcelProvider.LabelUrl = null;
        }

        shipment.LabelPurchaseStatus = LabelPurchaseStatus.Voided;
        shipment.TrackingCode = null;
        shipment.LabelUrl = null;
        shipment.UpdatedAt = DateTime.UtcNow;

        foreach (var parcel in shipment.Parcels)
        {
            parcel.Status = ParcelStatus.PackingConfirmed;
        }

        return new VoidShippingPurchaseItemResult
        {
            ShipmentId = shipment.Id,
            Success = true
        };
    }

    private static VoidShippingPurchaseItemResult Failed(
        OrderWarehouseShipment shipment,
        string message)
    {
        return new VoidShippingPurchaseItemResult
        {
            ShipmentId = shipment.Id,
            Success = false,
            ErrorMessage = message
        };
    }
}

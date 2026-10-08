using Ecommerce.Application.DTOs.Packing;

namespace Ecommerce.Application.Interfaces.Services;

public interface IPackingService
{
    // =========================================================
    // ORDER PACKING
    // =========================================================

    Task<PackingDetailDto> GetPackingDetailAsync(
        int orderId,
        CancellationToken cancellationToken);


    // =========================================================
    // SHIPMENT
    // =========================================================

    Task<List<ShipmentDto>> GetShipmentsAsync(
        int orderId,
        CancellationToken cancellationToken);

    Task<ShipmentDto> GetShipmentAsync(
        int orderId,
        int shipmentId,
        CancellationToken cancellationToken);

    Task<ShipmentDto> CreateShipmentAsync(
        int orderId,
        CreateShipmentRequest request,
        CancellationToken cancellationToken);

    Task<ShipmentDto> UpdateShipmentAsync(
        int orderId,
        int shipmentId,
        UpdateShipmentRequest request,
        CancellationToken cancellationToken);

    Task<bool> DeleteShipmentAsync(
        int orderId,
        int shipmentId,
        CancellationToken cancellationToken);

    Task<List<ShipmentDto>> SplitShipmentAsync(
        int orderId,
        int shipmentId,
        SplitShipmentRequest request,
        CancellationToken cancellationToken);


    // =========================================================
    // PARCEL
    // =========================================================

    Task<List<ParcelDto>> GetParcelsAsync(
        int orderId,
        int shipmentId,
        CancellationToken cancellationToken);

    Task<ParcelDto> GetParcelAsync(
        int orderId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);

    Task<ParcelDto> CreateParcelAsync(
        int orderId,
        int shipmentId,
        CreateParcelRequest request,
        CancellationToken cancellationToken);

    Task<ParcelDto> UpdateParcelAsync(
        int orderId,
        int shipmentId,
        int parcelId,
        UpdateParcelRequest request,
        CancellationToken cancellationToken);

    Task<bool> DeleteParcelAsync(
        int orderId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);


    // =========================================================
    // PARCEL ITEMS
    // =========================================================

    Task<List<ParcelItemDto>> GetParcelItemsAsync(
        int orderId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);


    // =========================================================
    // PARCEL SPLIT / MERGE
    // =========================================================

    Task<List<ParcelDto>> SplitParcelAsync(
        int orderId,
        int shipmentId,
        int parcelId,
        SplitParcelRequest request,
        CancellationToken cancellationToken);

    Task<List<ParcelDto>> MergeParcelsAsync(
        int orderId,
        int shipmentId,
        MergeParcelsRequest request,
        CancellationToken cancellationToken);


    // =========================================================
    // PARCEL SPEC
    // =========================================================

    Task<ParcelDto> UpdateParcelSpecAsync(
        int orderId,
        int shipmentId,
        int parcelId,
        UpdateParcelSpecRequest request,
        CancellationToken cancellationToken);


    // =========================================================
    // SHIPPING RATE
    // =========================================================

    Task<List<ShippingRateDto>> GetRatesAsync(
        int orderId,
        int shipmentId,
        CancellationToken cancellationToken);

    Task<ShipmentDto> SelectShippingMethodAsync(
        int orderId,
        int shipmentId,
        SelectShippingMethodRequest request,
        CancellationToken cancellationToken);


    // =========================================================
    // LABEL
    // =========================================================

    Task<ShipmentDto> BuyLabelAsync(
        int orderId,
        int shipmentId,
        BuyLabelRequest request,
        CancellationToken cancellationToken);
}
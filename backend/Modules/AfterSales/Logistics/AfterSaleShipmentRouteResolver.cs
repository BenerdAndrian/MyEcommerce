using es;

// Tuyến của shipment after-sale (hướng ngược hoặc đổi điểm giao so với shipment của đơn gốc):
//  - Return:      khách (địa chỉ pickup snapshot) → kho nhận hàng trả
//  - Replacement: kho → địa chỉ giao hàng đổi (snapshot; thiếu thì địa chỉ pickup)
//  - SendBack:    kho → địa chỉ pickup của khách (trả lại hàng không đạt kiểm định)
// Packing dùng tuyến này để lấy rate và mua label qua đúng pipeline (claim/intent/đối soát, định tuyến provider).
public sealed class AfterSaleRoute
{
    public required AfterSaleShipmentPurpose Purpose { get; init; }
    public required Address From { get; init; }
    public required Address To { get; init; }

    // Giá trị khai báo 1 đơn vị theo ProductVariantId (bảo hiểm/khai giá với carrier)
    public Dictionary<int, decimal> UnitValues { get; init; } = new();
}

public interface IAfterSaleShipmentRouteResolver
{
    // null = shipment giao hàng của đơn gốc (không phải after-sale)
    Task<AfterSaleRoute?> ResolveAsync(OrderWarehouseShipment shipment, CancellationToken cancellationToken = default);

    // Snapshot địa chỉ after-sale → địa chỉ gửi carrier (mã quốc gia ISO)
    Task<Address> SnapshotAddressAsync(AfterSaleAddressSnapshot snapshot);
}

public class AfterSaleShipmentRouteResolver : IAfterSaleShipmentRouteResolver
{
    private readonly IAfterSalesRepository _afterSalesRepository;
    private readonly ICountriesRepository _countriesRepository;
    private readonly IBaseRepository<OrderItem> _orderItemRepository;

    public AfterSaleShipmentRouteResolver(
        IAfterSalesRepository afterSalesRepository,
        ICountriesRepository countriesRepository,
        IBaseRepository<OrderItem> orderItemRepository)
    {
        _afterSalesRepository = afterSalesRepository;
        _countriesRepository = countriesRepository;
        _orderItemRepository = orderItemRepository;
    }

    public async Task<AfterSaleRoute?> ResolveAsync(OrderWarehouseShipment shipment, CancellationToken cancellationToken = default)
    {
        if (shipment.AftersaleId == null || shipment.AfterSalePurpose == null)
            return null;

        var afterSale = await _afterSalesRepository.GetByIdAsync(shipment.AftersaleId.Value, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu after-sale của shipment.");

        var warehouse = shipment.OrderWarehouse.Warehouse;
        var warehouseAddress = WarehouseAddress(warehouse);
        var pickup = await SnapshotAddressAsync(afterSale.AfterSalePickUpAddressSnapshot);

        var purpose = shipment.AfterSalePurpose.Value;
        var unitValues = new Dictionary<int, decimal>();

        if (purpose == AfterSaleShipmentPurpose.Replacement && afterSale.ExchangeItem != null)
        {
            unitValues[afterSale.ExchangeItem.ProductVariantId] =
                afterSale.ExchangeItem.UnitPriceSnapshot ?? afterSale.ExchangeItem.ProductVariant?.Price ?? 0m;
        }
        else
        {
            var orderItem = (await _orderItemRepository.GetAllAsync(q => q.Where(x => x.Id == afterSale.Item.OrderItemId)))
                .FirstOrDefault();

            unitValues[afterSale.Item.ProductVariantId] = orderItem is { Quantity: > 0 }
                ? OrderItemPricing.PaidProductAmount(orderItem) / orderItem.Quantity
                : 0m;
        }

        return purpose switch
        {
            AfterSaleShipmentPurpose.Return => new AfterSaleRoute
            {
                Purpose = purpose,
                From = pickup,
                To = warehouseAddress,
                UnitValues = unitValues
            },
            AfterSaleShipmentPurpose.Replacement => new AfterSaleRoute
            {
                Purpose = purpose,
                From = warehouseAddress,
                To = afterSale.AfterSaleDeliveryAddressSnapshot != null
                    ? await SnapshotAddressAsync(afterSale.AfterSaleDeliveryAddressSnapshot)
                    : pickup,
                UnitValues = unitValues
            },
            _ => new AfterSaleRoute
            {
                Purpose = purpose,
                From = warehouseAddress,
                To = pickup,
                UnitValues = unitValues
            }
        };
    }

    public static Address WarehouseAddress(Warehouse warehouse) => new()
    {
        Street = warehouse.AddressDetail,
        FirstUnitLocation = warehouse.Province?.FullName ?? warehouse.StateProvince ?? string.Empty,
        SecondUnitLocation = warehouse.Ward?.FullName ?? warehouse.City ?? string.Empty,
        Country = warehouse.Country?.CountryCode ?? string.Empty,
        Zip = warehouse.PostalCode,
        ContactName = warehouse.WarehouseName,
        ContactPhone = warehouse.ContactPhone
    };

    public async Task<Address> SnapshotAddressAsync(AfterSaleAddressSnapshot snapshot)
    {
        // Snapshot lưu tên quốc gia; carrier cần mã ISO
        var country = await _countriesRepository.GetByNameAsync(snapshot.CountryName)
            ?? throw new BadRequestException($"Không xác định được quốc gia '{snapshot.CountryName}' của địa chỉ after-sale.");

        return new Address
        {
            Street = snapshot.AddressDetail,
            FirstUnitLocation = snapshot.ProvinceName ?? snapshot.StateProvince ?? string.Empty,
            SecondUnitLocation = snapshot.WardName ?? snapshot.City ?? string.Empty,
            Country = country.CountryCode,
            Zip = snapshot.PostalCode,
            ContactName = snapshot.ReceiverName,
            ContactPhone = snapshot.PhoneNumber
        };
    }
}

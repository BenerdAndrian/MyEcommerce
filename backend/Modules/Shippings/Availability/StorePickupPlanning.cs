// s15v CC1a (design/store-fulfilment.md §9): "nhận tại cửa hàng" đi qua đúng pipeline của checkout / đặt đơn bằng một phương án
// vận chuyển cố định: một kho (kho của cửa hàng), một kiện, phương thức StorePickup, phí 0, không carrier. Nhờ vậy giữ tồn,
// OrderWarehouse / shipment / đóng gói, khuyến mại, tổng tiền dùng lại nguyên code hiện có.
// Lõi chỉ biết interface; module Stores cài thật (StorePickupPlanner). Module tắt → NoStorePickupPlanner (không có cửa hàng nào).

// Cửa hàng khách chọn nhận (snapshot vào phiên checkout; đặt đơn lấy lại bản mới)
public class PickupStoreSnapshot
{
    public int StoreId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string? Phone { get; set; }
    public string? OpeningHours { get; set; }
    public int WarehouseId { get; set; }

    // Địa chỉ có cấu trúc (= địa chỉ kho của cửa hàng): ghi vào địa chỉ giao của đơn
    public int CountryId { get; set; }
    public string? CountryName { get; set; }
    public string AddressDetail { get; set; } = "";
    public string? ProvinceName { get; set; }
    public string? WardName { get; set; }
    public string? City { get; set; }
    public string? StateProvince { get; set; }
    public string? PostalCode { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

public sealed record StorePickupPlan(PickupStoreSnapshot Store, ShippingPlan Plan);

public interface IStorePickupPlanner
{
    // Cửa hàng đang bán + nhận đơn online + có ĐỦ mọi món (CC1 a)
    Task<List<PickupStoreSnapshot>> EligibleStoresAsync(IReadOnlyList<OrderItemDto> items, CancellationToken ct = default);

    // 400 nếu cửa hàng không nhận được đơn này (tắt, ngừng nhận online, thiếu hàng)
    Task<StorePickupPlan> BuildPlanAsync(int storeId, IReadOnlyList<OrderItemDto> items, CancellationToken ct = default);

    // s15v O3: cửa hàng đang hoạt động (không xét công tắc nhận đơn online) — đơn chờ tạo ngay tại quầy của cửa hàng đó
    Task<PickupStoreSnapshot> StoreAsync(int storeId, CancellationToken ct = default);

    // Kho của các cửa hàng đang nhận đơn "nhận tại cửa hàng" (trang sản phẩm báo phiên bản chỉ còn ở cửa hàng)
    Task<IReadOnlySet<int>> PickupWarehouseIdsAsync(CancellationToken ct = default);
}

// Gói không có module Stores: không có cửa hàng để nhận
public sealed class NoStorePickupPlanner : IStorePickupPlanner
{
    public Task<List<PickupStoreSnapshot>> EligibleStoresAsync(IReadOnlyList<OrderItemDto> items, CancellationToken ct = default) =>
        Task.FromResult(new List<PickupStoreSnapshot>());

    public Task<StorePickupPlan> BuildPlanAsync(int storeId, IReadOnlyList<OrderItemDto> items, CancellationToken ct = default) =>
        throw new BadRequestException(StorePickupPlanRules.NotSupportedMessage);

    public Task<PickupStoreSnapshot> StoreAsync(int storeId, CancellationToken ct = default) =>
        throw new BadRequestException(StorePickupPlanRules.NotSupportedMessage);

    public Task<IReadOnlySet<int>> PickupWarehouseIdsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<int>>(new HashSet<int>());
}

// s15v CC1b: kiện nhận tại cửa hàng vừa được xác nhận đóng gói → module Stores mở phiếu nhận hàng (sẵn sàng, mã, hạn giữ,
// thông báo). Gọi TRONG transaction / SaveChanges của xác nhận đóng gói (caller lưu) → không có kiện đã đóng mà thiếu phiếu.
public interface IStorePickupLifecycle
{
    Task OnPackedAsync(es.Order order, OrderWarehouseShipment shipment, CancellationToken ct = default);
}

// Gói không có module Stores: không có đơn nhận tại cửa hàng nên không có gì để làm
public sealed class NoStorePickupLifecycle : IStorePickupLifecycle
{
    public Task OnPackedAsync(es.Order order, OrderWarehouseShipment shipment, CancellationToken ct = default) => Task.CompletedTask;
}

// Luật thuần: dựng phương án nhận tại cửa hàng (một kho, một kiện, phí 0)
public static class StorePickupPlanRules
{
    public const string NotSupportedMessage = "Shop chưa hỗ trợ nhận hàng tại cửa hàng.";
    public const string RateId = "store-pickup";
    public const string Carrier = "STORE_PICKUP";
    public const string Service = "Nhận tại cửa hàng";

    public static ShippingPlan BuildPlan(WarehouseResponseDto warehouse, IReadOnlyList<(int ProductVariantId, int ProductId, int Quantity)> items, string currency)
    {
        if (items.Count == 0)
            throw new BadRequestException("Không có sản phẩm nào để nhận tại cửa hàng.");

        var rate = new ShippingRateResultClassified
        {
            RateId = RateId,
            Method = ShippingMethodType.StorePickup,
            Service = Service,
            Carrier = Carrier,
            Rate = 0m,
            Currency = currency,
            DeliveryDays = 0
        };

        var shipment = new FulfillmentParcel
        {
            Warehouse = warehouse,
            Items = items.Select(x => new OrderItemAvailable
            {
                productVariantId = x.ProductVariantId,
                ProductId = x.ProductId,
                Quantity = x.Quantity,
                AvailableQuantity = x.Quantity,
                Classification = ParcelClassification.Normal
            }).ToList(),
            // Một kiện "lấy tại quầy" (không đo / cân: không có carrier)
            Parcels =
            [
                new ParcelFullfillment
                {
                    ParcelId = 1,
                    Classification = ParcelClassification.Normal,
                    ParcelSpecDto = new ParcelSpecDto(),
                    Items = items.Select(x => new FulfillmentItem { ProductVariantId = x.ProductVariantId, Quantity = x.Quantity }).ToList()
                }
            ],
            ShippingReponse = new ShippingRateResponse { Rates = [rate] }
        };

        var shipmentId = Guid.NewGuid();
        var address = new AddressSnapshot
        {
            AddressDetail = warehouse.AddressDetail,
            StateProvince = warehouse.StateProvince,
            City = warehouse.City,
            PostalCode = warehouse.PostalCode,
            ProvinceId = warehouse.ProvinceId,
            WardId = warehouse.WardId,
            CountryId = warehouse.CountryId,
            Latitude = warehouse.Latitude,
            Longitude = warehouse.Longitude
        };

        return new ShippingPlan
        {
            BestAllocations =
            [
                new BestWarehouseAllocation
                {
                    OptimizeType = ShippingOptimizationType.StorePickup,
                    FulfillmentShipments = [new FulfillmentShipments { FulfillmentParcels = [shipment], TotalShippingFee = 0m }]
                }
            ],
            ItemOptions = items.Select(x => new ItemShippingOptionDto
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity,
                Shipments =
                [
                    new ItemShipmentDto
                    {
                        FulfillmentShipmentId = shipmentId,
                        WarehouseId = warehouse.WarehouseID,
                        WarehouseName = warehouse.WarehouseName,
                        WarehouseAddress = address,
                        ShipmentNumber = 1,
                        Quantity = x.Quantity,
                        ShippingResponse = shipment.ShippingReponse
                    }
                ],
                ShippingMethods =
                [
                    new ItemShippingMethodDto
                    {
                        Method = ShippingMethodType.StorePickup,
                        TotalShippingFee = 0m,
                        TotalPromotionAppliedShippingFee = 0m,
                        Currency = currency,
                        MaxDeliveryDays = 0,
                        IsSelected = true
                    }
                ]
            }).ToList()
        };
    }
}

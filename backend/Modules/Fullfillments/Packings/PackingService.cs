using AutoMapper;
using Ecommerce.Application.Interfaces.Services;
using es;
using InteractHub.Api.Infrastructure.Redis;

namespace Ecommerce.Application.Services;

// Đóng gói tại warehouse. Chia theo file (partial):
// - PackingService.Shipments.cs : chi tiết đóng gói, CRUD/split shipment
// - PackingService.Parcels.cs   : CRUD/split/merge parcel, spec parcel
// - PackingService.Labels.cs    : xác nhận đóng gói, lấy rate, chọn rate, mua label
//
// Quy tắc chung: shipment chỉ sửa được khi còn ShipmentPackingStatus.Packing
// và chưa mua label; sau khi confirm packing thì chỉ còn thao tác rate/label.
public partial class PackingService : IPackingService
{
    // Shipment/cache cũ (trước khi rate có ProviderCode) đều qua EasyPost

    // Đối soát mua label chỉ sau khi claim đủ cũ (lớn hơn timeout HttpClient 100s của provider)
    internal static readonly TimeSpan LabelPurchaseReconcileDelay = TimeSpan.FromMinutes(5);

    private readonly IPackingRepository _packingRepository;
    private readonly IOrderWarehouseRepository _orderWarehouseRepository;
    private readonly IOrderWarehouseShipmentRepository _orderWarehouseShipmentRepository;
    private readonly IOrderWarehouseShipmentProviderRepository _orderWarehouseShipmentProviderRepository;
    private readonly IPackagingSpecRepository _packagingSpecRepository;
    private readonly IParcelSystemConfigRepository _parcelSystemConfigRepository;
    private readonly IParcelSpecificationCalculator _parcelSpecificationCalculator;
    private readonly IFulfillmentService _fulfillmentService;
    private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IShippingCalculationService _shippingCalculationService;
    private readonly IShippingProviderAvailability _providerAvailability;
    private readonly IAfterSaleShipmentRouteResolver _afterSaleRoutes;
    private readonly IShippingRateService _shippingRateService;
    private readonly IBaseRepository<Countries> _countryRepository;
    private readonly IRedisService _redisService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStorePickupLifecycle _storePickupLifecycle;
    private readonly IWarehouseScope _warehouseScope;
    private readonly ILogger<PackingService> _logger;
    private readonly IBusinessSettingsService _businessSettings;
    private readonly IVariantLookupService _variantLookup;
    // 2026-11-01: kiểm nghiệp vụ trước khi mua nhãn shipment after-sale (module after-sales cắm vào)
    private readonly IEnumerable<IAfterSaleLabelPurchaseGuard> _labelGuards;
    // COD (design/cod.md): số tiền thu hộ của kiện + hãng nào thu hộ được
    private readonly ICodAmounts _codAmounts;
    private readonly ICodAvailabilityPolicy _codPolicy;
    // Hủy nhãn ở hãng (dùng chung với after-sale / yêu cầu hủy đơn)
    private readonly IShipmentLabelVoidService _labelVoider;

    public PackingService(
        IPackingRepository packingRepository,
        IOrderWarehouseRepository orderWarehouseRepository,
        IOrderWarehouseShipmentRepository orderWarehouseShipmentRepository,
        IOrderWarehouseShipmentProviderRepository orderWarehouseShipmentProviderRepository,
        IPackagingSpecRepository packagingSpecRepository,
        IParcelSystemConfigRepository parcelSystemConfigRepository,
        IParcelSpecificationCalculator parcelSpecificationCalculator,
        IFulfillmentService fulfillmentService,
        IShippingAllocationService shippingAllocationService,
        IShippingCalculationService shippingCalculationService,
        IShippingProviderAvailability providerAvailability,
        IAfterSaleShipmentRouteResolver afterSaleRoutes,
        IShippingRateService shippingRateService,
        IBaseRepository<Countries> countryRepository,
        IRedisService redisService,
        IUnitOfWork unitOfWork,
        IWarehouseScope warehouseScope,
        ILogger<PackingService> logger,
        IBusinessSettingsService businessSettings,
        IVariantLookupService variantLookup,
        IStorePickupLifecycle storePickupLifecycle,
        IEnumerable<IAfterSaleLabelPurchaseGuard> labelGuards,
        ICodAmounts codAmounts,
        ICodAvailabilityPolicy codPolicy,
        IShipmentLabelVoidService labelVoider)
    {
        _labelVoider = labelVoider;
        _labelGuards = labelGuards;
        _codAmounts = codAmounts;
        _codPolicy = codPolicy;
        _storePickupLifecycle = storePickupLifecycle;
        _variantLookup = variantLookup;
        _businessSettings = businessSettings;
        _warehouseScope = warehouseScope;
        _logger = logger;
        _packingRepository = packingRepository;
        _orderWarehouseRepository = orderWarehouseRepository;
        _orderWarehouseShipmentRepository = orderWarehouseShipmentRepository;
        _orderWarehouseShipmentProviderRepository = orderWarehouseShipmentProviderRepository;
        _packagingSpecRepository = packagingSpecRepository;
        _parcelSystemConfigRepository = parcelSystemConfigRepository;
        _parcelSpecificationCalculator = parcelSpecificationCalculator;
        _fulfillmentService = fulfillmentService;
        _shippingAllocationService = shippingAllocationService;
        _shippingCalculationService = shippingCalculationService;
        _providerAvailability = providerAvailability;
        _afterSaleRoutes = afterSaleRoutes;
        _shippingRateService = shippingRateService;
        _countryRepository = countryRepository;
        _redisService = redisService;
        _unitOfWork = unitOfWork;
    }

    // Shipment phải thuộc order + warehouse trên route và người dùng được xem kho đó (D2). Quyền vận hành
    // (Operate) được kiểm tra thêm trong từng thao tác ghi theo kho của chính shipment.
    public async Task EnsureShipmentScopeAsync(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _warehouseScope.EnsureAsync(warehouseId, WarehouseAccess.View, cancellationToken);

        var shipment =
            await _packingRepository.GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        if (shipment == null ||
            shipment.OrderWarehouse.OrderId != orderId ||
            shipment.OrderWarehouse.WarehouseId != warehouseId)
        {
            throw new NotFoundException(
                "Không tìm thấy shipment của order warehouse này.");
        }
    }

    //lấy danh sách các shipment của các orderWarehouse need replacement(buy lại label)
    public async Task<List<ShipmentReplacementDto>>
        GetShipmentsNeedReplacementAsync(
            int warehouseId,
            CancellationToken cancellationToken)
    {
        await _warehouseScope.EnsureAsync(warehouseId, WarehouseAccess.View, cancellationToken);

        var shipments =
            await _orderWarehouseRepository
                .GetShipmentsNeedReplacementAsync(
                    warehouseId,
                    cancellationToken);

        return shipments
            .Select(x => new ShipmentReplacementDto
            {
                OrderId = x.OrderWarehouse.OrderId,
                OrderWarehouseId = x.OrderWarehouseId,
                ShipmentId = x.Id,
                WarehouseName = x.OrderWarehouse.Warehouse?.WarehouseName,
                ShippingProvider = x.Carrier,
                LabelPurchaseStatus = x.LabelPurchaseStatus,
                Reason = "Label cần được mua lại."
            })
            .ToList();
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private async Task<OrderWarehouse> GetOrderWarehouseOrThrowAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken,
        WarehouseAccess access = WarehouseAccess.Operate)
    {
        await _warehouseScope.EnsureAsync(warehouseId, access, cancellationToken);

        var orderWarehouse =
            await _orderWarehouseRepository.GetOrderWarehouseAsync(
                orderId,
                warehouseId,
                cancellationToken);

        if (orderWarehouse == null)
        {
            throw new NotFoundException(
                "Không tìm thấy thông tin order warehouse.");
        }

        return orderWarehouse;
    }

    // Shipment kèm OrderWarehouse(+Items, Order, Warehouse) và Parcels(+Items), có tracking
    // access: View cho thao tác chỉ đọc, Operate (mặc định) cho vận hành kho (D2)
    private async Task<OrderWarehouseShipment> GetShipmentForPackingAsync(
        int shipmentId,
        CancellationToken cancellationToken,
        WarehouseAccess access = WarehouseAccess.Operate)
    {
        ValidateId(shipmentId);

        var shipment =
            await _packingRepository.GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        if (shipment == null)
        {
            throw new NotFoundException(
                "Không tìm thấy shipment.");
        }

        // Mọi thao tác theo shipmentId kiểm tra kho của chính shipment (không chỉ route)
        await _warehouseScope.EnsureAsync(shipment.OrderWarehouse.WarehouseId, access, cancellationToken);

        return shipment;
    }

    // Chỉ được thêm/sửa/xóa shipment, parcel khi shipment còn đang đóng gói
    private static void EnsurePackingEditable(
        OrderWarehouseShipment shipment)
    {
        EnsureOrderReadyForPacking(shipment.OrderWarehouse.Order);

        if (shipment.ShipmentPackingStatus ==
            ShipmentPackingStatus.PackingConfirmed)
        {
            throw new BadRequestException(
                "Shipment đã được xác nhận đóng gói, không thể chỉnh sửa.");
        }

        if (shipment.LabelPurchaseStatus.HoldsCarrierLabel())
        {
            throw new BadRequestException(
                "Shipment đã mua label, không thể chỉnh sửa.");
        }
    }

    // Chỉ đóng gói/mua label khi order đã được xác nhận và chưa bị hủy
    private static void EnsureOrderReadyForPacking(es.Order order)
    {
        if (order.OrderFulfillmentStatus ==
            OrderFulfillmentStatus.PendingConfirmation)
        {
            throw new BadRequestException(
                "Order chưa được xác nhận, chưa thể đóng gói.");
        }

        if (order.OrderFulfillmentStatus ==
            OrderFulfillmentStatus.Cancelled)
        {
            throw new BadRequestException(
                "Order đã bị hủy, không thể đóng gói.");
        }
    }

    // Xóa mapping provider (external shipment id lúc checkout/mua label) của
    // các parcel sắp bị xóa; parcelIds = null -> xóa toàn bộ mapping của shipment
    private async Task RemoveProviderMappingsAsync(
        int shipmentId,
        IReadOnlyCollection<int>? parcelIds)
    {
        var providers =
            await _orderWarehouseShipmentProviderRepository
                .GetByShipmentIdAsync(shipmentId);

        foreach (var provider in providers)
        {
            var parcelProviders = provider.Parcels
                .Where(x =>
                    parcelIds == null ||
                    parcelIds.Contains(x.OrderWarehouseShipmentParcelId))
                .ToList();

            foreach (var parcelProvider in parcelProviders)
            {
                provider.Parcels.Remove(parcelProvider);
                _packingRepository.RemoveParcelProvider(parcelProvider);
            }

            if (parcelIds == null)
            {
                _orderWarehouseShipmentProviderRepository.Delete(provider);
            }
        }
    }

    // Xóa parcel cùng item và mapping provider của nó
    private async Task RemoveParcelAsync(
        OrderWarehouseShipment shipment,
        Parcel parcel)
    {
        await RemoveProviderMappingsAsync(shipment.Id, [parcel.Id]);

        foreach (var item in parcel.ParcelItems.ToList())
        {
            parcel.ParcelItems.Remove(item);
            _packingRepository.RemoveParcelItem(item);
        }

        shipment.Parcels.Remove(parcel);
        _packingRepository.RemoveParcel(parcel);
    }

    private static void RecalculateOrderWarehouseSummary(
        OrderWarehouse orderWarehouse)
    {
        // Chỉ phần giao của đơn; shipment after-sale có chi phí/parcel riêng
        var outbound = orderWarehouse.Shipments
            .Where(x => x.AftersaleId == null)
            .ToList();

        orderWarehouse.ShipmentCount = outbound.Count;

        orderWarehouse.ParcelCount =
            outbound
                .SelectMany(x => x.Parcels)
                .Count();

        orderWarehouse.ActualShippingCost =
            outbound
                .Where(x => x.ActualShippingRate.HasValue)
                .Sum(x => x.ActualShippingRate!.Value);
    }

    private static void ValidateId(int id)
    {
        if (id <= 0) throw new BadRequestException("Id ko hợp lệ.");
    }

    // Tính lại status shipment -> warehouse -> order trên đủ mọi warehouse của order
    private async Task RecalculateOrderStatusesAsync(
        int orderId,
        CancellationToken cancellationToken)
    {
        var order =
            await _packingRepository.GetOrderForStatusRecalculationAsync(
                orderId,
                cancellationToken);

        if (order == null)
        {
            throw new NotFoundException(
                "Không tìm thấy order.");
        }

        await _fulfillmentService.RecalculateStatuses(order);
    }

    // Phí ship khách đã trả lúc checkout cho phần hàng nằm trong shipment
    private static decimal CalculateCheckoutShippingCost(
        OrderWarehouseShipment shipment)
    {
        return shipment.Parcels
            .SelectMany(x => x.ParcelItems)
            .Sum(x =>
                x.Quantity *
                (x.OrderWarehouseItem?.CheckoutShippingRatePerUnit ?? 0));
    }

    // Tính spec parcel từ PackagingSpec đơn vị của từng variant (cùng công thức
    // ParcelSpecificationCalculator dùng lúc checkout), đánh dấu oversized theo
    // ParcelSystemConfig. Một số hàng thiếu spec (vd. quà tặng chưa khai quy cách — lúc đặt đơn quà được gắn vào kiện
    // sau khi đã tính spec) → spec tính từ phần hàng có spec + MissingPackagingSpec nêu tên hàng thiếu (kho cân/đo lại);
    // không hàng nào có spec → MissingPackagingSpec, giữ spec cũ.
    private async Task RecalculateParcelSpecAsync(
        Parcel parcel,
        ParcelSystemConfig? config)
    {
        var items = new List<ProductVariantInOrder>();
        var missing = new List<string>();

        foreach (var parcelItem in parcel.ParcelItems)
        {
            var orderItem = parcelItem.OrderWarehouseItem?.OrderItem;

            // s15r: vật tư add-on (giấy gói…) không tính riêng — cân nặng / kích thước nằm trong quy cách đóng gói của add-on
            if (orderItem?.IsAddOnMaterial == true)
                continue;

            var productId =
                parcelItem.ProductVariant?.ProductID
                ?? parcelItem.OrderWarehouseItem?.OrderItem?
                    .ProductVariants?.ProductID
                ?? 0;

            var spec =
                await _packagingSpecRepository
                    .GetByProductVariantOrProductId(
                        parcelItem.ProductVariantId,
                        productId,
                        orderItem?.AddOns.Select(x => x.AddOnId).ToList() ?? [],
                        orderItem?.Quantity ?? parcelItem.Quantity);

            if (spec == null)
            {
                var variant = parcelItem.ProductVariant ?? orderItem?.ProductVariants;
                missing.Add(variant?.Product?.ProductName ?? variant?.SKU ?? $"#{parcelItem.ProductVariantId}");
                continue;
            }

            items.Add(new ProductVariantInOrder
            {
                ProductVariantId = parcelItem.ProductVariantId,
                ProductID = productId,
                SKU = parcelItem.ProductVariant?.SKU ?? string.Empty,
                PackagingSpec = spec,
                Quantity = parcelItem.Quantity
            });
        }

        var calculated =
            _parcelSpecificationCalculator.Calculate(items);

        parcel.IsManuallyAdjusted = false;

        if (calculated == null)
        {
            parcel.ParcelEstimationStatus =
                ParcelEstimateStatus.MissingPackagingSpec;

            parcel.Message = MissingSpecMessage;

            return;
        }

        parcel.ParcelWeight = calculated.TotalWeight;
        parcel.ParcelHeight = calculated.TotalHeight;
        parcel.ParcelWidth = calculated.MaxWidth;
        parcel.ParcelLength = calculated.MaxLength;

        parcel.IsOverSized = IsParcelOverSized(parcel, config);

        if (missing.Count > 0)
        {
            parcel.ParcelEstimationStatus = ParcelEstimateStatus.MissingPackagingSpec;
            parcel.Message = PartialSpecMessage(missing);
            return;
        }

        parcel.ParcelEstimationStatus =
            parcel.IsOverSized
                ? ParcelEstimateStatus.Oversized
                : ParcelEstimateStatus.Normal;

        parcel.Message =
            parcel.IsOverSized
                ? OversizedMessage
                : null;
    }

    private static string PartialSpecMessage(IEnumerable<string> missing) =>
        $"Chưa có quy cách đóng gói của: {string.Join(", ", missing.Distinct())}. Kích thước chỉ tính phần hàng còn lại, cần cân / đo lại kiện.";

    // Cùng quy tắc ParcelSplitter: vượt bất kỳ giới hạn nào là oversized
    private static bool IsParcelOverSized(
        Parcel parcel,
        ParcelSystemConfig? config)
    {
        if (config == null) return false;

        return ParcelLimitRules.ExceedsLimits(
            parcel.ParcelHeight,
            parcel.ParcelWeight,
            parcel.ParcelLength,
            parcel.ParcelWidth,
            config);
    }

    // =========================================================
    // MAPPING
    // =========================================================

    private static ShipmentDto MapShipmentToDto(
        OrderWarehouseShipment shipment)
    {
        var parcels = shipment.Parcels
            .OrderBy(x => x.Id)
            .ToList();

        return new ShipmentDto
        {
            ShipmentId = shipment.Id,
            ShipmentNumber = shipment.ShipmentNumber,
            CreatedAt = shipment.CreatedAt,
            Status = shipment.Status,
            PackingStatus = shipment.ShipmentPackingStatus,
            LabelPurchaseStatus = shipment.LabelPurchaseStatus,
            CheckoutShippingMethod =
                shipment.CheckoutShippingMethodName
                ?? shipment.CheckoutShippingMethod?.ToString()
                ?? string.Empty,
            CheckoutShippingRate = shipment.CheckoutShippingCost,
            CheckoutCurrency =
                shipment.CheckoutShippingCurrency ?? string.Empty,
            FulfillmentShippingMethod =
                shipment.FulfillmentShippingMethodName,
            FulfillmentShippingRate = shipment.ActualShippingRate,
            FulfillmentCurrency = shipment.ActualShippingCurrency,
            ShippingProvider = shipment.Carrier,
            TrackingNumber = shipment.TrackingCode,
            LabelUrl = shipment.LabelUrl,
            LabelPurchasedAt = shipment.LabelPurchasedAt,
            ParcelCount = parcels.Count,
            TotalItemQuantity = parcels
                .SelectMany(x => x.ParcelItems)
                .Sum(x => x.Quantity),
            TotalWeight = parcels.Sum(x => x.ParcelWeight),
            Parcels = parcels
                .Select((x, index) => MapParcelToDto(x, index + 1))
                .ToList()
        };
    }

    private static ParcelDto MapParcelToDto(
        Parcel parcel,
        int parcelNumber)
    {
        // Entity chỉ lưu 1 bộ spec: spec hệ thống tính, hoặc spec thực tế
        // nếu kho đã nhập tay (IsManuallyAdjusted)
        var spec = new ParcelSpecDto
        {
            TotalWeight = parcel.ParcelWeight,
            Height = parcel.ParcelHeight,
            Width = parcel.ParcelWidth,
            Length = parcel.ParcelLength
        };

        var warnings = new List<ParcelWarningDto>();

        if (parcel.ParcelEstimationStatus != ParcelEstimateStatus.Normal)
        {
            warnings.Add(new ParcelWarningDto
            {
                Code = parcel.ParcelEstimationStatus.ToString(),
                // Parcel ước tính lúc checkout không có message (ParcelSplitter) → câu mặc định theo trạng thái
                Message = string.IsNullOrWhiteSpace(parcel.Message)
                    ? DefaultWarningMessage(parcel.ParcelEstimationStatus)
                    : parcel.Message,
                Severity =
                    parcel.ParcelEstimationStatus ==
                    ParcelEstimateStatus.Oversized
                        ? "Warning"
                        : "Info"
            });
        }

        return new ParcelDto
        {
            ParcelId = parcel.Id,
            ParcelNumber = parcelNumber,
            CalculatedSpec = spec,
            FinalSpec = spec,
            IsManuallyAdjusted = parcel.IsManuallyAdjusted,
            IsOversized = parcel.IsOverSized,
            TotalItemQuantity = parcel.ParcelItems.Sum(x => x.Quantity),
            ScanComplete = PackingScanRules.IsComplete(parcel),
            CodAmount = parcel.CodAmount > 0 ? parcel.CodAmount : null,
            Warnings = warnings,
            Items = parcel.ParcelItems
                .Select(MapParcelItemToDto)
                .ToList()
        };
    }

    private static ParcelItemDto MapParcelItemToDto(
        ParcelItem item)
    {
        var variant =
            item.ProductVariant
            ?? item.OrderWarehouseItem?.OrderItem?.ProductVariants;

        return new ParcelItemDto
        {
            OrderItemId = item.OrderItemId,
            ProductVariantId = item.ProductVariantId,
            Quantity = item.Quantity,
            ScannedQuantity = PackingScanRules.Effective(item),
            Barcode = variant?.Barcode,
            Sku = variant?.SKU,
            ProductName = variant?.Product?.ProductName
        };
    }

    private const string OversizedMessage = "Parcel vượt quá kích thước/khối lượng tối đa.";
    private const string MissingSpecMessage = "Thiếu packaging spec, cần nhập spec thực tế cho parcel.";

    private static string DefaultWarningMessage(ParcelEstimateStatus status) => status switch
    {
        ParcelEstimateStatus.Oversized => OversizedMessage,
        ParcelEstimateStatus.MissingPackagingSpec => MissingSpecMessage,
        ParcelEstimateStatus.NotCalculated => "Parcel chưa được tính lại kích thước/khối lượng.",
        _ => string.Empty
    };
}


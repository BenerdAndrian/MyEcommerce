using es;
using Microsoft.EntityFrameworkCore;

// Logistics của after-sale trên kiến trúc sẵn có: mọi chiều vận chuyển là OrderWarehouseShipment gắn
// AftersaleId + AfterSalePurpose; rate/mua label/đối soát/void đi qua pipeline packing (IPackingService,
// định tuyến provider theo kho + tuyến). Shipment after-sale không tham gia trạng thái giao của đơn gốc.
//  Return:      duyệt → PrepareReturnShipment (chọn kho nhận, ước tính kiện từ packaging spec) → label →
//               carrier lấy hàng (tracking ghi hạn bàn giao) → kho xác nhận nhận hàng → kiểm định.
//  Exchange:    kiểm định đạt → nhập lại tồn nếu khách đổi ý (policy 21) → chốt chênh lệch giá (policy 22:
//               hoàn hoặc khách trả qua VNPay) → CreateReplacementShipments (giữ tồn, có thể nhiều kho) → label.
//  Rejected:    kiểm định không đạt → báo giá phí ship 2 chiều, khách trả qua VNPay (policy 23) →
//               CreateSendBackShipment → label. Hàng đổi / gửi lại giao tới khách → after-sale Completed.
public interface IAfterSaleLogisticsService
{
    Task<AfterSaleLogisticsDto> GetAsync(int afterSaleId, CancellationToken cancellationToken);
    Task<AfterSaleLogisticsDto> PrepareReturnShipmentAsync(int afterSaleId, CancellationToken cancellationToken);
    Task<AfterSaleLogisticsDto> ReceiveReturnAsync(int afterSaleId, string? note, CancellationToken cancellationToken);

    // Gọi trong transaction kiểm định của AfterSalesService (caller SaveChanges/commit)
    Task OnInspectionApprovedAsync(AfterSales afterSale, CancellationToken cancellationToken);

    // Báo giá phí ship nhận lại hàng và tạo khoản thu (idempotent). Lỗi carrier → BadRequest, thử lại sau.
    Task<AfterSaleLogisticsDto> QuoteSendBackAsync(int afterSaleId, CancellationToken cancellationToken);

    Task<AfterSaleLogisticsDto> CreateReplacementShipmentsAsync(int afterSaleId, CancellationToken cancellationToken);
    Task<AfterSaleLogisticsDto> CreateSendBackShipmentAsync(int afterSaleId, CancellationToken cancellationToken);

    // Void label của shipment after-sale (chưa rời tay người gửi). Mua lại qua packing với mã tham chiếu mới.
    Task<AfterSaleLogisticsDto> VoidShipmentLabelAsync(int afterSaleId, int shipmentId, CancellationToken cancellationToken);
}

public class AfterSaleLogisticsService : IAfterSaleLogisticsService
{
    private const string VnPayCode = "VNPAY";

    private readonly IAfterSalesRepository _afterSalesRepository;
    private readonly IBaseRepository<OrderWarehouse> _orderWarehouseRepository;
    private readonly IBaseRepository<OrderWarehouseShipment> _shipmentRepository;
    private readonly IBaseRepository<OrderWarehouseItem> _orderWarehouseItemRepository;
    private readonly IBaseRepository<OrderItem> _orderItemRepository;
    private readonly IBaseRepository<PaymentMethods> _paymentMethodRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IParcelEstimationService _parcelEstimationService;
    private readonly IShippingProviderAvailability _providerAvailability;
    private readonly IShippingRateService _shippingRateService;
    private readonly ICurrencyConverter _currencyConverter;
    private readonly IAfterSaleShipmentRouteResolver _routes;
    private readonly IPaymentRefundService _paymentRefundService;
    private readonly IPackingRepository _packingRepository;
    private readonly IShipmentLabelVoidService _labelVoider;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWarehouseScope _warehouseScope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AfterSaleLogisticsService> _logger;

    public AfterSaleLogisticsService(
        IAfterSalesRepository afterSalesRepository,
        IBaseRepository<OrderWarehouse> orderWarehouseRepository,
        IBaseRepository<OrderWarehouseShipment> shipmentRepository,
        IBaseRepository<OrderWarehouseItem> orderWarehouseItemRepository,
        IBaseRepository<OrderItem> orderItemRepository,
        IBaseRepository<PaymentMethods> paymentMethodRepository,
        IPaymentRepository paymentRepository,
        IWarehouseRepository warehouseRepository,
        IStockRepository stockRepository,
        IInventoryService inventoryService,
        IParcelEstimationService parcelEstimationService,
        IAddOnPackagingScope packagingScope,
        IShippingProviderAvailability providerAvailability,
        IShippingRateService shippingRateService,
        ICurrencyConverter currencyConverter,
        IAfterSaleShipmentRouteResolver routes,
        IPaymentRefundService paymentRefundService,
        IPackingRepository packingRepository,
        IShipmentLabelVoidService labelVoider,
        ICurrentUserService currentUserService,
        IWarehouseScope warehouseScope,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<AfterSaleLogisticsService> logger,
        IAfterSaleReturnMethods returnMethods)
    {
        _returnMethods = returnMethods;
        _afterSalesRepository = afterSalesRepository;
        _orderWarehouseRepository = orderWarehouseRepository;
        _shipmentRepository = shipmentRepository;
        _orderWarehouseItemRepository = orderWarehouseItemRepository;
        _orderItemRepository = orderItemRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _paymentRepository = paymentRepository;
        _warehouseRepository = warehouseRepository;
        _stockRepository = stockRepository;
        _inventoryService = inventoryService;
        _parcelEstimationService = parcelEstimationService;
        _packagingScope = packagingScope;
        _providerAvailability = providerAvailability;
        _shippingRateService = shippingRateService;
        _currencyConverter = currencyConverter;
        _routes = routes;
        _paymentRefundService = paymentRefundService;
        _packingRepository = packingRepository;
        _labelVoider = labelVoider;
        _currentUserService = currentUserService;
        _warehouseScope = warehouseScope;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private readonly IAddOnPackagingScope _packagingScope;
    private readonly IAfterSaleReturnMethods _returnMethods;

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;

    // D2: kho của yêu cầu = kho nhận hàng trả (chưa chọn: một trong các kho của đơn). View: Admin mọi kho,
    // Warehouse kho được phân công. Operate (tạo vận đơn, nhận hàng, vận đơn đổi/gửi trả): chỉ role Warehouse +
    // phân công, Admin đơn thuần không vận hành kho.
    private Task EnsureScopeAsync(AfterSales afterSale, WarehouseAccess access, CancellationToken cancellationToken) =>
        _warehouseScope.EnsureAfterSaleAsync(afterSale, access, cancellationToken);

    // =========================================================
    // VIEW
    // =========================================================

    public async Task<AfterSaleLogisticsDto> GetAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);

        // Chủ yêu cầu xem được; Admin mọi kho; nhân viên kho chỉ yêu cầu thuộc kho được phân công
        if (afterSale.UserId != _currentUserService.UserId &&
            !await _warehouseScope.CanAccessAfterSaleAsync(afterSale, WarehouseAccess.View, cancellationToken))
        {
            throw new ForbiddenException("Bạn không có quyền xem yêu cầu after-sale này.");
        }

        return await ToDtoAsync(afterSale);
    }

    // =========================================================
    // RETURN SHIPMENT (khách → kho)
    // =========================================================

    public async Task<AfterSaleLogisticsDto> PrepareReturnShipmentAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        await EnsureScopeAsync(afterSale, WarehouseAccess.Operate, cancellationToken);

        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved)
            throw new BadRequestException("Yêu cầu phải được duyệt trước khi tạo vận đơn trả hàng.");

        if (afterSale.ReturnReceivedAt != null)
            throw new BadRequestException("Kho đã nhận hàng trả, không cần vận đơn trả hàng.");

        // R3: khách mang tới cửa hàng → nhận tại quầy, không có vận đơn trả
        if (!_returnMethods.Get(afterSale.ReturnMethod).UsesCarrierShipment)
            throw new BadRequestException("Khách mang hàng tới cửa hàng: không tạo vận đơn trả hàng.");

        // Idempotent: đã có shipment trả hàng → trả về
        if (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Return) is { Count: > 0 })
            return await ToDtoAsync(afterSale);

        var pickup = await _routes.SnapshotAddressAsync(afterSale.AfterSalePickUpAddressSnapshot);
        var warehouse = await SelectReceivingWarehouseAsync(afterSale, pickup, cancellationToken);

        // Kho nhận được chọn tự động: nhân viên kho khác không được tạo vận đơn về kho không phải của mình
        await _warehouseScope.EnsureAsync(warehouse.Id, WarehouseAccess.Operate, cancellationToken);

        var parcels = await EstimateParcelsAsync(
            afterSale.Item.ProductVariantId,
            afterSale.Item.ReturnQuantity,
            afterSale.Item.OrderItemId);

        afterSale.OptedWarehouseId = warehouse.Id;

        await AddShipmentAsync(
            afterSale,
            warehouse.Id,
            ShippingType.ReturnShipment,
            AfterSaleShipmentPurpose.Return,
            parcels);

        await SaveIdempotentAsync(cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    // Kho xác nhận đã nhận hàng trả (khách gửi qua label của hệ thống hoặc tự mang tới)
    public async Task<AfterSaleLogisticsDto> ReceiveReturnAsync(int afterSaleId, string? note, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        await EnsureScopeAsync(afterSale, WarehouseAccess.Operate, cancellationToken);

        if (afterSale.ReturnReceivedAt != null)
            return await ToDtoAsync(afterSale);

        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved)
            throw new BadRequestException("Chỉ nhận hàng trả cho yêu cầu đã duyệt.");

        if (afterSale.OptedWarehouseId == null)
            throw new BadRequestException("Chưa xác định kho nhận hàng trả (tạo vận đơn trả hàng trước).");

        var now = Now();

        // Có hàng trong tay thì khách chắc chắn đã bàn giao (webhook có thể chưa tới)
        AfterSaleDeadlineRules.MarkHandedOver(afterSale, now);

        afterSale.ReturnReceivedAt = now;
        afterSale.ReturnReceivedByUserId = _currentUserService.UserId;

        if (!string.IsNullOrWhiteSpace(note))
            afterSale.ResolutionNote = note;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ToDtoAsync(afterSale);
    }

    // =========================================================
    // INSPECTION APPROVED
    // =========================================================

    public async Task OnInspectionApprovedAsync(AfterSales afterSale, CancellationToken cancellationToken)
    {
        var now = Now();

        // Policy 21: chỉ hàng không lỗi (khách đổi ý) mới nhập lại tồn bán được
        if (afterSale.AfterSaleType == AfterSaleType.Exchange &&
            afterSale.ExchangeReason == ExchangeReason.MindChange &&
            afterSale.RestockedAt == null &&
            afterSale.OptedWarehouseId != null)
        {
            await _inventoryService.RestockReturnedAsync(
                afterSale.Item.ProductVariantId,
                afterSale.OptedWarehouseId.Value,
                afterSale.Item.ReturnQuantity,
                $"Hàng đổi (đổi ý) đạt kiểm định, after-sale {afterSale.Id}",
                afterSale.OrderId);

            afterSale.RestockedAt = now;
        }

        if (afterSale.AfterSaleType == AfterSaleType.Return)
        {
            // Nghĩa vụ hoàn đã ghi bởi caller: return xong
            Complete(afterSale, now);
            return;
        }

        await ProcessPriceGapAsync(afterSale, now);
    }

    // Policy 22: chênh lệch = giá hàng đổi (snapshot lúc tạo yêu cầu) − tiền hàng thực trả của số lượng trả
    private async Task ProcessPriceGapAsync(AfterSales afterSale, DateTime now)
    {
        if (afterSale.PriceGapAmount != null || afterSale.ExchangeItem == null)
            return;

        var orderItem = (await _orderItemRepository.GetAllAsync(q => q.Where(x => x.Id == afterSale.Item.OrderItemId)))
            .FirstOrDefault()
            ?? throw new NotFoundException("Không tìm thấy sản phẩm của yêu cầu đổi hàng.");

        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";

        // Số lượng của dòng hàng đã đi qua after-sale khác (đã duyệt kiểm định, id nhỏ hơn): chia giá trị theo đơn vị
        var previousUnits = await _afterSalesRepository.GetInspectedUnitsBeforeAsync(
            afterSale.Item.OrderItemId,
            afterSale.Id);

        var returnedPaid = OrderItemPricing.ShareForUnits(
            OrderItemPricing.PaidProductAmount(orderItem),
            orderItem.Quantity,
            previousUnits,
            afterSale.Item.ReturnQuantity,
            currency);

        var unitPrice = afterSale.ExchangeItem.UnitPriceSnapshot
            ?? afterSale.ExchangeItem.ProductVariant?.Price
            ?? 0m;

        // s15t: add-on mới của món thay thế (giá đầy đủ) cộng vào giá trị hàng đổi
        var replacementValue = CurrencyPrecision.Round(
            unitPrice * afterSale.ExchangeItem.Quantity + afterSale.ExchangeItem.AddOns.Sum(x => x.Amount), currency);
        var gap = CurrencyPrecision.Round(replacementValue - returnedPaid, currency);

        afterSale.PriceGapAmount = gap;

        if (gap < 0m)
        {
            await _paymentRefundService.AddAfterSaleExchangeGapAsync(afterSale.Id, afterSale.OrderId, -gap);
            MarkPriceGapProcessed(afterSale, now);
        }
        else if (gap > 0m)
        {
            // Khách trả thêm qua VNPay trước khi hàng đổi được gửi
            await AddAfterSalePaymentAsync(afterSale, PaymentPurpose.AfterSalePriceGap, gap, now);
        }
        else
        {
            MarkPriceGapProcessed(afterSale, now);
        }
    }

    private static void MarkPriceGapProcessed(AfterSales afterSale, DateTime now)
    {
        afterSale.IsPriceGapProcessed = true;
        afterSale.PriceGapProcessedAt ??= now;
    }

    // =========================================================
    // INSPECTION REJECTED: phí ship nhận lại hàng (policy 23)
    // =========================================================

    public async Task<AfterSaleLogisticsDto> QuoteSendBackAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        await EnsureScopeAsync(afterSale, WarehouseAccess.View, cancellationToken);

        if (afterSale.InspectionStatus != InspectionStatus.Rejected)
            throw new BadRequestException("Chỉ báo phí gửi trả cho hàng không đạt kiểm định.");

        if (afterSale.OptedWarehouseId == null)
            throw new BadRequestException("Chưa xác định kho đang giữ hàng.");

        // Idempotent: đã có khoản thu thì giữ nguyên số tiền đã báo
        if (await _paymentRepository.GetAfterSalePaymentAsync(afterSaleId, PaymentPurpose.AfterSaleShipping) != null)
            return await ToDtoAsync(afterSale);

        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var warehouse = (await _warehouseRepository.GetByWarehouseIds([afterSale.OptedWarehouseId.Value])).Single();
        var pickup = await _routes.SnapshotAddressAsync(afterSale.AfterSalePickUpAddressSnapshot);

        var parcels = await EstimateParcelsAsync(
            afterSale.Item.ProductVariantId,
            afterSale.Item.ReturnQuantity,
            afterSale.Item.OrderItemId);

        // Label gửi trả khai báo giá trị thực trả/đơn vị (AfterSaleShipmentRouteResolver) → báo giá cùng giá trị,
        // để phí khách trả = phí carrier thu
        var orderItem = (await _orderItemRepository.GetAllAsync(q => q.Where(x => x.Id == afterSale.Item.OrderItemId)))
            .FirstOrDefault();
        var paidUnit = orderItem is { Quantity: > 0 }
            ? OrderItemPricing.PaidProductAmount(orderItem) / orderItem.Quantity
            : 0m;

        var rates = await _shippingRateService.GetRatesForRouteAsync(
            warehouse.Id,
            AfterSaleShipmentRouteResolver.WarehouseAddress(warehouse),
            pickup,
            parcels.Select(x => new ParcelSpecDto
            {
                TotalWeight = x.ParcelWeight,
                Length = x.ParcelLength,
                Width = x.ParcelWidth,
                Height = x.ParcelHeight,
                DeclaredValue = paidUnit * x.ParcelItems.Sum(i => i.Quantity)
            }).ToList());

        decimal? cheapest = null;

        foreach (var rate in rates.Rates)
        {
            var amount = await ToCurrencyAsync(rate.Rate, rate.Currency, currency, cancellationToken);

            if (amount != null && (cheapest == null || amount < cheapest))
                cheapest = amount;
        }

        if (cheapest == null)
            throw new BadRequestException("Chưa lấy được phí vận chuyển gửi trả hàng, vui lòng thử lại sau.");

        // Chiều về đã trả bằng label của hệ thống (khách tự gửi thì 0)
        var returnShipment = (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Return)).FirstOrDefault();
        var returnCost = returnShipment is { LabelPurchaseStatus: LabelPurchaseStatus.Purchased, ActualShippingRate: { } paid }
            ? await ToCurrencyAsync(paid, returnShipment.ActualShippingCurrency ?? currency, currency, cancellationToken) ?? 0m
            : 0m;

        // VNPay thu VND nguyên: làm tròn lên đơn vị nhỏ nhất của tiền tệ
        var total = Math.Ceiling(CurrencyPrecision.Round(cheapest.Value + returnCost, currency));

        afterSale.SendBackShippingAmount = total;
        await AddAfterSalePaymentAsync(afterSale, PaymentPurpose.AfterSaleShipping, total, Now());

        await SaveIdempotentAsync(cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    // =========================================================
    // REPLACEMENT (kho → khách)
    // =========================================================

    public async Task<AfterSaleLogisticsDto> CreateReplacementShipmentsAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        await EnsureScopeAsync(afterSale, WarehouseAccess.Operate, cancellationToken);

        if (afterSale.AfterSaleType != AfterSaleType.Exchange || afterSale.ExchangeItem == null)
            throw new BadRequestException("Chỉ yêu cầu đổi hàng mới có hàng thay thế.");

        if (afterSale.InspectionStatus != InspectionStatus.Approved)
            throw new BadRequestException("Hàng trả chưa đạt kiểm định.");

        if (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Replacement) is { Count: > 0 })
            return await ToDtoAsync(afterSale);

        // R3b: hàng đổi hẹn nhận tại cửa hàng / mang tới cửa hàng mà chưa có địa chỉ nhận → không gửi (tránh gửi về địa chỉ cửa hàng)
        AfterSaleReplacementRules.EnsureCanShip(afterSale);

        await EnsurePriceGapSettledAsync(afterSale);

        var destination = afterSale.AfterSaleDeliveryAddressSnapshot != null
            ? await _routes.SnapshotAddressAsync(afterSale.AfterSaleDeliveryAddressSnapshot)
            : await _routes.SnapshotAddressAsync(afterSale.AfterSalePickUpAddressSnapshot);

        var variantId = afterSale.ExchangeItem.ProductVariantId;
        var remaining = afterSale.ExchangeItem.Quantity;

        // Ưu tiên kho đã nhận hàng trả, rồi kho gần địa chỉ giao; chỉ kho có provider cho tuyến
        var candidates = await OrderWarehousesForAsync(
            preferredWarehouseId: afterSale.OptedWarehouseId,
            lat: (afterSale.AfterSaleDeliveryAddressSnapshot ?? afterSale.AfterSalePickUpAddressSnapshot).Latitude,
            lng: (afterSale.AfterSaleDeliveryAddressSnapshot ?? afterSale.AfterSalePickUpAddressSnapshot).Longitude);

        var allocations = new List<(Warehouse Warehouse, int Quantity)>();

        foreach (var warehouse in candidates)
        {
            if (remaining == 0)
                break;

            if (!await HasRouteProviderAsync(warehouse, warehouse.Country?.CountryCode, destination.Country))
                continue;

            var stock = await _stockRepository.GetStockAsync(variantId, warehouse.Id);
            var take = Math.Min(remaining, Math.Max(0, stock?.Available ?? 0));

            if (take <= 0)
                continue;

            allocations.Add((warehouse, take));
            remaining -= take;
        }

        if (remaining > 0)
            throw new BadRequestException("Không đủ tồn kho để gửi hàng đổi, vui lòng thử lại khi có hàng.");

        // s15t: vật tư add-on của món thay thế đi cùng phần hàng đầu tiên, giữ tồn ở đúng kho đó; thiếu → 400
        var addOns = afterSale.ExchangeItem.AddOns.ToList();
        var materials = addOns.Where(x => x.MaterialVariantId != null && x.MaterialQuantity > 0)
            .GroupBy(x => x.MaterialVariantId!.Value)
            .Select(g => (VariantId: g.Key, Quantity: g.Sum(x => x.MaterialQuantity)))
            .ToList();
        var materialWarehouse = allocations[0].Warehouse;
        foreach (var (materialId, materialQuantity) in materials)
        {
            var stock = await _stockRepository.GetStockAsync(materialId, materialWarehouse.Id);
            if ((stock?.Available ?? 0) < materialQuantity)
                throw new BadRequestException(OrderService.MaterialOutOfStockMessage);
        }

        // Quy cách đóng gói theo add-on (hộp quà…) cho phần ước lượng kiện bên dưới
        var packagingAddOnIds = addOns.Where(x => x.PackagingEffect != AddOnPackagingEffect.None).Select(x => x.AddOnId).ToList();

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            foreach (var (warehouse, quantity) in allocations)
            {
                await _inventoryService.ReserveStockAsync(new ReserveInventoryDto
                {
                    ProductVariantID = variantId,
                    WarehouseID = warehouse.Id,
                    ReservedProductQuantity = quantity
                });

                _packagingScope.Set([new OrderItemDto { ProductVariantId = variantId, Quantity = quantity, PackagingAddOnIds = packagingAddOnIds }]);
                var parcels = await EstimateParcelsAsync(variantId, quantity, afterSale.Item.OrderItemId);

                if (warehouse.Id == materialWarehouse.Id && materials.Count > 0)
                {
                    // Vật tư: giữ tồn + dòng trong kiện đầu (bán khi kiện rời kho, như hàng thay thế)
                    foreach (var (materialId, materialQuantity) in materials)
                    {
                        await _inventoryService.ReserveStockAsync(new ReserveInventoryDto
                        {
                            ProductVariantID = materialId,
                            WarehouseID = warehouse.Id,
                            ReservedProductQuantity = materialQuantity
                        });

                        var first = parcels[0].ParcelItems.First();
                        parcels[0].ParcelItems.Add(new ParcelItem
                        {
                            ProductVariantId = materialId,
                            Quantity = materialQuantity,
                            OrderItemId = first.OrderItemId,
                            OrderWarehouseItemId = first.OrderWarehouseItemId
                        });
                    }
                }

                await AddShipmentAsync(
                    afterSale,
                    warehouse.Id,
                    ShippingType.DeliveryShipment,
                    AfterSaleShipmentPurpose.Replacement,
                    parcels);
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await _unitOfWork.CommitTransactionAsync();
        }
        catch (DbUpdateException)
        {
            // Request song song đã tạo trước (unique index / tồn kho đổi): rollback, không giữ tồn lần 2
            await _unitOfWork.RollbackTransactionAsync();
            _unitOfWork.ClearChangeTracker();

            if (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Replacement) is not { Count: > 0 })
                throw;
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    private async Task EnsurePriceGapSettledAsync(AfterSales afterSale)
    {
        if (afterSale.IsPriceGapProcessed)
            return;

        if (afterSale.PriceGapAmount is > 0m)
        {
            var payment = await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, PaymentPurpose.AfterSalePriceGap);

            if (payment?.PaymentStatus != PaymentStatus.Paid)
                throw new BadRequestException("Khách chưa thanh toán phần chênh lệch của hàng đổi.");

            MarkPriceGapProcessed(afterSale, Now());
            return;
        }

        throw new BadRequestException("Chưa chốt chênh lệch giá của yêu cầu đổi hàng.");
    }

    // =========================================================
    // SEND BACK (kho → khách, hàng không đạt kiểm định)
    // =========================================================

    public async Task<AfterSaleLogisticsDto> CreateSendBackShipmentAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        await EnsureScopeAsync(afterSale, WarehouseAccess.Operate, cancellationToken);

        if (afterSale.InspectionStatus != InspectionStatus.Rejected || afterSale.OptedWarehouseId == null)
            throw new BadRequestException("Chỉ gửi trả hàng không đạt kiểm định đang ở kho.");

        if (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.SendBack) is { Count: > 0 })
            return await ToDtoAsync(afterSale);

        var payment = await _paymentRepository.GetAfterSalePaymentAsync(afterSaleId, PaymentPurpose.AfterSaleShipping);

        if (payment?.PaymentStatus != PaymentStatus.Paid)
            throw new BadRequestException("Khách chưa thanh toán phí vận chuyển nhận lại hàng.");

        var parcels = await EstimateParcelsAsync(
            afterSale.Item.ProductVariantId,
            afterSale.Item.ReturnQuantity,
            afterSale.Item.OrderItemId);

        // Hàng không đạt kiểm định không nằm trong tồn bán được: shipment này không đụng tồn kho
        await AddShipmentAsync(
            afterSale,
            afterSale.OptedWarehouseId.Value,
            ShippingType.DeliveryShipment,
            AfterSaleShipmentPurpose.SendBack,
            parcels);

        await SaveIdempotentAsync(cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    // =========================================================
    // VOID LABEL
    // =========================================================

    public async Task<AfterSaleLogisticsDto> VoidShipmentLabelAsync(int afterSaleId, int shipmentId, CancellationToken cancellationToken)
    {
        var shipment = await _packingRepository.GetShipmentForPackingAsync(shipmentId, cancellationToken);

        if (shipment == null || shipment.AftersaleId != afterSaleId)
            throw new NotFoundException("Không tìm thấy vận đơn của yêu cầu after-sale này.");

        if (shipment.LabelPurchaseStatus != LabelPurchaseStatus.Purchased)
            throw new BadRequestException("Vận đơn chưa mua label hoặc đang chờ đối soát.");

        if (shipment.Parcels.Any(x => x.Status != ParcelStatus.LabelPurchased))
            throw new BadRequestException("Hàng đã được carrier nhận, không thể hủy label.");

        var result = await _labelVoider.VoidAsync(shipment, cancellationToken);

        if (!result.Success)
            throw new BadRequestException(result.ErrorMessage ?? "Hãng vận chuyển từ chối hủy label.");

        shipment.Status = OrderWarehouseShipmentStatus.PackingConfirmed;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    // =========================================================
    // COMPLETION (tracking)
    // =========================================================

    public static void Complete(AfterSales afterSale, DateTime now)
    {
        afterSale.AfterSaleRequestStatus = AfterSaleRequestStatus.Completed;
        afterSale.CompletedAt ??= now;
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private async Task<AfterSales> LoadAsync(int afterSaleId, CancellationToken cancellationToken) =>
        await _afterSalesRepository.GetByIdAsync(afterSaleId, cancellationToken)
        ?? throw new NotFoundException("Không tìm thấy yêu cầu After-Sales.");

    private Task<List<OrderWarehouseShipment>> FindShipmentsAsync(int afterSaleId, AfterSaleShipmentPurpose purpose) =>
        _shipmentRepository.GetAllAsync(q => q
            .Include(x => x.OrderWarehouse)
            .Where(x => x.AftersaleId == afterSaleId && x.AfterSalePurpose == purpose));

    // Kho nhận hàng trả: còn hoạt động và có provider cho tuyến khách → kho. Đổi hàng: ưu tiên kho còn hàng
    // đổi (kho nhận cũng gửi hàng thay thế); rồi gần địa chỉ pickup; rồi kho đã giao hàng gốc.
    private async Task<Warehouse> SelectReceivingWarehouseAsync(AfterSales afterSale, Address pickup, CancellationToken cancellationToken)
    {
        var originalWarehouseIds = (await _orderWarehouseItemRepository.GetAllAsync(q => q
                .Include(x => x.OrderWarehouse)
                .Where(x => x.OrderItemId == afterSale.Item.OrderItemId)))
            .Select(x => x.OrderWarehouse.WarehouseId)
            .ToHashSet();

        var candidates = await OrderWarehousesForAsync(
            preferredWarehouseId: null,
            lat: afterSale.AfterSalePickUpAddressSnapshot.Latitude,
            lng: afterSale.AfterSalePickUpAddressSnapshot.Longitude,
            preferred: originalWarehouseIds);

        Warehouse? fallback = null;

        foreach (var warehouse in candidates)
        {
            if (!await HasRouteProviderAsync(warehouse, pickup.Country, warehouse.Country?.CountryCode))
                continue;

            if (afterSale.AfterSaleType != AfterSaleType.Exchange || afterSale.ExchangeItem == null)
                return warehouse;

            var stock = await _stockRepository.GetStockAsync(afterSale.ExchangeItem.ProductVariantId, warehouse.Id);

            if ((stock?.Available ?? 0) >= afterSale.ExchangeItem.Quantity)
                return warehouse;

            fallback ??= warehouse;
        }

        return fallback
            ?? throw new BadRequestException("Không có kho nào nhận được hàng trả theo tuyến của khách (chưa bật nhà vận chuyển).");
    }

    // Kho hoạt động: kho ưu tiên trước, rồi theo khoảng cách (nếu có tọa độ), rồi kho đã giao hàng gốc, rồi Id
    private async Task<List<Warehouse>> OrderWarehousesForAsync(int? preferredWarehouseId, double? lat, double? lng, ISet<int>? preferred = null)
    {
        var active = await _warehouseRepository.GetActiveWarehouseAsync();
        var withLocations = await _warehouseRepository.GetByWarehouseIds(active.Select(x => x.Id).ToList());

        double Distance(Warehouse w) =>
            lat.HasValue && lng.HasValue && w.Latitude.HasValue && w.Longitude.HasValue
                ? GeoDistanceCalculator.HaversineDistanceKm(w.Latitude, w.Longitude, lat, lng) ?? double.MaxValue
                : double.MaxValue;

        return withLocations
            .OrderBy(x => x.Id == preferredWarehouseId ? 0 : 1)
            .ThenBy(Distance)
            .ThenBy(x => preferred != null && preferred.Contains(x.Id) ? 0 : 1)
            .ThenBy(x => x.Id)
            .ToList();
    }

    private async Task<bool> HasRouteProviderAsync(Warehouse warehouse, string? from, string? to) =>
        (await _providerAvailability.GetProvidersForRouteAsync(warehouse.Id, from, to)).Count > 0;

    // Kiện ước tính từ packaging spec (khách tự đóng gói hàng trả; kho chỉnh spec thực tế nếu cần)
    private async Task<List<Parcel>> EstimateParcelsAsync(int productVariantId, int quantity, int orderItemId)
    {
        var estimated = await _parcelEstimationService.EstimateAsync(
        [
            new OrderItemAvailable { productVariantId = productVariantId, Quantity = quantity }
        ]);

        if (estimated.Count == 0 || estimated.Any(x =>
                x.EstimateStatus == ParcelEstimateStatus.MissingPackagingSpec ||
                x.ParcelWeight <= 0 || x.ParcelLength <= 0 || x.ParcelWidth <= 0 || x.ParcelHeight <= 0))
        {
            throw new BadRequestException("Sản phẩm chưa có packaging spec, không ước tính được kiện hàng.");
        }

        // Parcel item trỏ về dòng hàng gốc (truy vết); không tính vào số lượng đóng gói của đơn
        var originalLine = (await _orderWarehouseItemRepository.GetAllAsync(q => q
                .Where(x => x.OrderItemId == orderItemId)
                .OrderBy(x => x.Id)))
            .FirstOrDefault()
            ?? throw new NotFoundException("Không tìm thấy dòng phân bổ kho của sản phẩm gốc.");

        return estimated.Select(x => new Parcel
        {
            ParcelWeight = x.ParcelWeight,
            ParcelLength = x.ParcelLength,
            ParcelWidth = x.ParcelWidth,
            ParcelHeight = x.ParcelHeight,
            ParcelEstimationStatus = x.EstimateStatus,
            Message = x.Message,
            IsOverSized = x.Classification == ParcelClassification.Oversized,
            IsManuallyAdjusted = false,
            Status = ParcelStatus.PackingConfirmed,
            ParcelItems = x.EstimatedItems.Select(item => new ParcelItem
            {
                ProductVariantId = item.ProductVariantId,
                Quantity = item.Quantity,
                OrderItemId = orderItemId,
                OrderWarehouseItemId = originalLine.Id
            }).ToList()
        }).ToList();
    }

    private async Task AddShipmentAsync(
        AfterSales afterSale,
        int warehouseId,
        ShippingType shippingType,
        AfterSaleShipmentPurpose purpose,
        List<Parcel> parcels)
    {
        var now = Now();

        var shipment = new OrderWarehouseShipment
        {
            ShippingType = shippingType,
            AftersaleId = afterSale.Id,
            AfterSalePurpose = purpose,
            Status = OrderWarehouseShipmentStatus.PackingConfirmed,
            ShipmentPackingStatus = ShipmentPackingStatus.PackingConfirmed,
            LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
            CreatedAt = now,
            Parcels = parcels
        };

        var orderWarehouse = (await _orderWarehouseRepository.GetAllAsync(q => q
                .Include(x => x.Shipments)
                .Where(x => x.OrderId == afterSale.OrderId && x.WarehouseId == warehouseId)))
            .FirstOrDefault();

        if (orderWarehouse == null)
        {
            // Kho chưa từng giao đơn này: OrderWarehouse chỉ chứa shipment after-sale (không có item phân bổ)
            shipment.ShipmentNumber = 1;

            await _orderWarehouseRepository.AddAsync(new OrderWarehouse
            {
                OrderId = afterSale.OrderId,
                WarehouseId = warehouseId,
                Status = OrderWarehouseStatus.Pending,
                CreatedAt = now,
                Items = new List<OrderWarehouseItem>(),
                Shipments = new List<OrderWarehouseShipment> { shipment }
            });

            return;
        }

        shipment.OrderWarehouseId = orderWarehouse.Id;
        shipment.ShipmentNumber = orderWarehouse.Shipments.Count == 0
            ? 1
            : orderWarehouse.Shipments.Max(x => x.ShipmentNumber) + 1;

        await _shipmentRepository.AddAsync(shipment);
    }

    private async Task AddAfterSalePaymentAsync(AfterSales afterSale, PaymentPurpose purpose, decimal amount, DateTime now)
    {
        if (await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, purpose) != null)
            return;

        var vnPay = (await _paymentMethodRepository.GetAllAsync(q => q.Where(x => x.PaymentCode == VnPayCode && x.isActive)))
            .FirstOrDefault()
            ?? throw new BadRequestException("Chưa bật phương thức thanh toán VNPay cho khoản thu after-sale.");

        await _paymentRepository.AddAsync(new Payment
        {
            OrderId = afterSale.OrderId,
            AfterSaleId = afterSale.Id,
            Purpose = purpose,
            PaymentMethodId = vnPay.Id,
            PaymentStatus = PaymentStatus.Pending,
            Amount = amount,
            CreatedAt = now
        });
    }

    private async Task<decimal?> ToCurrencyAsync(decimal amount, string fromCurrency, string toCurrency, CancellationToken cancellationToken)
    {
        if (string.Equals(fromCurrency, toCurrency, StringComparison.OrdinalIgnoreCase))
            return amount;

        return (await _currencyConverter.TryConvertAsync(amount, fromCurrency, toCurrency, cancellationToken))?.Amount;
    }

    // Unique index chặn tạo trùng khi 2 request chạy song song: request thua coi như đã có (idempotent)
    private async Task SaveIdempotentAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogInformation("After-sale logistics: bản ghi đã được tạo bởi request khác ({Error}).", ex.GetType().Name);
            _unitOfWork.ClearChangeTracker();
        }
    }

    private async Task<AfterSaleLogisticsDto> ToDtoAsync(AfterSales afterSale)
    {
        var shipments = await _shipmentRepository.GetAllAsync(q => q
            .Include(x => x.OrderWarehouse)
            .Include(x => x.Parcels)
            .Where(x => x.AftersaleId == afterSale.Id && x.AfterSalePurpose != null)
            .OrderBy(x => x.Id));

        var payments = await _paymentRepository.GetAfterSalePaymentsAsync(afterSale.Id);

        return new AfterSaleLogisticsDto
        {
            AfterSaleId = afterSale.Id,
            OrderId = afterSale.OrderId,
            AfterSaleType = afterSale.AfterSaleType,
            Status = afterSale.AfterSaleRequestStatus,
            InspectionStatus = afterSale.InspectionStatus,
            ReceivingWarehouseId = afterSale.OptedWarehouseId,
            ReturnHandoverDeadline = afterSale.ReturnHandoverDeadline,
            ReturnHandedOverAt = afterSale.ReturnHandedOverAt,
            HandoverOverdueAt = afterSale.HandoverOverdueAt,
            ReturnReceivedAt = afterSale.ReturnReceivedAt,
            RestockedAt = afterSale.RestockedAt,
            PriceGapAmount = afterSale.PriceGapAmount,
            IsPriceGapProcessed = afterSale.IsPriceGapProcessed,
            SendBackShippingAmount = afterSale.SendBackShippingAmount,
            CompletedAt = afterSale.CompletedAt,
            Shipments = shipments.Select(x => new AfterSaleShipmentDto
            {
                ShipmentId = x.Id,
                OrderId = x.OrderWarehouse.OrderId,
                WarehouseId = x.OrderWarehouse.WarehouseId,
                Purpose = x.AfterSalePurpose!.Value,
                Status = x.Status,
                LabelPurchaseStatus = x.LabelPurchaseStatus,
                ProviderCode = x.ShippingProviderCode,
                Carrier = x.Carrier,
                TrackingCode = x.TrackingCode,
                LabelUrl = x.LabelUrl,
                ParcelCount = x.Parcels.Count
            }).ToList(),
            Payments = payments.Select(x => new AfterSalePaymentDto
            {
                PaymentId = x.Id,
                Purpose = x.Purpose,
                Amount = x.Amount,
                Status = x.PaymentStatus,
                PaidAt = x.PaidAt
            }).ToList()
        };
    }
}

public class AfterSaleLogisticsDto
{
    public int AfterSaleId { get; set; }
    public int OrderId { get; set; }
    public AfterSaleType AfterSaleType { get; set; }
    public AfterSaleRequestStatus Status { get; set; }
    public InspectionStatus InspectionStatus { get; set; }
    public int? ReceivingWarehouseId { get; set; }
    public DateTime? ReturnHandoverDeadline { get; set; }
    public DateTime? ReturnHandedOverAt { get; set; }
    public DateTime? HandoverOverdueAt { get; set; }
    public DateTime? ReturnReceivedAt { get; set; }
    public DateTime? RestockedAt { get; set; }
    public decimal? PriceGapAmount { get; set; }
    public bool IsPriceGapProcessed { get; set; }
    public decimal? SendBackShippingAmount { get; set; }
    public DateTime? CompletedAt { get; set; }

    // Rate/mua label/đối soát: api/warehouse/orders/{OrderId}/warehouses/{WarehouseId}/packing/shipments/{ShipmentId}/...
    public List<AfterSaleShipmentDto> Shipments { get; set; } = [];
    public List<AfterSalePaymentDto> Payments { get; set; } = [];
}

public class AfterSaleShipmentDto
{
    public int ShipmentId { get; set; }
    public int OrderId { get; set; }
    public int WarehouseId { get; set; }
    public AfterSaleShipmentPurpose Purpose { get; set; }
    public OrderWarehouseShipmentStatus Status { get; set; }
    public LabelPurchaseStatus LabelPurchaseStatus { get; set; }
    public string? ProviderCode { get; set; }
    public string? Carrier { get; set; }
    public string? TrackingCode { get; set; }
    public string? LabelUrl { get; set; }
    public int ParcelCount { get; set; }
}

public class AfterSalePaymentDto
{
    public int PaymentId { get; set; }
    public PaymentPurpose Purpose { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTime? PaidAt { get; set; }
}

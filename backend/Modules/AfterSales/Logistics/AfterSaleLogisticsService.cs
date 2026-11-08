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

    // ── Trả hàng do khách (2026-11-01, design/change-of-mind-returns.md) ──
    // Phí gửi trả ước tính (khách → kho nhận) lúc khách gửi yêu cầu, theo tiền tệ đơn; cùng chọn kho / kiện / khai giá như lúc mua nhãn
    Task<decimal> QuoteCustomerReturnAsync(OrderItem item, int quantity, AfterSaleAddressSnapshot pickup, string currency, CancellationToken cancellationToken);
    // Duyệt yêu cầu tự gửi: gán kho nhận (khách xem địa chỉ ở logistics). Caller SaveChanges
    Task AssignSelfShipWarehouseAsync(AfterSales afterSale, CancellationToken cancellationToken);
    // Khách khai hãng + mã vận đơn tự gửi → ghi đã bàn giao
    Task<AfterSaleLogisticsDto> SubmitSelfShipAsync(int afterSaleId, SelfShipSubmitDto dto, CancellationToken cancellationToken);
    // Trước khi mua nhãn trả hàng: phí thật vượt tiền hoàn → tạo khoản khách trả phần chênh (VNPay) và chặn mua (409)
    Task EnsureReturnLabelCoveredAsync(int afterSaleId, decimal rate, string rateCurrency, CancellationToken cancellationToken);
    // Trước khi mua nhãn hàng đổi: khách chịu phí gửi hàng đổi (đổi ý, ExchangeShippingRules) mà chưa trả đủ → khoản VNPay + 409
    Task EnsureReplacementLabelCoveredAsync(int afterSaleId, int shipmentId, ShippingRateResultClassified rate, CancellationToken cancellationToken);
    // Admin duyệt mua nhãn hàng đổi vượt giá đã thu (shop chịu phần vượt, tới MaxLabelCost); miễn phần bù khách chưa trả của vận đơn
    Task<AfterSaleLogisticsDto> ApproveShippingVarianceAsync(int afterSaleId, int shipmentId, ApproveShippingVarianceDto dto, CancellationToken cancellationToken);
    // Trước khi khách mở link trả khoản gộp: báo phí quá hạn (AfterSales.ExchangeQuoteValidHours) và chưa có giao dịch → báo lại
    Task RefreshExchangeChargeIfStaleAsync(int afterSaleId, CancellationToken cancellationToken);
    // Báo cáo sổ chênh lệch phí ship đổi hàng (Admin): tổng đã thu / nhãn thật / lệch + từng dòng
    Task<ShippingVarianceReportDto> GetShippingVarianceReportAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken);
    // Hoàn tất đổi hàng: phí gửi hàng đổi khách đã trả (khoản gộp + phần bù) vượt phí nhãn thật → ghi khoản hoàn phần dư; trả về số đã ghi
    Task<decimal> SettleExchangeChargeOnCompletionAsync(int afterSaleId, CancellationToken cancellationToken);
    // Lúc ghi nghĩa vụ hoàn: số trừ = phí nhãn trả chưa được khách trả riêng, tối đa bằng tiền hàng
    Task<decimal> CustomerReturnShippingDeductionAsync(AfterSales afterSale, decimal productRefund, CancellationToken cancellationToken);
    // AS1: đóng yêu cầu khi khách không gửi trả — khách đã trả trước phần chênh phí ship và nhãn trả chưa mua / đã hủy → ghi khoản
    // hoàn toàn bộ (Pending). Trả câu ghi chú cho yêu cầu (null = không có khoản trả trước). Caller SaveChanges.
    Task<string?> SettleChargesOnCloseAsync(AfterSales afterSale, CancellationToken cancellationToken);
}

public class SelfShipSubmitDto
{
    public string? Carrier { get; set; }
    public string? TrackingCode { get; set; }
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
        IAfterSaleReturnMethods returnMethods,
        IBaseRepository<AfterSaleChargeLine> chargeLines,
        IBaseRepository<AfterSaleShippingVariance> variances,
        IBaseRepository<PaymentTransaction> paymentTransactions,
        IBusinessSettingsService businessSettings)
    {
        _variances = variances;
        _paymentTransactions = paymentTransactions;
        _businessSettings = businessSettings;
        _returnMethods = returnMethods;
        _chargeLines = chargeLines;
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
    private readonly IBaseRepository<AfterSaleChargeLine> _chargeLines;
    private readonly IBaseRepository<AfterSaleShippingVariance> _variances;
    private readonly IBaseRepository<PaymentTransaction> _paymentTransactions;
    private readonly IBusinessSettingsService _businessSettings;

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

        await CreateShipmentsOnceAsync(afterSaleId, AfterSaleShipmentPurpose.Return, async () =>
        {
            afterSale.OptedWarehouseId = warehouse.Id;
            await AddShipmentAsync(afterSale, warehouse.Id, ShippingType.ReturnShipment, AfterSaleShipmentPurpose.Return, parcels);
        }, cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    // ⚙️ Tạo vận đơn after-sale đúng một lần: khóa dòng after-sale trong transaction rồi kiểm lại → request song song xếp hàng,
    // bên sau thấy vận đơn đã có (không thêm OrderWarehouse / vận đơn thứ hai, không giữ tồn hai lần). Kho chưa từng giao đơn
    // tạo OrderWarehouse mới nên unique index (AftersaleId, Purpose, OrderWarehouseId) không chặn được trường hợp đó.
    private async Task CreateShipmentsOnceAsync(int afterSaleId, AfterSaleShipmentPurpose purpose, Func<Task> create,
        CancellationToken cancellationToken)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _afterSalesRepository.LockForUpdateAsync(afterSaleId, cancellationToken);
            if (await FindShipmentsAsync(afterSaleId, purpose) is { Count: > 0 })
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                return;
            }

            await create();
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await _unitOfWork.CommitTransactionAsync();
        }
        catch (DbUpdateException)
        {
            await _unitOfWork.RollbackTransactionAsync();
            _unitOfWork.ClearChangeTracker();
            if (await FindShipmentsAsync(afterSaleId, purpose) is not { Count: > 0 })
                throw;
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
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

        // Policy 21: chỉ hàng không lỗi mới nhập lại tồn bán được — đổi vì đổi ý, hoặc trả vì lý do phía khách (2026-11-01)
        var notDefective =
            (afterSale.AfterSaleType == AfterSaleType.Exchange && afterSale.ExchangeReason == ExchangeReason.MindChange) ||
            (afterSale.AfterSaleType == AfterSaleType.Return && afterSale.CustomerPaysReturnShipping);
        if (notDefective &&
            afterSale.RestockedAt == null &&
            afterSale.OptedWarehouseId != null)
        {
            await _inventoryService.RestockReturnedAsync(
                afterSale.Item.ProductVariantId,
                afterSale.OptedWarehouseId.Value,
                afterSale.Item.ReturnQuantity,
                afterSale.AfterSaleType == AfterSaleType.Return
                    ? $"Hàng trả (lý do phía khách) đạt kiểm định, after-sale {afterSale.Id}"
                    : $"Hàng đổi (đổi ý) đạt kiểm định, after-sale {afterSale.Id}",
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
        else if (gap > 0m && afterSale.CustomerPaysReplacementShipping)
        {
            // Khoản thu gộp (chênh lệch + phí gửi hàng đổi): báo phí ngay để khách trả một lần; chưa báo được (hết hàng / hãng lỗi)
            // → kho tạo hàng đổi sau sẽ báo lại (EnsurePriceGapSettledAsync)
            await TryCreateExchangeChargeAsync(afterSale);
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

        // Hàng đổi rẻ hơn / bằng giá mà khách chịu phí gửi hàng đổi: khoản thu gộp chỉ gồm phí gửi
        if (gap <= 0m && afterSale.CustomerPaysReplacementShipping)
            await TryCreateExchangeChargeAsync(afterSale);
    }

    private async Task TryCreateExchangeChargeAsync(AfterSales afterSale)
    {
        try
        {
            await EnsureExchangeChargeAsync(afterSale, CancellationToken.None);
        }
        catch (BadRequestException ex)
        {
            _logger.LogWarning("After-sale {Id}: chưa báo được khoản thu gộp lúc kiểm định ({Error}), báo lại khi tạo hàng đổi.", afterSale.Id, ex.Message);
        }
    }

    // Khoản thu gộp của đổi hàng (user 2026-11-01): một payment cho chênh lệch (>0) + phí gửi hàng đổi của từng kho trong kế hoạch,
    // mỗi phần một dòng AfterSaleChargeLine (đối soát). Đã có → trả lại. Caller SaveChanges (cùng transaction với kiểm định / tạo hàng đổi)
    private async Task<es.Payment> EnsureExchangeChargeAsync(AfterSales afterSale, CancellationToken cancellationToken)
    {
        var existing = await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, PaymentPurpose.AfterSaleExchangeCharge);
        if (existing != null)
            return existing;

        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var now = Now();
        var lines = new List<AfterSaleChargeLine>();
        var gap = Math.Max(0m, afterSale.PriceGapAmount ?? 0m);
        if (gap > 0m)
            lines.Add(NewChargeLine(afterSale.Id, AfterSaleChargeKind.PriceGap, Math.Ceiling(CurrencyPrecision.Round(gap, currency)), null, null, now));
        lines.AddRange(await QuoteShippingLinesAsync(afterSale, currency, now, cancellationToken));

        var total = lines.Sum(x => x.Amount);
        var payment = await AddAfterSalePaymentAsync(afterSale, PaymentPurpose.AfterSaleExchangeCharge, total, now);
        foreach (var line in lines)
        {
            line.Payment = payment;
            await _chargeLines.AddAsync(line);
        }
        afterSale.ExchangeChargeAmount = total;
        afterSale.ShippingQuoteIsFinal = AfterSaleChargeRules.PricingFromSetting(
            await _businessSettings.GetIntAsync(BusinessSettingKeys.AfterSalesExchangeShippingPricing, cancellationToken)) == ExchangeShippingPricing.QuotedPriceFinal;
        return payment;
    }

    // Một dòng phí gửi mỗi kho theo kế hoạch: cùng kiện, cùng giá khai (giá hàng đổi), cùng tuyến như nhãn sẽ mua → giá báo = giá nhãn;
    // ghi dịch vụ rẻ nhất (hãng|dịch vụ) để lúc mua nhãn dùng đúng dịch vụ đó
    private async Task<List<AfterSaleChargeLine>> QuoteShippingLinesAsync(AfterSales afterSale, string currency, DateTime now,
        CancellationToken cancellationToken)
    {
        var orderItem = await _orderItemRepository.GetByIdAsync(afterSale.Item.OrderItemId);
        var (allocations, _, packagingAddOnIds) = await PlanReplacementAsync(afterSale);
        var destination = await ReplacementDestinationAsync(afterSale);
        var variantId = afterSale.ExchangeItem!.ProductVariantId;
        var lines = new List<AfterSaleChargeLine>();
        foreach (var (warehouse, quantity) in allocations)
        {
            _packagingScope.Set([new OrderItemDto { ProductVariantId = variantId, Quantity = quantity, PackagingAddOnIds = packagingAddOnIds }]);
            var parcels = await EstimateParcelsAsync(variantId, quantity, afterSale.Item.OrderItemId);
            var quote = await CheapestRateOptionAsync(warehouse.Id, AfterSaleShipmentRouteResolver.WarehouseAddress(warehouse), destination, parcels,
                    orderItem, currency, cancellationToken,
                    declaredUnitValue: afterSale.ExchangeItem.UnitPriceSnapshot ?? afterSale.ExchangeItem.ProductVariant?.Price ?? 0m)
                ?? throw new BadRequestException($"Chưa báo được phí gửi hàng đổi từ kho {warehouse.WarehouseName}, thử lại sau.");
            // VNPay thu VND nguyên: làm tròn lên từng dòng → tổng payment = tổng các dòng
            var line = NewChargeLine(afterSale.Id, AfterSaleChargeKind.ReplacementShipping, Math.Ceiling(CurrencyPrecision.Round(quote.Amount, currency)),
                warehouse.Id, quantity, now);
            line.QuotedServiceKey = quote.ServiceKey;
            line.QuotedAt = now;
            lines.Add(line);
        }
        return lines;
    }

    public async Task RefreshExchangeChargeIfStaleAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var payment = await _paymentRepository.GetAfterSalePaymentAsync(afterSaleId, PaymentPurpose.AfterSaleExchangeCharge);
        if (payment is not { PaymentStatus: PaymentStatus.Pending } ||
            (await _paymentTransactions.GetAllAsync(q => q.Where(x => x.PaymentId == payment.Id))).Count > 0)
            return;

        var lines = await _chargeLines.GetAllAsync(q => q.AsTracking().Where(x => x.AfterSaleId == afterSaleId && x.PaymentId == payment.Id));
        var shipping = lines.Where(x => x.Kind == AfterSaleChargeKind.ReplacementShipping).ToList();
        var now = Now();
        var validHours = await _businessSettings.GetIntAsync(BusinessSettingKeys.AfterSalesExchangeQuoteValidHours, cancellationToken);
        if (shipping.Count == 0 || !shipping.Any(x => AfterSaleChargeRules.QuoteStale(x.QuotedAt ?? x.CreatedAt, now, validHours)))
            return;

        // Khách chưa trả gì: báo lại theo giá hãng hiện tại (kế hoạch kho có thể đổi theo tồn) — không bù / không hoàn về sau
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var fresh = await QuoteShippingLinesAsync(afterSale, currency, now, cancellationToken);
        // Hỏi hãng mất vài giây: trong lúc đó request khác có thể đã mở link theo giá cũ / IPN đã tới → giữ nguyên khoản (đổi số tiền lúc này thành "tiền sai số")
        if ((await _paymentTransactions.GetAllAsync(q => q.Where(x => x.PaymentId == payment.Id))).Count > 0)
        {
            _unitOfWork.ClearChangeTracker();
            return;
        }
        foreach (var old in shipping.Where(x => fresh.All(f => f.WarehouseId != x.WarehouseId)))
            _chargeLines.Delete(old);
        foreach (var line in fresh)
        {
            if (shipping.FirstOrDefault(x => x.WarehouseId == line.WarehouseId) is { } kept)
                (kept.Amount, kept.Quantity, kept.QuotedServiceKey, kept.QuotedAt) = (line.Amount, line.Quantity, line.QuotedServiceKey, line.QuotedAt);
            else
            {
                line.PaymentId = payment.Id;
                await _chargeLines.AddAsync(line);
            }
        }

        var tracked = (await _paymentRepository.GetAllAsync(q => q.AsTracking().Where(x => x.Id == payment.Id))).Single();
        tracked.Amount = lines.Where(x => x.Kind == AfterSaleChargeKind.PriceGap).Sum(x => x.Amount) + fresh.Sum(x => x.Amount);
        afterSale.ExchangeChargeAmount = tracked.Amount;
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Trạng thái khoản vừa đổi ngay trước khi ghi (concurrency token): không đổi gì, caller đọc lại
            _unitOfWork.ClearChangeTracker();
            _logger.LogInformation("After-sale {Id}: khoản gộp vừa đổi trạng thái, bỏ qua báo lại phí.", afterSaleId);
            return;
        }
        _logger.LogInformation("After-sale {Id}: báo lại phí gửi hàng đổi (quá {Hours} giờ), khoản gộp = {Amount}.", afterSaleId, validHours, tracked.Amount);
    }

    private static AfterSaleChargeLine NewChargeLine(int afterSaleId, AfterSaleChargeKind kind, decimal amount, int? warehouseId, int? quantity,
        DateTime now) => new()
    {
        AfterSaleId = afterSaleId,
        Kind = kind,
        Amount = amount,
        WarehouseId = warehouseId,
        Quantity = quantity,
        IdempotencyKey = AfterSaleChargeRules.LineKey(afterSaleId, kind, warehouseId),
        CreatedAt = now
    };

    // Kế hoạch gửi hàng đổi (chưa giữ tồn): kho nào gửi bao nhiêu, vật tư add-on, quy cách đóng gói. Dùng cho cả báo phí khoản thu gộp
    // lẫn lúc tạo vận đơn → hai bước chọn kho như nhau. Thiếu tồn / vật tư → 400
    private async Task<(List<(Warehouse Warehouse, int Quantity)> Allocations, List<(int VariantId, int Quantity)> Materials, List<int> PackagingAddOnIds)>
        PlanReplacementAsync(AfterSales afterSale)
    {
        var destination = await ReplacementDestinationAsync(afterSale);

        var variantId = afterSale.ExchangeItem!.ProductVariantId;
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
        var addOns = afterSale.ExchangeItem!.AddOns.ToList();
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

        return (allocations, materials, packagingAddOnIds);
    }

    private async Task<Address> ReplacementDestinationAsync(AfterSales afterSale) =>
        afterSale.AfterSaleDeliveryAddressSnapshot != null
            ? await _routes.SnapshotAddressAsync(afterSale.AfterSaleDeliveryAddressSnapshot)
            : await _routes.SnapshotAddressAsync(afterSale.AfterSalePickUpAddressSnapshot);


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

        var orderItem = (await _orderItemRepository.GetAllAsync(q => q.Where(x => x.Id == afterSale.Item.OrderItemId)))
            .FirstOrDefault();

        var cheapest = await CheapestRateAsync(
            warehouse.Id, AfterSaleShipmentRouteResolver.WarehouseAddress(warehouse), pickup, parcels, orderItem, currency, cancellationToken)
            ?? throw new BadRequestException("Chưa lấy được phí vận chuyển gửi trả hàng, vui lòng thử lại sau.");

        // Chiều về đã trả bằng label của hệ thống (khách tự gửi thì 0)
        var returnShipment = (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Return)).FirstOrDefault();
        var returnCost = returnShipment is { LabelPurchaseStatus: LabelPurchaseStatus.Purchased, ActualShippingRate: { } paid }
            ? await ToCurrencyAsync(paid, returnShipment.ActualShippingCurrency ?? currency, currency, cancellationToken) ?? 0m
            : 0m;

        // VNPay thu VND nguyên: làm tròn lên đơn vị nhỏ nhất của tiền tệ
        var total = Math.Ceiling(CurrencyPrecision.Round(cheapest + returnCost, currency));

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

        await EnsurePriceGapSettledAsync(afterSale, cancellationToken);

        var (allocations, materials, packagingAddOnIds) = await PlanReplacementAsync(afterSale);
        var variantId = afterSale.ExchangeItem.ProductVariantId;
        var materialWarehouse = allocations[0].Warehouse;

        await CreateShipmentsOnceAsync(afterSaleId, AfterSaleShipmentPurpose.Replacement, async () =>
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
        }, cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    private async Task EnsurePriceGapSettledAsync(AfterSales afterSale, CancellationToken cancellationToken)
    {
        // Khách chịu phí gửi hàng đổi: khoản thu gộp phải đã trả (chưa có → báo phí bây giờ, lưu, 409 — không giữ tồn khi chưa thu)
        if (afterSale.CustomerPaysReplacementShipping && afterSale.PriceGapAmount != null)
        {
            var hadCharge = await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, PaymentPurpose.AfterSaleExchangeCharge) != null;
            var charge = await EnsureExchangeChargeAsync(afterSale, cancellationToken);
            if (!hadCharge)
            {
                await SaveIdempotentAsync(cancellationToken);
                throw new ConflictException($"Đã yêu cầu khách thanh toán {charge.Amount:N0} (chênh lệch giá + phí gửi hàng đổi). Tạo hàng đổi sau khi khách thanh toán.");
            }
            if (charge.PaymentStatus != PaymentStatus.Paid)
                throw new BadRequestException("Khách chưa thanh toán khoản chênh lệch / phí gửi hàng đổi.");
            MarkPriceGapProcessed(afterSale, Now());
            return;
        }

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

        // Hàng không đạt kiểm định không nằm trong tồn bán được: shipment này không đụng tồn kho.
        // Khách tự gửi / mang tới cửa hàng: kho giữ hàng chưa có OrderWarehouse của đơn → cần khóa như vận đơn trả
        var warehouseId = afterSale.OptedWarehouseId.Value;
        await CreateShipmentsOnceAsync(afterSaleId, AfterSaleShipmentPurpose.SendBack, () =>
            AddShipmentAsync(afterSale, warehouseId, ShippingType.DeliveryShipment, AfterSaleShipmentPurpose.SendBack, parcels),
            cancellationToken);

        return await ToDtoAsync(await LoadAsync(afterSaleId, cancellationToken));
    }

    // =========================================================
    // VOID LABEL
    // =========================================================

    // Đóng yêu cầu: khoản chưa trả → Cancelled cùng lần lưu với việc đóng. PaymentStatus là concurrency token nên đua với IPN có kết cục rõ ràng:
    // IPN ghi trước → việc đóng thua, chạy lại thấy Paid → hoàn theo AS1; đóng ghi trước → IPN thua, cổng gửi lại thấy Cancelled → nghĩa vụ hoàn
    public async Task<string?> SettleChargesOnCloseAsync(AfterSales afterSale, CancellationToken cancellationToken)
    {
        foreach (var open in await _paymentRepository.GetAllAsync(q => q.AsTracking().Where(x => x.AfterSaleId == afterSale.Id && x.PaymentStatus == PaymentStatus.Pending)))
            open.PaymentStatus = PaymentStatus.Cancelled;

        var paid = await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, PaymentPurpose.AfterSaleReturnShippingDifference);
        if (paid == null || paid.PaymentStatus is not (PaymentStatus.Paid or PaymentStatus.PartiallyRefunded))
            return null;
        var shipments = await FindShipmentsAsync(afterSale.Id, AfterSaleShipmentPurpose.Return);
        if (ReturnShippingPrepaymentRules.LabelStillValid(shipments.Select(x => x.LabelPurchaseStatus)))
            return ReturnShippingPrepaymentRules.KeptNote;
        return await _paymentRefundService.AddAfterSalePrepaymentUnusedAsync(paid) ? ReturnShippingPrepaymentRules.RefundNote : null;
    }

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

    private async Task<es.Payment> AddAfterSalePaymentAsync(AfterSales afterSale, PaymentPurpose purpose, decimal amount, DateTime now,
        bool unique = true)
    {
        if (unique && await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, purpose) is { } existing)
            return existing;

        var vnPay = (await _paymentMethodRepository.GetAllAsync(q => q.Where(x => x.PaymentCode == VnPayCode && x.isActive)))
            .FirstOrDefault()
            ?? throw new BadRequestException("Chưa bật phương thức thanh toán VNPay cho khoản thu after-sale.");

        var payment = new Payment
        {
            OrderId = afterSale.OrderId,
            AfterSaleId = afterSale.Id,
            Purpose = purpose,
            PaymentMethodId = vnPay.Id,
            PaymentStatus = PaymentStatus.Pending,
            Amount = amount,
            CreatedAt = now
        };
        await _paymentRepository.AddAsync(payment);
        return payment;
    }

    // Giá rẻ nhất của tuyến (theo tiền tệ đơn). Kiện khai giá trị thực trả / đơn vị như nhãn (AfterSaleShipmentRouteResolver)
    // → phí báo = phí carrier thu. Dùng chung cho phí gửi trả lại (rule 23) và phí khách gửi trả (CM7)
    // declaredUnitValue: giá khai / đơn vị khi khác hàng của dòng (hàng đổi khai giá hàng đổi như nhãn — AfterSaleShipmentRouteResolver;
    // live 2026-11-01: khai giá hàng trả làm phí báo thấp hơn nhãn đúng phần bảo hiểm)
    private async Task<decimal?> CheapestRateAsync(int warehouseId, Address from, Address to, List<Parcel> parcels, OrderItem? orderItem,
        string currency, CancellationToken cancellationToken, decimal? declaredUnitValue = null) =>
        (await CheapestRateOptionAsync(warehouseId, from, to, parcels, orderItem, currency, cancellationToken, declaredUnitValue))?.Amount;

    // Giá rẻ nhất + dịch vụ của nó (hãng|dịch vụ) — khoản thu gộp ghi lại dịch vụ để lúc mua nhãn dùng đúng dịch vụ đã báo
    private async Task<(decimal Amount, string ServiceKey)?> CheapestRateOptionAsync(int warehouseId, Address from, Address to, List<Parcel> parcels,
        OrderItem? orderItem, string currency, CancellationToken cancellationToken, decimal? declaredUnitValue = null)
    {
        var paidUnit = declaredUnitValue ?? (orderItem is { Quantity: > 0 }
            ? OrderItemPricing.PaidProductAmount(orderItem) / orderItem.Quantity
            : 0m);

        var rates = await _shippingRateService.GetRatesForRouteAsync(
            warehouseId,
            from,
            to,
            parcels.Select(x => new ParcelSpecDto
            {
                TotalWeight = x.ParcelWeight,
                Length = x.ParcelLength,
                Width = x.ParcelWidth,
                Height = x.ParcelHeight,
                DeclaredValue = paidUnit * x.ParcelItems.Sum(i => i.Quantity)
            }).ToList());

        (decimal Amount, string ServiceKey)? cheapest = null;

        foreach (var rate in rates.Rates)
        {
            var amount = await ToCurrencyAsync(rate.Rate, rate.Currency, currency, cancellationToken);

            if (amount != null && (cheapest == null || amount < cheapest.Value.Amount))
                cheapest = (amount.Value, AfterSaleChargeRules.QuoteKey(rate));
        }

        return cheapest;
    }

    // =========================================================
    // TRẢ HÀNG DO KHÁCH (đổi ý / không giống hình) — 2026-11-01
    // =========================================================

    public async Task<decimal> QuoteCustomerReturnAsync(OrderItem item, int quantity, AfterSaleAddressSnapshot pickup, string currency,
        CancellationToken cancellationToken)
    {
        // Yêu cầu tạm (không lưu) để chọn kho nhận đúng như lúc tạo vận đơn trả hàng
        var probe = new AfterSales
        {
            AfterSaleType = AfterSaleType.Return,
            Item = new AfterSalesItem { OrderItemId = item.Id, ProductVariantId = item.ProductVariantID, ReturnQuantity = quantity },
            AfterSalePickUpAddressSnapshot = pickup
        };
        var from = await _routes.SnapshotAddressAsync(pickup);
        var warehouse = await SelectReceivingWarehouseAsync(probe, from, cancellationToken);
        var parcels = await EstimateParcelsAsync(item.ProductVariantID, quantity, item.Id);

        return await CheapestRateAsync(warehouse.Id, from, AfterSaleShipmentRouteResolver.WarehouseAddress(warehouse), parcels, item, currency, cancellationToken)
            ?? throw new BadRequestException("Chưa lấy được phí gửi trả hàng, vui lòng thử lại sau hoặc chọn mang tới cửa hàng / tự gửi.");
    }

    public async Task AssignSelfShipWarehouseAsync(AfterSales afterSale, CancellationToken cancellationToken)
    {
        if (afterSale.ReturnMethod != ReturnMethod.SelfShip || afterSale.OptedWarehouseId != null)
            return;
        var from = await _routes.SnapshotAddressAsync(afterSale.AfterSalePickUpAddressSnapshot);
        afterSale.OptedWarehouseId = (await SelectReceivingWarehouseAsync(afterSale, from, cancellationToken)).Id;
    }

    public async Task<AfterSaleLogisticsDto> SubmitSelfShipAsync(int afterSaleId, SelfShipSubmitDto dto, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        if (afterSale.UserId != _currentUserService.UserId)
            throw new NotFoundException("Không tìm thấy yêu cầu đổi / trả.");
        if (afterSale.ReturnMethod != ReturnMethod.SelfShip)
            throw new BadRequestException("Yêu cầu này không chọn tự gửi hàng.");
        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved)
            throw new BadRequestException("Yêu cầu phải được duyệt trước khi gửi hàng.");
        if (afterSale.ReturnReceivedAt != null)
            throw new ConflictException("Kho đã nhận hàng trả.");

        var carrier = dto.Carrier?.Trim();
        var tracking = dto.TrackingCode?.Trim();
        if (string.IsNullOrEmpty(carrier) || carrier.Length > 100 || string.IsNullOrEmpty(tracking) || tracking.Length > 100)
            throw new BadRequestException("Nhập tên đơn vị vận chuyển và mã vận đơn (tối đa 100 ký tự).");

        // Khai lại được (gõ nhầm) tới khi kho nhận hàng; mốc bàn giao giữ lần khai đầu
        (afterSale.SelfShipCarrier, afterSale.SelfShipTrackingCode) = (carrier, tracking);
        AfterSaleDeadlineRules.MarkHandedOver(afterSale, Now());
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(afterSale);
    }

    public async Task EnsureReturnLabelCoveredAsync(int afterSaleId, decimal rate, string rateCurrency, CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        if (!afterSale.CustomerPaysReturnShipping)
            return;

        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var cost = await ToCurrencyAsync(rate, rateCurrency, currency, cancellationToken)
            ?? throw new BadRequestException("Chưa quy đổi được phí gửi trả sang tiền tệ của đơn, thử lại sau.");
        // Trả hàng: trừ được vào tiền hoàn; đổi hàng (đổi ý, ExchangeShippingRules): không có tiền hoàn để trừ → khách trả đủ phí thật
        var deductible = 0m;
        if (afterSale.AfterSaleType == AfterSaleType.Return)
        {
            var orderItem = await _orderItemRepository.GetByIdAsync(afterSale.Item.OrderItemId)
                ?? throw new NotFoundException("Không tìm thấy sản phẩm của yêu cầu trả hàng.");
            deductible = CustomerPaidReturnRules.ProductRefund(orderItem, afterSale.Item.ReturnQuantity, currency);
        }
        await EnsureCustomerPrepaidAsync(afterSale, PaymentPurpose.AfterSaleReturnShippingDifference,
            ExchangeShippingRules.AmountDue(cost, deductible), cost, currency, "gửi trả",
            amount => afterSale.ReturnShippingDifferenceAmount = amount, cancellationToken);
    }

    public async Task EnsureReplacementLabelCoveredAsync(int afterSaleId, int shipmentId, ShippingRateResultClassified rate,
        CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        if (!afterSale.CustomerPaysReplacementShipping)
            return;

        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var cost = await ToCurrencyAsync(rate.Rate, rate.Currency, currency, cancellationToken)
            ?? throw new BadRequestException("Chưa quy đổi được phí gửi hàng đổi sang tiền tệ của đơn, thử lại sau.");
        var shipments = await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Replacement);
        var shipment = shipments.FirstOrDefault(x => x.Id == shipmentId)
            ?? throw new NotFoundException("Không tìm thấy vận đơn hàng đổi.");
        var warehouseId = shipment.OrderWarehouse.WarehouseId;
        var ofWarehouse = shipments.Where(x => x.OrderWarehouse.WarehouseId == warehouseId).Select(x => x.Id).ToHashSet();

        var lines = await ChargeLinesWithStatusAsync(afterSaleId);
        var unpaidTopUp = lines.Any(x => !x.Paid && x.Line.Kind == AfterSaleChargeKind.ReplacementShippingTopUp && x.Line.ShipmentId == shipmentId);
        var approved = (await _variances.GetAllAsync(q => q.Where(x =>
                x.AfterSaleId == afterSaleId && x.ShipmentId == shipmentId && x.Kind == ShippingVarianceKind.Approved)))
            .Select(x => x.ActualAmount).DefaultIfEmpty(0m).Max();
        if (approved >= cost)
            return;   // Admin đã duyệt mua nhãn tới mức này (shop chịu phần vượt)
        if (unpaidTopUp && await PendingTopUpAsync(afterSaleId, shipmentId) != null)
            throw new ConflictException("Khách chưa trả phần bù phí gửi hàng đổi.");

        var covered = AfterSaleChargeRules.CoveredShipping(lines, warehouseId, ofWarehouse);
        if (cost <= covered)
            return;

        if (afterSale.ShippingQuoteIsFinal)
        {
            // Giá đã báo là giá chốt: phải đúng dịch vụ đã báo; trôi giá trong ngưỡng an toàn → shop chịu (ghi sổ lúc hoàn tất)
            var quotedKey = lines.Select(x => x.Line)
                .FirstOrDefault(x => x.Kind == AfterSaleChargeKind.ReplacementShipping && x.WarehouseId == warehouseId)?.QuotedServiceKey;
            if (quotedKey != null && quotedKey != AfterSaleChargeRules.QuoteKey(rate))
                throw new ConflictException($"Chọn đúng dịch vụ đã báo phí cho khách ({quotedKey.Replace('|', ' ').Trim()}).");
            var tolerance = await _businessSettings.GetIntAsync(BusinessSettingKeys.AfterSalesShippingVarianceTolerancePercent, cancellationToken);
            if (AfterSaleChargeRules.WithinTolerance(cost, covered, tolerance))
                return;
            throw new ConflictException(
                $"Phí nhãn thật {cost:N0} {currency} vượt giá đã báo {covered:N0} {currency} quá {tolerance}%: Admin duyệt chênh lệch trước khi mua nhãn.");
        }

        // Theo phí thật: phần bù (một mỗi vận đơn, khóa unique); đã bù mà giá còn tăng → chọn dịch vụ rẻ hơn / Admin
        if (lines.Any(x => x.Line.Kind == AfterSaleChargeKind.ReplacementShippingTopUp && x.Line.ShipmentId == shipmentId))
            throw new ConflictException("Phí gửi hàng đổi đã tăng so với khoản khách đã trả: chọn dịch vụ rẻ hơn hoặc Admin duyệt chênh lệch.");

        var amount = Math.Ceiling(CurrencyPrecision.Round(AfterSaleChargeRules.TopUp(cost, covered), currency));
        var now = Now();
        var payment = await AddAfterSalePaymentAsync(afterSale, PaymentPurpose.AfterSaleReplacementShipping, amount, now, unique: false);
        var line = NewChargeLine(afterSaleId, AfterSaleChargeKind.ReplacementShippingTopUp, amount, warehouseId, null, now);
        line.ShipmentId = shipmentId;
        line.IdempotencyKey = AfterSaleChargeRules.TopUpKey(afterSaleId, shipmentId);
        line.Payment = payment;
        await _chargeLines.AddAsync(line);
        afterSale.ReplacementShippingAmount = amount;
        await SaveIdempotentAsync(cancellationToken);
        throw new ConflictException(
            $"Phí gửi hàng đổi thực tế {cost:N0} {currency} vượt số khách đã trả: đã yêu cầu khách trả thêm {amount:N0} {currency}. Mua nhãn sau khi khách thanh toán.");
    }

    public async Task<ShippingVarianceReportDto> GetShippingVarianceReportAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var rows = await _variances.GetAllAsync(q => q
            .Where(x => (from == null || x.CreatedAt >= from) && (to == null || x.CreatedAt < to))
            .OrderByDescending(x => x.Id)
            .Take(1000));
        var settled = rows.Where(x => x.Kind == ShippingVarianceKind.Settled).ToList();
        return new ShippingVarianceReportDto(
            settled.Count, settled.Sum(x => x.ChargedAmount), settled.Sum(x => x.ActualAmount), settled.Sum(x => x.Variance),
            rows.Count(x => x.Kind == ShippingVarianceKind.Approved),
            rows.Select(x => new AfterSaleShippingVarianceDto(x.Id, x.Kind, x.ShipmentId, x.ChargedAmount, x.ActualAmount, x.Variance, x.ByUserId,
                x.Reason, x.CreatedAt) { AfterSaleId = x.AfterSaleId }).ToList());
    }

    private async Task<es.Payment?> PendingTopUpAsync(int afterSaleId, int shipmentId)
    {
        var line = (await _chargeLines.GetAllAsync(q => q.Where(x => x.AfterSaleId == afterSaleId &&
            x.Kind == AfterSaleChargeKind.ReplacementShippingTopUp && x.ShipmentId == shipmentId))).FirstOrDefault();
        if (line == null)
            return null;
        var payment = (await _paymentRepository.GetAllAsync(q => q.AsTracking().Where(x => x.Id == line.PaymentId))).Single();
        return payment.PaymentStatus == PaymentStatus.Pending ? payment : null;
    }

    public async Task<AfterSaleLogisticsDto> ApproveShippingVarianceAsync(int afterSaleId, int shipmentId, ApproveShippingVarianceDto dto,
        CancellationToken cancellationToken)
    {
        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        var reason = dto.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500)
            throw new BadRequestException("Nhập lý do duyệt chênh lệch (tối đa 500 ký tự).");
        if (dto.MaxLabelCost <= 0m)
            throw new BadRequestException("Phí nhãn tối đa được duyệt phải lớn hơn 0.");
        var shipments = await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Replacement);
        var shipment = shipments.FirstOrDefault(x => x.Id == shipmentId)
            ?? throw new NotFoundException("Không tìm thấy vận đơn hàng đổi.");
        var warehouseId = shipment.OrderWarehouse.WarehouseId;
        var covered = AfterSaleChargeRules.CoveredShipping(await ChargeLinesWithStatusAsync(afterSaleId), warehouseId,
            shipments.Where(x => x.OrderWarehouse.WarehouseId == warehouseId).Select(x => x.Id).ToHashSet());
        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var now = Now();

        // Money trail: ai / khi nào / vì sao / tối đa bao nhiêu; phần bù khách chưa trả của vận đơn này được miễn (Cancelled)
        await _variances.AddAsync(new AfterSaleShippingVariance
        {
            AfterSaleId = afterSaleId, ShipmentId = shipmentId, Kind = ShippingVarianceKind.Approved, ChargedAmount = covered,
            ActualAmount = dto.MaxLabelCost, Variance = dto.MaxLabelCost - covered, Currency = currency,
            ByUserId = _currentUserService.UserId, Reason = reason, CreatedAt = now,
            IdempotencyKey = $"aftersale:{afterSaleId}:variance:approved:{shipmentId}:{now.Ticks}"
        });
        if (await PendingTopUpAsync(afterSaleId, shipmentId) is { } topUp)
            topUp.PaymentStatus = PaymentStatus.Cancelled;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(afterSale);
    }

    private async Task<List<(AfterSaleChargeLine Line, bool Paid)>> ChargeLinesWithStatusAsync(int afterSaleId)
    {
        var lines = await _chargeLines.GetAllAsync(q => q.Where(x => x.AfterSaleId == afterSaleId).OrderBy(x => x.Id));
        var paid = (await _paymentRepository.GetAfterSalePaymentsAsync(afterSaleId))
            .Where(x => x.PaymentStatus is PaymentStatus.Paid or PaymentStatus.PartiallyRefunded)
            .Select(x => x.Id)
            .ToHashSet();
        return lines.Select(x => (x, paid.Contains(x.PaymentId))).ToList();
    }

    public async Task<decimal> SettleExchangeChargeOnCompletionAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var lines = await ChargeLinesWithStatusAsync(afterSaleId);
        var charged = lines.Where(x => x.Paid && x.Line.Kind != AfterSaleChargeKind.PriceGap).Sum(x => x.Line.Amount);
        if (charged <= 0m)
            return 0m;

        var afterSale = await LoadAsync(afterSaleId, cancellationToken);
        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var actual = 0m;
        foreach (var label in (await FindShipmentsAsync(afterSaleId, AfterSaleShipmentPurpose.Replacement))
                     .Where(x => x.LabelPurchaseStatus == LabelPurchaseStatus.Purchased && x.ActualShippingRate != null))
        {
            actual += await ToCurrencyAsync(label.ActualShippingRate!.Value, label.ActualShippingCurrency ?? currency, currency, cancellationToken)
                ?? throw new BadRequestException("Chưa quy đổi được phí gửi hàng đổi sang tiền tệ của đơn, thử lại sau.");
        }

        // Thu dư (nhãn rẻ hơn giá báo / kho không dùng tới) → hoàn đúng phần dư, ưu tiên khoản thu gộp rồi tới phần bù
        // Giá chốt: khách không bù / không được hoàn lẻ — ghi một dòng sổ chênh lệch (đã thu, nhãn thật, lệch) cho báo cáo; idempotent
        if (afterSale.ShippingQuoteIsFinal)
        {
            var key = $"aftersale:{afterSaleId}:variance:settled";
            if ((await _variances.GetAllAsync(q => q.Where(x => x.IdempotencyKey == key))).Count == 0)
            {
                await _variances.AddAsync(new AfterSaleShippingVariance
                {
                    AfterSaleId = afterSaleId, Kind = ShippingVarianceKind.Settled, ChargedAmount = charged, ActualAmount = actual,
                    Variance = actual - charged, Currency = currency, CreatedAt = Now(), IdempotencyKey = key
                });
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            return 0m;
        }

        // Quyết toán chạy lại (outbox at-least-once) chỉ ghi phần chưa hoàn: trừ các khoản thu dư đã ghi cho yêu cầu này
        var alreadyRefunded = (await _paymentRefundService.GetAsync(null, 200, afterSaleId: afterSaleId))
            .Where(x => x.Reason == PaymentRefundReason.AfterSaleChargeOverpaid && x.Status != PaymentRefundStatus.Cancelled)
            .Sum(x => x.Amount);
        var over = AfterSaleChargeRules.Overpaid(charged, actual) - alreadyRefunded;
        if (over <= 0m)
            return 0m;
        var payments = (await _paymentRepository.GetAfterSalePaymentsAsync(afterSaleId))
            .Where(x => x.Purpose is PaymentPurpose.AfterSaleExchangeCharge or PaymentPurpose.AfterSaleReplacementShipping)
            .OrderByDescending(x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge)
            .ThenBy(x => x.Id)
            .ToList();
        var left = over;
        foreach (var payment in payments)
        {
            if (left <= 0m)
                break;
            left -= await _paymentRefundService.AddAfterSaleChargeOverpaidAsync(payment, left,
                $"Hoàn phí gửi hàng đổi thu dư (đã thu {charged:N0}, nhãn thật {actual:N0} {currency})");
        }
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return over - left;
    }

    // Khoản khách phải trả trước khi mua nhãn (phí thật của nhãn sắp mua): chưa có → tạo khoản VNPay + 409; chưa trả / trả thiếu → 409.
    // Không bao giờ mua nhãn khi phần của khách chưa thu đủ (user 2026-11-01). setAmount: snapshot số yêu cầu lên after-sale (sự kiện báo khách)
    private async Task EnsureCustomerPrepaidAsync(AfterSales afterSale, PaymentPurpose purpose, decimal need, decimal cost, string currency,
        string leg, Action<decimal> setAmount, CancellationToken cancellationToken)
    {
        if (need <= 0m)
            return;

        var payment = await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, purpose);
        if (payment is { PaymentStatus: PaymentStatus.Paid } && payment.Amount >= need)
            return;
        if (payment == null)
        {
            // VNPay thu VND nguyên: làm tròn lên
            var amount = Math.Ceiling(CurrencyPrecision.Round(need, currency));
            setAmount(amount);
            await AddAfterSalePaymentAsync(afterSale, purpose, amount, Now());
            await SaveIdempotentAsync(cancellationToken);
            throw new ConflictException(
                $"Phí {leg} thực tế {cost:N0} {currency}: đã yêu cầu khách trả trước {amount:N0} {currency}. Mua nhãn sau khi khách thanh toán.");
        }
        throw new ConflictException(payment.PaymentStatus == PaymentStatus.Paid
            ? $"Phí {leg} đã tăng so với khoản khách đã trả: chọn dịch vụ rẻ hơn hoặc Admin liên hệ khách."
            : $"Khách chưa trả phí {leg}.");
    }

    public async Task<decimal> CustomerReturnShippingDeductionAsync(AfterSales afterSale, decimal productRefund, CancellationToken cancellationToken)
    {
        if (!afterSale.CustomerPaysReturnShipping)
            return 0m;
        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        // Mang tới cửa hàng / tự gửi: không có nhãn của shop → phí 0 (CM8); khoản đã trả trước (nếu có) được hoàn lại qua điều chỉnh âm
        var label = (await FindShipmentsAsync(afterSale.Id, AfterSaleShipmentPurpose.Return))
            .FirstOrDefault(x => x.LabelPurchaseStatus == LabelPurchaseStatus.Purchased && x.ActualShippingRate != null);
        var cost = label == null
            ? 0m
            : await ToCurrencyAsync(label.ActualShippingRate!.Value, label.ActualShippingCurrency ?? currency, currency, cancellationToken)
              ?? throw new BadRequestException("Chưa quy đổi được phí gửi trả sang tiền tệ của đơn, thử lại sau.");
        var paid = await _paymentRepository.GetAfterSalePaymentAsync(afterSale.Id, PaymentPurpose.AfterSaleReturnShippingDifference);
        return CustomerPaidReturnRules.Deduction(cost, paid is { PaymentStatus: PaymentStatus.Paid } ? paid.Amount : 0m, productRefund);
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
            ReturnMethod = afterSale.ReturnMethod,
            CustomerPaysReturnShipping = afterSale.CustomerPaysReturnShipping,
            ReturnShippingQuote = afterSale.ReturnShippingQuote,
            ReturnShippingDifferenceAmount = afterSale.ReturnShippingDifferenceAmount,
            CustomerPaysReplacementShipping = afterSale.CustomerPaysReplacementShipping,
            ReplacementShippingAmount = afterSale.ReplacementShippingAmount,
            ExchangeChargeAmount = afterSale.ExchangeChargeAmount,
            ChargeLines = (await _chargeLines.GetAllAsync(q => q.Where(x => x.AfterSaleId == afterSale.Id).OrderBy(x => x.Id)))
                .Select(x => new AfterSaleChargeLineDto(x.Id, x.PaymentId, x.Kind, x.WarehouseId, x.ShipmentId, x.Quantity, x.Amount, x.QuotedServiceKey))
                .ToList(),
            ShippingQuoteIsFinal = afterSale.ShippingQuoteIsFinal,
            ShippingVariances = (await _variances.GetAllAsync(q => q.Where(x => x.AfterSaleId == afterSale.Id).OrderBy(x => x.Id)))
                .Select(x => new AfterSaleShippingVarianceDto(x.Id, x.Kind, x.ShipmentId, x.ChargedAmount, x.ActualAmount, x.Variance, x.ByUserId, x.Reason, x.CreatedAt))
                .ToList(),
            SelfShipCarrier = afterSale.SelfShipCarrier,
            SelfShipTrackingCode = afterSale.SelfShipTrackingCode,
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
    // 2026-11-01: trả hàng do khách — khách chịu phí gửi trả; phí ước tính lúc gửi yêu cầu; phần khách trả trước khi mua nhãn
    public ReturnMethod ReturnMethod { get; set; }
    public bool CustomerPaysReturnShipping { get; set; }
    public decimal? ReturnShippingQuote { get; set; }
    public decimal? ReturnShippingDifferenceAmount { get; set; }
    // Đổi vì đổi ý: khách chịu phí gửi hàng đổi + số đã yêu cầu trả trước (ExchangeShippingRules)
    public bool CustomerPaysReplacementShipping { get; set; }
    public decimal? ReplacementShippingAmount { get; set; }
    // Khoản thu gộp của đổi hàng + từng dòng (chênh lệch / phí gửi từng kho / phần bù) để đối soát
    public decimal? ExchangeChargeAmount { get; set; }
    public List<AfterSaleChargeLineDto> ChargeLines { get; set; } = [];
    // Chế độ giá chốt (snapshot) + sổ chênh lệch phí ship của yêu cầu
    public bool ShippingQuoteIsFinal { get; set; }
    public List<AfterSaleShippingVarianceDto> ShippingVariances { get; set; } = [];
    public string? SelfShipCarrier { get; set; }
    public string? SelfShipTrackingCode { get; set; }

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

// AS1 (user 2026-11-01): khoản khách trả trước phần chênh phí ship trả hàng khi yêu cầu đóng mà không có hàng trả
public static class ReturnShippingPrepaymentRules
{
    // Nhãn trả hàng còn hiệu lực ở hãng (đã mua / đang mua) → shop đã trả cước, không hoàn; chưa mua, mua lỗi, đã hủy → hoàn
    public static bool LabelStillValid(IEnumerable<LabelPurchaseStatus> labels) =>
        labels.Any(x => x.HoldsCarrierLabel());

    public const string RefundNote = "Đã tạo khoản hoàn phần chênh phí ship khách trả trước (nhãn trả hàng chưa mua / đã hủy).";
    public const string KeptNote = "Không hoàn phần chênh phí ship khách trả trước: nhãn trả hàng vẫn còn hiệu lực ở hãng (hủy nhãn trước khi đóng nếu muốn hoàn).";
}

public sealed record AfterSaleChargeLineDto(int Id, int PaymentId, AfterSaleChargeKind Kind, int? WarehouseId, int? ShipmentId, int? Quantity, decimal Amount,
    string? QuotedServiceKey);

public sealed record AfterSaleShippingVarianceDto(int Id, ShippingVarianceKind Kind, int? ShipmentId, decimal ChargedAmount, decimal ActualAmount,
    decimal Variance, int? ByUserId, string? Reason, DateTime CreatedAt)
{
    public int? AfterSaleId { get; init; }
}

// Settled*: các yêu cầu đã hoàn tất theo giá chốt (dương = shop chịu thêm); ApprovedCount: số lần Admin duyệt vượt ngưỡng
public sealed record ShippingVarianceReportDto(int SettledCount, decimal Charged, decimal Actual, decimal Variance, int ApprovedCount,
    List<AfterSaleShippingVarianceDto> Rows);

public sealed class ApproveShippingVarianceDto
{
    // Phí nhãn tối đa shop chấp nhận mua cho vận đơn này (theo tiền tệ đơn)
    public decimal MaxLabelCost { get; set; }
    public string? Reason { get; set; }
}

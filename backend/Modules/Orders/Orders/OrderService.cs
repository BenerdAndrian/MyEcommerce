using System.Text.Json;
using AutoMapper;
using es;
using Microsoft.Extensions.Options;
using InteractHub.Api.Infrastructure.Redis;
using Order = es.Order;

public partial class OrderService : IOrderService
{
    // So sánh tiền giữa checkout session và giá trị tính lại lúc đặt hàng
    private const decimal MoneyTolerance = 0.01m;

    private const string CheckoutChangedMessage =
        "Thông tin đơn hàng đã thay đổi so với lúc checkout, vui lòng checkout lại.";

    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IInventoryService _inventoryService;
    // s15v F&B: giữ / nhả / xuất theo dòng đơn (món làm khi gọi = nguyên liệu đã chụp)
    private readonly IOrderLineStock _lineStock;
    private readonly IRecipeBook _recipeBook;
    private readonly IModifierService _modifiers;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentService _paymentService;
    private readonly ICartRepository _cartRepository;
    private readonly ICartItemRepository _cartItemRepository;
    private readonly IPromotionEngine _promotionEngine;
    private readonly IShippingOptionService _shippingOptionService;
    private readonly ICheckoutShippingPlanner _checkoutShippingPlanner;
    // s15v O3-2: quầy đặt hộ khách (khách, cửa hàng, phương thức thu tại quầy)
    private readonly CounterCheckoutContext _counter;
    private readonly IVoucherService _voucherService;
    private readonly ICouponService _couponService;
    private readonly IPromotionUsageService _promotionUsageService;
    private readonly IUserAddressRepository _userAddressRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly ICodAvailabilityPolicy _codAvailabilityPolicy;
    private readonly ICodEligibility _codEligibility;
    private readonly IStockRepository _stockRepository;
    private readonly IProvinceRepository _provinceRepository;
    private readonly IWardRepository _wardRepository;
    private readonly UnpaidOrderOptions _unpaidOrderOptions;
    private readonly IBusinessSettingsService _businessSettings;
    private readonly ILoyaltyService _loyalty;
    private readonly IOrderPromotionRecorder _promotionRecorder;
    private readonly IAddOnSelectionResolver _addOnResolver;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService _currentUserService;
    // VX8b: lý do cho nhật ký đơn của lần lưu kế tiếp
    private readonly OrderAuditContext _audit;
    private readonly IDomainEventOutbox _domainEvents;
    private readonly IRedisService _redisService;
    private readonly IOnlinePaymentService _vnPayService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<OrderService> _logger;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly string _orderCurrency;

    public OrderService(
        IShipmentMethodRepository shipmentMethodRepository,
        IPaymentMethodRepository paymentMethodRepository,
        IProductVariantRepository productVariantRepository,
        IOrderRepository orderRepository,
        IInventoryService inventoryService,
        IOrderLineStock lineStock,
        IRecipeBook recipeBook,
        IModifierService modifiers,
        IPaymentRepository paymentRepository,
        IPaymentService paymentService,
        ICartRepository cartRepository,
        ICartItemRepository cartItemRepository,
        IPromotionEngine promotionEngine,
        IShippingOptionService shippingOptionService,
        ICheckoutShippingPlanner checkoutShippingPlanner,
        IVoucherService voucherService,
        ICouponService couponService,
        IPromotionUsageService promotionUsageService,
        IUserAddressRepository userAddressRepository,
        IPaymentTransactionRepository paymentTransactionRepository,
        ICodAvailabilityPolicy codAvailabilityPolicy,
        ICodEligibility codEligibility,
        IStockRepository stockRepository,
        IProvinceRepository provinceRepository,
        IWardRepository wardRepository,
        IOptions<UnpaidOrderOptions> unpaidOrderOptions,
        IBusinessSettingsService businessSettings,
        ILoyaltyService loyalty,
        IOrderPromotionRecorder promotionRecorder,
        IAddOnSelectionResolver addOnResolver,
        TimeProvider timeProvider,
        ICurrentUserService currentUserService,
        IDomainEventOutbox domainEvents,
        IRedisService redisService,
        IOnlinePaymentService vnPayService,
        IHttpContextAccessor httpContextAccessor,
        ILogger<OrderService> logger,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IOptions<StoreCurrencyOptions> storeCurrencyOptions,
        CounterCheckoutContext counter,
        OrderAuditContext audit)
    {
        _counter = counter;
        _audit = audit;
        _orderCurrency = CurrencyPrecision.Normalize(storeCurrencyOptions.Value.BaseCurrency);
        _shipmentMethodRepository = shipmentMethodRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _productVariantRepository = productVariantRepository;
        _orderRepository = orderRepository;
        _inventoryService = inventoryService;
        _lineStock = lineStock;
        _recipeBook = recipeBook;
        _modifiers = modifiers;
        _paymentRepository = paymentRepository;
        _paymentService = paymentService;
        _cartRepository = cartRepository;
        _cartItemRepository = cartItemRepository;
        _promotionEngine = promotionEngine;
        _shippingOptionService = shippingOptionService;
        _checkoutShippingPlanner = checkoutShippingPlanner;
        _voucherService = voucherService;
        _couponService = couponService;
        _promotionUsageService = promotionUsageService;
        _userAddressRepository = userAddressRepository;
        _paymentTransactionRepository = paymentTransactionRepository;
        _codAvailabilityPolicy = codAvailabilityPolicy;
        _codEligibility = codEligibility;
        _stockRepository = stockRepository;
        _provinceRepository = provinceRepository;
        _wardRepository = wardRepository;
        _unpaidOrderOptions = unpaidOrderOptions.Value;
        _businessSettings = businessSettings;
        _loyalty = loyalty;
        _promotionRecorder = promotionRecorder;
        _addOnResolver = addOnResolver;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
        _domainEvents = domainEvents;
        _redisService = redisService;
        _vnPayService = vnPayService;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    // =========================================================
    // PLACE ORDER
    // =========================================================
    //
    // Flow: lấy checkout session (Redis, gắn user) -> tính lại giá, promotion
    // (PromotionEngine), shipping (allocation lại theo method user đã chọn) ->
    // lệch so với session thì từ chối, yêu cầu checkout lại -> transaction:
    // order + items, OrderWarehouse/Shipment/Parcel, giữ tồn kho, giữ voucher,
    // ghi OrderPromotion, payment Pending, xóa cart item -> xóa session.

    public async Task<PlaceOrderResultDto> PlaceOrderAsync(
        string checkoutSessionId)
    {
        if (!Guid.TryParse(checkoutSessionId, out var sessionId))
        {
            throw new BadRequestException(
                "Mã phiên checkout không hợp lệ.");
        }

        // s15v O3-2: quầy đặt hộ → khách của phiên; phiên quầy chỉ đặt tại quầy, phiên của khách chỉ khách đặt
        var userId = _counter.CustomerOr(_currentUserService.UserId);

        var sessionKey = RedisKeys.CheckoutSession(userId, sessionId);

        var session =
            await _redisService.GetAsync<CheckoutSession>(sessionKey)
            ?? throw new NotFoundException(
                "Phiên checkout không tồn tại hoặc đã hết hạn.");

        if (session.UserId != userId || !_counter.Owns(session))
        {
            throw new ForbiddenException(
                "Phiên checkout không thuộc về bạn.");
        }

        if (session.CheckoutItems.Count == 0)
        {
            throw new BadRequestException(
                "Không có sản phẩm nào để đặt hàng.");
        }

        if (session.UserAddress == null && session.FulfilmentMethod == FulfilmentMethod.Delivery)
        {
            throw new BadRequestException(
                "Chưa có địa chỉ giao hàng.");
        }

        // Session tạo trước khi đổi tiền tệ cửa hàng (hoặc session cũ chưa có Currency)
        if (CurrencyPrecision.Normalize(session.Currency) != _orderCurrency)
        {
            throw new BadRequestException(CheckoutChangedMessage);
        }

        // 1d-online: khuyến mại / kế hoạch giao hàng theo tổng của variant (CheckoutLineRules — một chỗ)
        var items = CheckoutLineRules.ByVariant(session.CheckoutItems);

        // 1. Sản phẩm + giá
        var variants = await ValidateProductsAsync(session);

        // s15r: add-on kiểm + tính lại theo DB (tiền từng dòng phải khớp phiên)
        var addOnsByLine = await ResolveSessionAddOnsAsync(session);
        var addOnAmount = addOnsByLine.Values.SelectMany(x => x).Sum(x => x.Amount);
        // 1d-online: tùy chọn chế biến từng dòng kiểm lại theo cấu hình hiện tại (lựa chọn đã tắt / nhóm đổi → checkout lại)
        var lineChoices = await ResolveSessionModifiersAsync(session, variants);

        // 2. Promotion (auto + voucher/coupon) qua PromotionEngine
        var promotionResult =
            await _promotionEngine.RecalculatePromotionsAsync(
                items,
                session.UserAppliedImplementations,
                userId);

        var evaluation = promotionResult.Evaluation;

        var discountOnTotal =
            CheckoutPricing.RoundDiscount(evaluation.TotalDiscountAmount, _orderCurrency);

        EnsureSameAmount(discountOnTotal, session.DiscountOnTotal);

        // 3. Shipping: allocation lại theo method user đã chọn ở checkout (s15v CC1a: hoặc phương án nhận tại cửa hàng,
        //    cùng ICheckoutShippingPlanner với phiên checkout)
        var planned = await _checkoutShippingPlanner.BuildAsync(session, items);
        var plan = planned.Plan;

        var selectedMethods = SelectCheckoutMethods(session, plan, evaluation);

        var (shippingFee, shippingDiscount) =
            CheckoutPricing.CalculateSelectedShippingFee(
                plan.ItemOptions
                    .Select(x => (x.ProductVariantId, x.ShippingMethods)),
                evaluation,
                _orderCurrency);

        EnsureSameAmount(shippingFee, session.TotalShippingFee);
        EnsureSameAmount(shippingDiscount, session.DiscountShippingFee);

        var subtotal = session.CheckoutItems.Sum(x => variants[x.ProductVariantId].Price * x.Quantity);

        // s15q: điểm thưởng — điều kiện Admin phải còn như lúc khách chọn; số dư kiểm lại khi trừ điểm trong transaction
        var loyaltyDiscount = await ValidateLoyaltyRedemptionAsync(
            session, CheckoutPricing.GoodsAmount(subtotal, discountOnTotal, addOnAmount));

        // Tổng trước phí thu hộ (cơ sở của hạn mức COD và của phí thu hộ)
        var total =
            CheckoutPricing.CalculateOrderTotal(
                subtotal,
                discountOnTotal,
                addOnAmount,
                loyaltyDiscount,
                shippingFee,
                shippingDiscount,
                _orderCurrency);

        // 4. Thanh toán
        var paymentMethod =
            await _paymentService.ValidatePaymentMethodAsync(
                _counter.PaymentMethodId ?? session.PaymentMethodId);

        if (_counter.PaymentMethodId != null)
        {
            // Quầy thu tiền tại chỗ (tiền mặt / chuyển khoản), caller ghi đã thu trong cùng transaction
            if (!PaymentMethodRules.IsForChannel(paymentMethod, SalesChannel.Store))
                throw new BadRequestException("Thu tại quầy phải bằng phương thức tại quầy.");
        }
        else
        {
            // Không tin lựa chọn trong session: phương thức phải hợp cách nhận hàng; COD phải còn hỗ trợ cho địa chỉ giao
            if (!PaymentMethodRules.IsForCheckout(paymentMethod, session.FulfilmentMethod))
                throw new BadRequestException("Phương thức thanh toán không dùng được với cách nhận hàng đã chọn. " + CheckoutChangedMessage);
            // COD (design/cod.md): kiểm lại đủ điều kiện lúc đặt — thị trường, hãng của mọi kiện, hạn mức, khách bom hàng
            if (session.FulfilmentMethod == FulfilmentMethod.Delivery && paymentMethod.PaymentMethodType == PaymentMethodType.Cod)
            {
                var cod = await _codEligibility.CheckAsync(
                    userId,
                    session.UserAddress!.Country?.CountryCode,
                    CodEligibilityRules.SelectedProviders(session.Shipments),
                    total);
                if (!cod.Available)
                    throw new BadRequestException(cod.Reason + " " + CheckoutChangedMessage);
            }
        }

        // COD: phí thu hộ khách trả (shop đặt, mặc định 0) cộng vào tổng — cùng công thức với checkout (CodFeeRules); mức phí snapshot lên đơn
        var codFeeTerms = _counter.PaymentMethodId == null && session.FulfilmentMethod == FulfilmentMethod.Delivery
                          && paymentMethod.PaymentMethodType == PaymentMethodType.Cod
            ? await _codEligibility.FeeTermsAsync()
            : CodFeeTerms.None;
        var codFee = CodFeeRules.Fee(total, codFeeTerms, _orderCurrency);
        total += codFee;

        EnsureSameAmount(total, session.TotalPromotionAppliedOrderPrice);

        var shippingMethods = await _shipmentMethodRepository.GetAllAsync();

        // 5. Dựng fulfillment trong bộ nhớ (chưa gắn vào order)
        var fulfillment =
            BuildFulfillment(
                session.CheckoutItems
                    .GroupBy(x => x.ProductVariantId)
                    .Select(g => new FulfillmentLine(g.Key, g.Sum(x => x.Quantity), g.First().ProductName))
                    .ToList(),
                session.Currency,
                plan,
                selectedMethods);

        // s15r: vật tư add-on (bắt buộc, phân bổ trước quà): thiếu → 400
        var materials = await AllocateMaterialsAsync(CollectMaterialRequests(addOnsByLine, session.CheckoutItems), fulfillment);

        // Quà tặng: hàng thật từ kho đang giao đơn (decision 10); quà hết hàng bị bỏ, đơn vẫn đặt (user s15)
        var gifts =
            await AllocateGiftsAsync(
                OrderGiftRules.CollectGiftRequests(evaluation),
                fulfillment,
                materials);
        var giftAllocations = gifts.Allocated;

        // s15v O3-2: quầy đặt hộ chạy trong transaction của quầy (đặt đơn + thu tiền + két cùng commit) → tham gia, không mở mới
        var ownsTransaction = !_unitOfWork.HasActiveTransaction;
        if (ownsTransaction)
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            // Order + items trước để có OrderItemId cho ParcelItem
            var order =
                BuildOrder(
                    session,
                    userId,
                    variants,
                    fulfillment,
                    selectedMethods,
                    shippingMethods,
                    subtotal,
                    shippingFee,
                    discountOnTotal + shippingDiscount,
                    total,
                    giftAllocations,
                    addOnsByLine,
                    materials,
                    lineChoices);

            // s15v F&B 1b: món làm khi gọi chụp định lượng hiện tại lên dòng (giữ / xuất / hủy theo đúng lượng này); 1d: ± tùy chọn
            await ApplyRecipesAsync(order, variants.Values, lineChoices);

            // s15v CC1a: nhận tại cửa hàng — "địa chỉ giao" = địa chỉ cửa hàng, người nhận = người khách khai
            if (planned.PickupStore is { } pickupStore)
                OrderPickupRules.Apply(order, pickupStore, session.PickupContactName, session.PickupContactPhone);

            order.PromotionEvaluationJson = JsonSerializer.Serialize(evaluation);

            // s15v O3-2 (§10.2): đơn đặt hộ vẫn là đơn ONLINE (giá / khuyến mại / doanh số online), ghi cửa hàng + nhân viên đã hỗ trợ
            if (_counter.StoreId is { } assistingStoreId)
            {
                order.AssistedByStoreId = assistingStoreId;
                order.AssistedByUserId = _currentUserService.UserId;
            }

            if (session.LoyaltyPoints > 0)
            {
                order.LoyaltyPointsUsed = session.LoyaltyPoints;
                order.LoyaltyPointValue = session.LoyaltyTerms!.PointValue;
                order.LoyaltyDiscountAmount = loyaltyDiscount;
            }

            // Snapshot tiền thực trả theo item (cơ sở hoàn tiền, policy 5.2/6)
            ApplyItemPricingSnapshot(order, evaluation, discountOnTotal, plan.ItemOptions);

            // COD: phí thu hộ lên đơn + chia cho các dòng theo tiền sau giảm (nên chạy sau snapshot giảm giá);
            // GHN thu đủ theo kiện, hóa đơn có dòng riêng; không hoàn khi trả hàng
            order.CodFeeAmount = codFee;
            order.CodFeeFixedAmount = codFeeTerms.FixedAmount;
            order.CodFeePerMille = codFeeTerms.PerMille;
            OrderItemPricing.ApplyCodFee(order.OrderItems, codFee, order.Currency);

            // Hạn thanh toán chốt lúc tạo đơn (policy 8): admin đổi timeout sau đó chỉ áp cho đơn mới.
            // COD/không trả trước: không có hạn.
            if (paymentMethod.PaymentMethodType == PaymentMethodType.Online)
            {
                order.PaymentExpiresAt = order.CreatedAt.AddMinutes(
                    await _businessSettings.GetIntAsync(BusinessSettingKeys.UnpaidOnlineOrderTimeoutMinutes));
            }

            // Snapshot tên / SKU / option của từng dòng (kể cả quà): đơn cũ không đổi theo catalog
            var described = (await _productVariantRepository.GetAllProductVariantByIdsAsync(
                    order.OrderItems.Select(x => x.ProductVariantID).Distinct().ToList()))
                .ToDictionary(x => x.Id);
            foreach (var item in order.OrderItems)
                if (described.TryGetValue(item.ProductVariantID, out var variant))
                    OrderItemSnapshot.Apply(item, variant);

            await _orderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();

            // Lưu cùng transaction đặt hàng (commit bên dưới): đơn rollback thì không có thông báo
            _domainEvents.Add(new OrderPlaced(order.Id, userId));

            // s15q: trừ điểm (giữ cho đơn; hủy đơn → trả lại qua sự kiện). Không đủ điểm → 400, rollback cả đơn.
            if (order.LoyaltyPointsUsed > 0)
                await _loyalty.RedeemForOrderAsync(userId, order.Id, order.LoyaltyPointsUsed, order.LoyaltyDiscountAmount);

            AttachFulfillment(order, fulfillment);
            AttachMaterials(order, materials);
            AttachGifts(order, giftAllocations);

            // Giữ tồn kho theo từng warehouse đã phân bổ (kể cả quà tặng, vật tư add-on)
            foreach (var orderWarehouse in order.OrderWarehouses)
            {
                foreach (var item in orderWarehouse.Items)
                {
                    await _lineStock.ReserveAsync(item.OrderItemId, item.ProductVariantId, orderWarehouse.WarehouseId, item.Quantity);
                }
            }

            await ReservePromotionsAsync(
                order,
                session,
                evaluation);

            await _paymentService.CreateAsync(
                new CreatePaymentRequest
                {
                    OrderId = order.Id,
                    PaymentMethodId = paymentMethod.Id,
                    Amount = order.TotalAmount
                });

            if (session.IsFromCart)
            {
                await RemovePurchasedCartItemsAsync(userId, session.CheckoutItems);
            }

            await _unitOfWork.SaveChangesAsync();
            if (ownsTransaction)
                await _unitOfWork.CommitTransactionAsync();

            await _redisService.DeleteAsync(sessionKey);

            if (session.IsFromCart)
            {
                await _redisService.DeleteAsync(
                    RedisKeys.CartCalculation(userId));
            }

            return new PlaceOrderResultDto
            {
                OrderId = order.Id,
                TotalAmount = order.TotalAmount,
                PaymentMethodCode = paymentMethod.PaymentCode,
                // s15v O3-2: đơn đặt hộ — link VNPay do chính khách tạo trong tài khoản (link gắn chủ đơn), nhân viên không tạo hộ
                PaymentUrl = _counter.IsCounter ? null : await TryCreatePaymentUrlAsync(order.Id, paymentMethod),
                Notes = OrderGiftRules.DroppedGiftNotes(gifts)
            };
        }
        catch
        {
            if (ownsTransaction)
                await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Order đã commit: lỗi tạo URL (vd. VNPay chưa cấu hình) không hủy order,
    // khách tạo lại link qua POST api/payments/{orderId}/payment-url
    private async Task<string?> TryCreatePaymentUrlAsync(
        int orderId,
        PaymentMethods paymentMethod)
    {
        // Chỉ phương thức online có cổng (IPaymentProvider) mới có link thanh toán
        if (paymentMethod.PaymentMethodType != PaymentMethodType.Online)
            return null;

        try
        {
            return await _vnPayService.CreatePaymentUrlAsync(
                orderId,
                _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString()
                    ?? string.Empty);
        }
        catch (BadRequestException ex)
        {
            _logger.LogWarning(ex, "Không tạo được link thanh toán online cho order {OrderId}.", orderId);
            return null;
        }
    }

    // Variant phải còn bán và giá không đổi so với checkout
    private async Task<Dictionary<int, ProductVariants>> ValidateProductsAsync(
        CheckoutSession session)
    {
        var variantIds = session.CheckoutItems
            .Select(x => x.ProductVariantId)
            .Distinct()
            .ToList();

        var variants =
            await _productVariantRepository
                .GetAllProductVariantByIdsAsync(variantIds);

        if (variants.Count != variantIds.Count ||
            variants.Any(x => !ProductAvailability.IsSellable(x)))
        {
            throw new BadRequestException(
                "Một hoặc một vài sản phẩm không còn được bán. " + CheckoutChangedMessage);
        }

        var variantDict = variants.ToDictionary(x => x.Id);

        foreach (var item in session.CheckoutItems)
        {
            if (item.Quantity <= 0)
            {
                throw new BadRequestException(
                    "Số lượng sản phẩm không hợp lệ.");
            }

            if (Math.Abs(variantDict[item.ProductVariantId].Price - item.UnitPrice) >
                MoneyTolerance)
            {
                throw new BadRequestException(
                    $"Giá sản phẩm {item.ProductName} đã thay đổi. " + CheckoutChangedMessage);
            }
        }

        return variantDict;
    }

    private static void EnsureSameAmount(decimal actual, decimal expected)
    {
        if (Math.Abs(actual - expected) > MoneyTolerance)
        {
            throw new BadRequestException(CheckoutChangedMessage);
        }
    }

    // Method user đã chọn ở checkout cho từng item phải còn khả dụng trong
    // kết quả tính lại; áp reward shipping và đánh dấu chọn trên plan
    private static Dictionary<int, ShippingMethodType> SelectCheckoutMethods(
        CheckoutSession session,
        ShippingPlan plan,
        PromotionEvaluationResultDto evaluation)
    {
        var result = new Dictionary<int, ShippingMethodType>();

        // 1d-online: phương thức giao chọn theo món (tổng các dòng cùng món)
        foreach (var item in CheckoutLineRules.ByVariant(session.CheckoutItems))
        {
            var checkoutShipment = session.Shipments
                .FirstOrDefault(x => x.ProductVariantId == item.ProductVariantId)
                ?? throw new BadRequestException(CheckoutChangedMessage);

            var checkoutMethod =
                CheckoutPricing.GetSelectedMethod(
                    item.ProductVariantId,
                    checkoutShipment.ShippingMethods).Method;

            var option = plan.ItemOptions
                .FirstOrDefault(x => x.ProductVariantId == item.ProductVariantId);

            if (option == null ||
                option.Quantity != item.Quantity ||
                option.ShippingMethods.All(x => x.Method != checkoutMethod))
            {
                throw new BadRequestException(
                    "Phương thức vận chuyển đã chọn không còn khả dụng. " + CheckoutChangedMessage);
            }

            CheckoutPricing.ApplyShippingPromotions(
                item.ProductVariantId,
                option.ShippingMethods,
                evaluation);

            CheckoutPricing.SelectShippingMethod(
                item.ProductVariantId,
                option.ShippingMethods,
                checkoutMethod,
                null);

            result[item.ProductVariantId] = checkoutMethod;
        }

        return result;
    }

    // =========================================================
    // FULFILLMENT (OrderWarehouse -> Shipment -> Parcel)
    // =========================================================

    internal sealed class FulfillmentDraft
    {
        public Dictionary<int, OrderWarehouse> Warehouses { get; } = [];

        // ParcelItem chờ gán OrderItemId sau khi lưu order (kiện chứa nó: tách theo dòng — FulfillmentLineSplitter)
        public List<(ParcelItem ParcelItem, Parcel Parcel)> ParcelItems { get; } = [];

        // Variant -> warehouse giao nhiều nhất (OrderItem.WarehouseId)
        public Dictionary<int, int> PrimaryWarehouseByVariant { get; } = [];
    }

    private sealed record FulfillmentLine(int ProductVariantId, int Quantity, string Name);

    private static FulfillmentDraft BuildFulfillment(
        IReadOnlyList<FulfillmentLine> lines,
        string currency,
        ShippingPlan plan,
        Dictionary<int, ShippingMethodType> selectedMethods)
    {
        var draft = new FulfillmentDraft();

        // Mỗi nguồn = (method, allocation, các variant chọn method đó)
        var sources = new List<(ShippingMethodType Method, List<FulfillmentShipments> Shipments, HashSet<int> Variants)>();

        foreach (var group in selectedMethods.GroupBy(x => x.Value))
        {
            var variants = group.Select(x => x.Key).ToHashSet();

            if (group.Key == ShippingMethodType.Superfast)
            {
                foreach (var variantId in variants)
                {
                    var superFast = plan.SuperFastOptions
                        .FirstOrDefault(x => x.ProductVariantId == variantId);

                    if (superFast?.Fulfillment == null)
                    {
                        throw new BadRequestException(CheckoutChangedMessage);
                    }

                    sources.Add((group.Key, superFast.Fulfillment, [variantId]));
                }

                continue;
            }

            var optimizeType = group.Key switch
            {
                ShippingMethodType.Economy => ShippingOptimizationType.Economical,
                ShippingMethodType.Fastest => ShippingOptimizationType.Fastest,
                ShippingMethodType.StorePickup => ShippingOptimizationType.StorePickup,
                _ => throw new BadRequestException(
                    $"Phương thức vận chuyển {group.Key} không được hỗ trợ khi đặt hàng.")
            };

            var allocation = plan.BestAllocations
                .FirstOrDefault(x => x.OptimizeType == optimizeType)
                ?? throw new BadRequestException(CheckoutChangedMessage);

            sources.Add((group.Key, allocation.FulfillmentShipments, variants));
        }

        // Method đã chọn của từng variant (phí gốc = tổng phần của nó trong các shipment,
        // phí sau reward shipping)
        var selectedByVariant = plan.ItemOptions.ToDictionary(
            x => x.ProductVariantId,
            x => CheckoutPricing.GetSelectedMethod(
                x.ProductVariantId,
                x.ShippingMethods));

        // Phần phí (trước reward) của variant trong từng shipment, để chia phí sau reward
        var feePieces = new List<ShippingFeePiece>();

        var warehouseItems = new Dictionary<(int WarehouseId, int VariantId), OrderWarehouseItem>();

        foreach (var (method, shipments, variants) in sources)
        {
            foreach (var shipmentPlan in shipments.SelectMany(x => x.FulfillmentParcels))
            {
                // Chỉ lấy hàng thuộc nhóm method này; shipment dùng chung với
                // nhóm khác sẽ phải lấy rate lại khi đóng gói
                var parcels = shipmentPlan.Parcels
                    .Select(p => (
                        Parcel: p,
                        Items: p.Items
                            .Where(i => variants.Contains(i.ProductVariantId) && i.Quantity > 0)
                            .ToList()))
                    .Where(x => x.Items.Count > 0)
                    .ToList();

                if (parcels.Count == 0)
                    continue;

                var isFiltered =
                    parcels.Count != shipmentPlan.Parcels.Count ||
                    parcels.Any(x => x.Items.Count != x.Parcel.Items.Count);

                var rate = shipmentPlan.ShippingReponse?.Rates
                    .FirstOrDefault(x => x.Method == method)
                    ?? throw new BadRequestException(CheckoutChangedMessage);

                // Rate là phí cả shipment (kể cả hàng của nhóm method khác đi chung lúc
                // checkout): mỗi variant chỉ chịu phần của nó, như lúc checkout
                var grossShares = ShipmentFeeAllocation.Allocate(shipmentPlan, rate);

                var warehouseId = shipmentPlan.Warehouse.WarehouseID;

                if (!draft.Warehouses.TryGetValue(warehouseId, out var orderWarehouse))
                {
                    orderWarehouse = new OrderWarehouse
                    {
                        WarehouseId = warehouseId,
                        Status = OrderWarehouseStatus.Pending,
                        CreatedAt = DateTime.UtcNow,
                        Items = [],
                        Shipments = []
                    };

                    draft.Warehouses[warehouseId] = orderWarehouse;
                }

                var shipment = new OrderWarehouseShipment
                {
                    ShipmentNumber = orderWarehouse.Shipments.Count + 1,
                    ShippingType = ShippingType.DeliveryShipment,
                    Status = OrderWarehouseShipmentStatus.Packing,
                    ShipmentPackingStatus = ShipmentPackingStatus.Packing,
                    LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
                    CheckoutShippingMethod = method,
                    CheckoutShippingMethodName = method.ToString(),
                    CheckoutCarrier = rate.Carrier,
                    CheckoutService = rate.Service,
                    CheckoutDeliveryDays = rate.DeliveryDays,
                    CheckoutShippingCurrency = rate.Currency,
                    CheckoutShippingRate = rate.Rate,
                    CheckoutOriginalShippingRate = rate.OriginalRate,
                    CheckoutOriginalShippingCurrency = rate.OriginalCurrency,
                    CheckoutExchangeRate = rate.ExchangeRate,
                    CheckoutExchangeRateSource = rate.ExchangeRateSource,
                    CheckoutExchangeRateEffectiveAt = rate.ExchangeRateEffectiveAt,
                    CheckoutExchangeRateId = rate.ExchangeRateId,
                    CheckoutDeliveryDateGuaranteed = rate.DeliveryDateGuaranteed,
                    SelectedShippingMethod = method,
                    SelectedCarrier = rate.Carrier,
                    // Shipment bị tách khỏi phân bổ gốc -> external shipment không
                    // còn đúng, confirm packing sẽ lấy rate mới
                    IsManuallyAdjusted = isFiltered,
                    CreatedAt = DateTime.UtcNow
                };

                foreach (var (planParcel, planItems) in parcels)
                {
                    var isOversized =
                        planParcel.Classification == ParcelClassification.Oversized;

                    var parcel = new Parcel
                    {
                        Status = ParcelStatus.Packing,
                        ParcelEstimationStatus = isOversized
                            ? ParcelEstimateStatus.Oversized
                            : ParcelEstimateStatus.Normal,
                        IsOverSized = isOversized,
                        ParcelWidth = planParcel.ParcelSpecDto.Width,
                        ParcelLength = planParcel.ParcelSpecDto.Length,
                        ParcelHeight = planParcel.ParcelSpecDto.Height,
                        ParcelWeight = planParcel.ParcelSpecDto.TotalWeight
                    };

                    foreach (var planItem in planItems)
                    {
                        if (!warehouseItems.TryGetValue(
                                (warehouseId, planItem.ProductVariantId),
                                out var warehouseItem))
                        {
                            warehouseItem = new OrderWarehouseItem
                            {
                                ProductVariantId = planItem.ProductVariantId,
                                Type = OrderWarehouseItemType.Product,
                                CheckoutShippingType = method,
                                CheckoutShippingData = new CheckoutShippingData
                                {
                                    ShippingMethod = method.ToString(),
                                    ShippingCarrier = rate.Carrier,
                                    DeliveryDays =
                                        selectedByVariant[planItem.ProductVariantId].MaxDeliveryDays ?? 0
                                }
                            };

                            warehouseItems[(warehouseId, planItem.ProductVariantId)] = warehouseItem;
                            orderWarehouse.Items.Add(warehouseItem);
                        }

                        warehouseItem.Quantity += planItem.Quantity;

                        var parcelItem = new ParcelItem
                        {
                            ProductVariantId = planItem.ProductVariantId,
                            OrderWarehouseItem = warehouseItem,
                            Quantity = planItem.Quantity
                        };

                        parcel.ParcelItems.Add(parcelItem);
                        draft.ParcelItems.Add((parcelItem, parcel));
                    }

                    shipment.Parcels.Add(parcel);
                }

                foreach (var variantId in parcels
                             .SelectMany(x => x.Items)
                             .Select(x => x.ProductVariantId)
                             .Distinct())
                {
                    feePieces.Add(new ShippingFeePiece(
                        variantId,
                        shipment,
                        warehouseItems[(warehouseId, variantId)],
                        grossShares.GetValueOrDefault(variantId)));
                }

                if (!isFiltered)
                {
                    AddProviderMapping(shipment, shipmentPlan, rate);
                }

                orderWarehouse.Shipments.Add(shipment);
            }
        }

        // Phân bổ phải đủ đúng số lượng từng item
        foreach (var item in lines)
        {
            var allocated = warehouseItems
                .Where(x => x.Key.VariantId == item.ProductVariantId)
                .ToList();

            if (allocated.Sum(x => x.Value.Quantity) != item.Quantity)
            {
                throw new BadRequestException(
                    "Không đủ tồn kho để giao sản phẩm " + item.Name + ". " + CheckoutChangedMessage);
            }

            draft.PrimaryWarehouseByVariant[item.ProductVariantId] = allocated
                .OrderByDescending(x => x.Value.Quantity)
                .First().Key.WarehouseId;
        }

        ApplyShippingFeePieces(feePieces, selectedByVariant, currency);

        foreach (var orderWarehouse in draft.Warehouses.Values)
        {
            orderWarehouse.TotalQuantity = orderWarehouse.Items.Sum(x => x.Quantity);
            orderWarehouse.CheckoutShippingCost = orderWarehouse.Shipments.Sum(x => x.CheckoutShippingCost);
            orderWarehouse.ShipmentCount = orderWarehouse.Shipments.Count;
            orderWarehouse.ParcelCount = orderWarehouse.Shipments.Sum(x => x.Parcels.Count);
        }

        return draft;
    }

    // s15q: điểm khách chọn ở checkout — chương trình còn bật và điều kiện (giá trị điểm, %, tối thiểu) vẫn như lúc chọn,
    // số điểm vẫn hợp lệ với tiền hàng sau giảm giá tính lại; số dư kiểm lần cuối khi trừ (RedeemForOrderAsync).
    private async Task<decimal> ValidateLoyaltyRedemptionAsync(CheckoutSession session, decimal productAmountAfterDiscounts)
    {
        if (session.LoyaltyPoints <= 0)
            return 0m;

        var options = await _loyalty.GetRedeemOptionsAsync(session.UserId);
        if (!options.Enabled || session.LoyaltyTerms != options.Terms)
            throw new BadRequestException("Điều kiện dùng điểm thưởng vừa thay đổi. Vui lòng kiểm tra lại đơn hàng.");

        var error = LoyaltyRedeemRules.Validate(session.LoyaltyPoints, options.SpendablePoints, productAmountAfterDiscounts, options.Terms);
        if (error != null)
            throw new BadRequestException(error);

        var discount = CurrencyPrecision.Round(LoyaltyRedeemRules.Discount(session.LoyaltyPoints, options.Terms), _orderCurrency);
        EnsureSameAmount(discount, session.LoyaltyDiscountAmount);
        return discount;
    }

    private static void ApplyItemPricingSnapshot(
        Order order,
        PromotionEvaluationResultDto evaluation,
        decimal productDiscount,
        IEnumerable<ItemShippingOptionDto> itemOptions)
    {
        var items = order.OrderItems.ToList();
        var lineVariants = items.Where(x => !x.IsFreeLine).Select(x => x.ProductVariantID).ToHashSet();

        OrderItemPricing.ApplyProductDiscounts(items, evaluation, productDiscount, order.Currency);
        OrderItemPricing.ApplyLoyaltyDiscount(items, order.LoyaltyDiscountAmount, order.Currency);

        OrderItemPricing.ApplyShippingSnapshot(
            items,
            itemOptions
                .Where(x => lineVariants.Contains(x.ProductVariantId))
                .ToDictionary(
                    x => x.ProductVariantId,
                    x => CheckoutPricing.GetSelectedMethod(x.ProductVariantId, x.ShippingMethods)),
            order.Currency);
    }

    internal sealed record ShippingFeePiece(
        int VariantId,
        OrderWarehouseShipment Shipment,
        OrderWarehouseItem Item,
        decimal GrossShare);

    // Ghi phí ship đã chia vào shipment/warehouse item. Phần trước reward của variant phải
    // khớp phí checkout; phí sau reward của variant được chia lại theo phần trước reward
    // (largest remainder) nên tổng theo shipment/item luôn khớp tổng order.
    internal static void ApplyShippingFeePieces(
        List<ShippingFeePiece> pieces,
        Dictionary<int, ItemShippingMethodDto> selectedByVariant,
        string currency)
    {
        foreach (var group in pieces.GroupBy(x => x.VariantId))
        {
            var selected = selectedByVariant[group.Key];
            var list = group.ToList();

            if (Math.Abs(list.Sum(x => x.GrossShare) - selected.TotalShippingFee) > MoneyTolerance)
            {
                throw new BadRequestException(CheckoutChangedMessage);
            }

            var netShares = MoneyAllocator.Allocate(
                selected.TotalPromotionAppliedShippingFee,
                list.Select((x, index) => (index, x.GrossShare)).ToList(),
                currency);

            for (var i = 0; i < list.Count; i++)
            {
                var piece = list[i];
                var net = netShares[i];

                piece.Shipment.CheckoutShippingCost += net;
                piece.Item.CheckoutShippingFee += piece.GrossShare;
                piece.Item.CheckoutShippingDiscount += piece.GrossShare - net;
            }
        }

        foreach (var item in pieces.Select(x => x.Item).Distinct())
        {
            item.CheckoutShippingRatePerUnit = item.Quantity == 0
                ? 0m
                : (item.CheckoutShippingFee - item.CheckoutShippingDiscount) / item.Quantity;
        }
    }

    // External shipment lúc checkout: provider trả theo thứ tự parcel gửi lên
    private static void AddProviderMapping(
        OrderWarehouseShipment shipment,
        FulfillmentParcel shipmentPlan,
        ShippingRateResultClassified rate)
    {
        var externalShipments = shipmentPlan.ShippingReponse.Shipments;
        var parcels = shipment.Parcels.ToList();

        // Chỉ shipment tạo sẵn của chính provider báo giá rate đã chọn (EasyPost); provider tạo đơn
        // lúc mua label (GHN) không có gì để map ở bước đặt hàng
        var providerCode = LegacyShippingProvider.Resolve(rate.ProviderCode ?? shipmentPlan.ShippingReponse.ExternalProviderCode);

        if (externalShipments.Count == 0 ||
            externalShipments.Count != parcels.Count ||
            !string.Equals(
                LegacyShippingProvider.Resolve(shipmentPlan.ShippingReponse.ExternalProviderCode),
                providerCode,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var provider = new OrderWarehouseShipmentProvider
        {
            OrderWarehouseShipment = shipment,
            Provider = providerCode,
            ExternalOrderId = shipmentPlan.ShippingReponse.ExternalOrderId
        };

        for (var i = 0; i < parcels.Count; i++)
        {
            provider.Parcels.Add(new OrderWarehouseShipmentParcelProvider
            {
                OrderWarehouseShipmentProvider = provider,
                Parcel = parcels[i],
                ExternalShipmentId = externalShipments[i].ShipmentId,
                ExternalRateId = rate.RateId
            });
        }

        shipment.ProviderMappings.Add(provider);
    }

    // lineChoices (1d-online): tùy chọn của từng dòng phiên theo thứ tự dòng (null = đơn không qua phiên, vd. không đổi)
    private async Task ApplyRecipesAsync(Order order, IEnumerable<ProductVariants> variants, IReadOnlyList<List<ResolvedModifierChoice>>? lineChoices = null)
    {
        var byId = variants.ToDictionary(x => x.Id);
        var dishIds = byId.Values.Where(x => x.Product.StockTracking == ProductStockTracking.Recipe).Select(x => x.Id).ToList();
        IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>> recipes = dishIds.Count == 0
            ? new Dictionary<int, IReadOnlyList<RecipeComponent>>()
            : await _recipeBook.GetRecipesAsync(dishIds);
        if (dishIds.FirstOrDefault(x => !recipes.ContainsKey(x)) is var noRecipe and > 0)
            throw new BadRequestException(OrderLineStockRules.NoRecipeMessage(byId[noRecipe].SKU) + " " + CheckoutChangedMessage);
        var lines = order.OrderItems.Where(x => !x.IsFreeLine).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var choices = lineChoices != null && i < lineChoices.Count ? lineChoices[i] : [];
            var adjusted = choices.Count > 0 && recipes.TryGetValue(lines[i].ProductVariantID, out var recipe)
                ? ModifierRules.LineIngredients(recipe, lines[i].Quantity, choices)
                : null;
            OrderLineStockRules.ApplyRecipe(lines[i], byId[lines[i].ProductVariantID].Product.StockTracking, recipes, adjusted);
        }
    }

    // 1d-online: lựa chọn đã lưu trên dòng phiên phải còn dùng được (nhóm gắn món, đang bật, min–max) — kết quả theo thứ tự dòng
    private async Task<List<List<ResolvedModifierChoice>>> ResolveSessionModifiersAsync(CheckoutSession session, Dictionary<int, ProductVariants> variants)
    {
        var groups = await _modifiers.SnapshotsAsync(variants.Values.Select(x => x.ProductID).Distinct().ToList());
        var result = new List<List<ResolvedModifierChoice>>();
        foreach (var line in session.CheckoutItems)
        {
            try
            {
                var choices = ModifierRules.Resolve(groups.GetValueOrDefault(variants[line.ProductVariantId].ProductID) ?? [], line.ModifierOptionIds);
                if (!choices.Select(x => x.OptionId).Order().SequenceEqual(line.ModifierOptionIds.Order()))
                    throw new BadRequestException(CheckoutChangedMessage);
                result.Add(choices);
            }
            catch (BadRequestException ex) when (ex.Message != CheckoutChangedMessage)
            {
                throw new BadRequestException(ex.Message + " " + CheckoutChangedMessage);
            }
        }
        return result;
    }

    // s15v 1d-online: phân bổ theo variant → chia cho từng dòng đơn (nhiều dòng cùng món khác cấu hình)
    private static void AttachFulfillment(
        Order order,
        FulfillmentDraft draft)
    {
        FulfillmentLineSplitter.Assign(draft.Warehouses.Values, draft.ParcelItems, order.OrderItems, order.Currency);

        foreach (var orderWarehouse in draft.Warehouses.Values)
        {
            orderWarehouse.OrderId = order.Id;
            order.OrderWarehouses.Add(orderWarehouse);
        }
    }

    private Order BuildOrder(
        CheckoutSession session,
        int userId,
        Dictionary<int, ProductVariants> variants,
        FulfillmentDraft fulfillment,
        Dictionary<int, ShippingMethodType> selectedMethods,
        List<ShippingMethod> shippingMethods,
        decimal subtotal,
        decimal shippingFee,
        decimal discountAmount,
        decimal total,
        List<GiftAllocation> giftAllocations,
        Dictionary<int, List<CheckoutItemAddOn>> addOnsByLine,
        List<MaterialAllocation> materials,
        IReadOnlyList<List<ResolvedModifierChoice>> lineChoices)
    {
        // 1d-online: một dòng phiên = một OrderItem (cấu hình đồng nhất); cùng variant nhiều dòng được
        var lines = session.CheckoutItems
            .Select((x, i) => new OrderItem
            {
                ProductVariantID = x.ProductVariantId,
                Quantity = x.Quantity,
                UnitPrice = variants[x.ProductVariantId].Price,
                WarehouseId = fulfillment.PrimaryWarehouseByVariant[x.ProductVariantId],
                CustomerNote = x.CustomerNote,
                AddOns = addOnsByLine.GetValueOrDefault(i, []).Select(OrderAddOnRules.ToOrderItemAddOn).ToList(),
                Modifiers = lineChoices[i].Select(c => new OrderItemModifier { ModifierOptionId = c.OptionId, GroupName = c.GroupName, OptionName = c.OptionName }).ToList()
            })
            .ToList();

        // Order chỉ lưu 1 ShippingMethodId: method được nhiều item chọn nhất
        var mainMethodType = selectedMethods.Values
            .GroupBy(x => x)
            .OrderByDescending(x => x.Count())
            .First().Key;

        var mainMethod = shippingMethods
            .FirstOrDefault(x => x.ShipmentMethodType == mainMethodType)
            ?? throw new BadRequestException(
                "Không tìm thấy phương thức vận chuyển của đơn hàng.");

        var now = DateTime.UtcNow;

        var order = new Order
        {
            UserID = userId,
            OrderFulfillmentStatus = OrderFulfillmentStatus.PendingConfirmation,
            PaymentStatus = PaymentStatus.Pending,
            OrderReturnStatus = OrderReturnStatus.None,

            SubTotal = subtotal,
            ShippingFee = shippingFee,
            ShippingInsuranceSelected = session.ShippingInsuranceSelected,
            DiscountAmount = discountAmount,
            TotalAmount = total,
            Currency = _orderCurrency,

            ShippingMethodId = mainMethod.Id,
            CustomerNote = session.CustomerNote,

            CreatedAt = now,
            UpdatedAt = now,

            AddOnAmount = addOnsByLine.Values.SelectMany(x => x).Sum(x => x.Amount),

            OrderItems = lines
                // s15r: vật tư add-on (giá 0, gắn dòng cha)
                .Concat(BuildMaterialItems(materials, lines))
                // Quà tặng: giá 0, không có giá trị hoàn tiền
                .Concat(giftAllocations.Select(OrderGiftRules.NewGiftItem))
                .ToList()
        };

        // Nhận tại cửa hàng: caller ghi địa chỉ cửa hàng (OrderPickupRules)
        if (session.UserAddress != null)
            ApplyShippingAddress(order, session.UserAddress);

        return order;
    }

    // Snapshot địa chỉ giao (có cấu trúc, dùng lấy rate khi đóng gói)
    private static void ApplyShippingAddress(Order order, UserAddress address)
    {
        order.ReceiverName = address.ReceiverName;
        order.ReceiverPhone = address.ReceiverPhone;
        order.ShippingAddress = string.Join(", ", new[]
            {
                address.AddressDetail,
                address.WardName,
                address.ProvinceName,
                address.City,
                address.StateProvince,
                address.PostalCode,
                address.Country?.CountryName
            }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        order.UserAddressLatitude = address.Latitude;
        order.UserAddressLongitude = address.Longitude;
        order.ShippingCountryId = address.CountryId;
        order.ShippingStateProvince = address.StateProvince;
        order.ShippingCity = address.City;
        order.ShippingPostalCode = address.PostalCode;
        order.ShippingProvinceName = address.ProvinceName;
        order.ShippingWardName = address.WardName;
        order.ShippingAddressDetail = address.AddressDetail;
    }

    // Giữ chỗ lượt dùng + ghi OrderPromotion: một chỗ chung với quầy POS (OrderPromotionRecorder)
    private Task ReservePromotionsAsync(Order order, CheckoutSession session, PromotionEvaluationResultDto evaluation) =>
        _promotionRecorder.RecordAsync(order, session.UserAppliedImplementations, evaluation);

    // 1d-online: xóa đúng các dòng giỏ đã mua (CartItemId của dòng phiên); phiên cũ không có id → theo variant như trước
    private async Task RemovePurchasedCartItemsAsync(
        int userId,
        IReadOnlyList<CheckoutItem> lines)
    {
        var cart = await _cartRepository.GetByUserIdAsync(userId);

        if (cart == null)
            return;

        foreach (var line in lines)
        {
            var cartItem = line.CartItemId is { } cartItemId
                ? await _cartItemRepository.GetByCartIdAndIdAsync(cart.Id, cartItemId)
                : await _cartItemRepository.GetByCartIdAndProductVariantIdAsync(cart.Id, line.ProductVariantId);

            if (cartItem != null)
            {
                _cartItemRepository.Delete(cartItem);
            }
        }

        cart.UpdatedAt = DateTime.UtcNow;
    }

    // =========================================================
    // ORDER ITEM CHANGES
    // =========================================================
    //
    // Order đã có phân bổ kho, parcel, tồn kho giữ chỗ và payment theo đúng
    // số lượng lúc đặt; sửa item sẽ làm lệch tất cả -> chặn, khách hủy và đặt lại.

    public Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity)
    {
        throw new BadRequestException(
            "Không thể thay đổi sản phẩm sau khi đặt hàng. Vui lòng hủy đơn và đặt lại.");
    }

    public Task DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId)
    {
        throw new BadRequestException(
            "Không thể thay đổi sản phẩm sau khi đặt hàng. Vui lòng hủy đơn và đặt lại.");
    }

    // =========================================================
    // QUERIES
    // =========================================================

    public async Task<PagedResult<OrderResponseDto>> GetOrdersAsync(OrderQueryDto request)
    {
        var orders = await _orderRepository.QueryOrdersAsync(request);
        return _mapper.Map<PagedResult<OrderResponseDto>>(orders);
    }

    // Một đơn của khách hiện tại; đơn của người khác trả 404 như đơn không tồn tại (không lộ việc đơn có tồn tại)
    public Task<OrderDetailDto> GetMyOrderDetailAsync(int orderId) =>
        GetOrderDetailCoreAsync(orderId, _currentUserService.UserId);

    // Admin: chi tiết đơn bất kỳ, cùng nội dung với trang của khách (một chỗ dựng chi tiết)
    public Task<OrderDetailDto> GetOrderDetailAsync(int orderId) => GetOrderDetailCoreAsync(orderId, null);

    private async Task<OrderDetailDto> GetOrderDetailCoreAsync(int orderId, int? userId)
    {
        var order = await _orderRepository.GetOrderDetailAsync(orderId, userId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng này.");

        var detail = _mapper.Map<OrderDetailDto>(order);

        var payment = await _paymentRepository.GetOrderPaymentWithMethodAsync(orderId);
        if (payment != null)
        {
            detail.Payment = new OrderPaymentSummaryDto
            {
                PaymentMethodCode = payment.PaymentMethods.PaymentCode,
                PaymentMethodName = payment.PaymentMethods.PaymentName,
                IsOnline = payment.PaymentMethods.PaymentMethodType == PaymentMethodType.Online,
                Status = payment.PaymentStatus,
                Amount = payment.Amount,
                PaidAt = payment.PaidAt
            };
        }

        detail.Shipments = order.OrderWarehouses
            .SelectMany(w => w.Shipments.Select(s => new OrderShipmentSummaryDto
            {
                ShipmentId = s.Id,
                WarehouseId = w.WarehouseId,
                WarehouseName = w.Warehouse?.WarehouseName,
                Status = s.Status,
                ShippingMethodName = s.FulfillmentShippingMethodName ?? s.CheckoutShippingMethodName,
                Carrier = s.Carrier ?? s.SelectedCarrier ?? s.CheckoutCarrier,
                TrackingCode = s.TrackingCode,
                LabelPurchasedAt = s.LabelPurchasedAt,
                ParcelCount = s.Parcels?.Count ?? 0
            }))
            .OrderBy(x => x.ShipmentId)
            .ToList();

        return detail;
    }

    public async Task<List<OrderResponseDto>> GetMyOrdersAsync()
    {
        var orders =
            await _orderRepository.GetOrdersByUserIdAsync(
                _currentUserService.UserId);

        return _mapper.Map<List<OrderResponseDto>>(orders);
    }

    public async Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId)
    {
        var userOrders = await _orderRepository.GetOrdersByUserIdAsync(userId);
        return _mapper.Map<List<OrderResponseDto>>(userOrders);
    }

    // =========================================================
    // CANCEL (khách hủy khi order còn chờ xác nhận và chưa thanh toán)
    // =========================================================

    public async Task DeleteOrderByIdAsync(int orderId)
    {
        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng này.");

        if (order.UserID != _currentUserService.UserId)
        {
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");
        }

        if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled)
            return;
        _audit.Use("Khách hủy đơn khi chờ xác nhận");

        if (order.OrderFulfillmentStatus is OrderFulfillmentStatus.Delivered
            or OrderFulfillmentStatus.CustomerReceived
            or OrderFulfillmentStatus.Completed)
        {
            throw new BadRequestException(
                "Hàng đã được giao đến bạn, không thể hủy đơn. Nếu hàng có vấn đề, vui lòng yêu cầu trả hàng. Xin cảm ơn khách yêu ạ.");
        }

        if (order.OrderFulfillmentStatus != OrderFulfillmentStatus.PendingConfirmation)
        {
            throw new BadRequestException(
                "Trạng thái đơn hàng đã được xác nhận, vui lòng gửi request cancel cho nhà bán hàng.");
        }

        var payment =
            await _paymentRepository.GetPaymentByOrderId(orderId)
            ?? throw new NotFoundException(
                "không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");

        if (payment.PaymentStatus != PaymentStatus.Pending)
        {
            throw new BadRequestException(
                "Bạn đã thanh toán đơn hàng, nếu vẫn muốn hủy đơn, vui lòng gửi request cancel.");
        }

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await CancelOrderCoreAsync(order);

            // Giữ payment + giao dịch (Failed) như khi hết hạn thanh toán. Trước đây xóa payment:
            // lỗi FK (500) khi khách đã mở link VNPay, và IPN thành công tới muộn không tìm thấy
            // payment nên tiền đã thu không được ghi nhận để hoàn (session 7).
            payment.PaymentStatus = PaymentStatus.Failed;
            order.PaymentStatus = PaymentStatus.Failed;

            var transactions =
                await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id);

            foreach (var transaction in transactions.Where(x => x.PaymentStatus == PaymentStatus.Pending))
            {
                transaction.PaymentStatus = PaymentStatus.Failed;
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Hủy order (dùng cho cancel request được duyệt): trả tồn kho, trả voucher,
    // hủy status mọi cấp. Order phải được load kèm fulfillment. Caller SaveChanges.
    public async Task DeleteOrderByOrderEntityAsync(Order order)
    {
        if (order.OrderWarehouses.Count == 0)
        {
            order =
                await _orderRepository.GetWithFulfillmentAsync(order.Id)
                ?? throw new NotFoundException("Không tìm thấy đơn hàng này.");
        }

        await CancelOrderCoreAsync(order);
    }

    // =========================================================
    // EXPIRE UNPAID ONLINE ORDERS (worker)
    // =========================================================
    //
    // Đơn VNPay bỏ dở giữ tồn kho + lượt promotion vô thời hạn -> hủy sau TimeoutMinutes.
    // Dùng chung lõi hủy đơn; payment + giao dịch Pending -> Failed (giữ lại để audit).
    // Nếu IPN thành công tới sau khi đã hủy, VnPayService ghi nhận và log cần hoàn tiền.
    // Trước khi hủy: QueryDR các giao dịch VNPay Pending (IPN trễ) — đã thanh toán thì ghi nhận, chưa rõ thì hoãn.

    public async Task<List<int>> GetExpirableUnpaidOrderIdsAsync()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Đơn cũ (trước khi có PaymentExpiresAt): CreatedAt + Orders:UnpaidOnline:TimeoutMinutes
        return await _orderRepository.GetUnpaidOnlineOrderIdsExpiredAsync(
            now,
            now.AddMinutes(-_unpaidOrderOptions.TimeoutMinutes),
            200);
    }

    public async Task<bool> ExpireUnpaidOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        // Gọi VNPay ngoài DB transaction; bước hủy bên dưới kiểm lại ShouldExpire trên trạng thái mới
        if (!await ReconcileBeforeExpiryAsync(orderId, cancellationToken))
            return false;

        // Entity đã track từ bước đối soát là trạng thái cũ: IPN có thể vừa ghi Paid ở request khác
        _unitOfWork.ClearChangeTracker();

        return await CancelExpiredUnpaidCoreAsync(orderId, "Hệ thống: quá hạn thanh toán");
    }

    // Luật 65 (user 2026-11-05): Admin đóng tay khoản kẹt là "chưa thanh toán" sau khi kiểm trên cổng → bỏ bước hỏi cổng,
    // hủy đơn đúng như hết hạn (cùng điều kiện ShouldExpire, nhả hàng, giao dịch chờ → Failed). Chạy được trong transaction của caller.
    public async Task<bool> CloseUnpaidOrderAsNotPaidAsync(int orderId, string reason, CancellationToken cancellationToken = default)
    {
        _unitOfWork.ClearChangeTracker();
        return await CancelExpiredUnpaidCoreAsync(orderId, $"Admin đóng tay (chưa thanh toán): {reason}");
    }

    // Hủy đơn chờ thanh toán đã quá hạn (một chỗ cho hết hạn tự động và đóng tay); false = không còn đủ điều kiện, không đổi gì
    private async Task<bool> CancelExpiredUnpaidCoreAsync(int orderId, string auditReason)
    {
        var ownsTransaction = !_unitOfWork.HasActiveTransaction;
        if (ownsTransaction)
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            var order = await _orderRepository.GetWithFulfillmentAsync(orderId);
            var payment = order == null ? null : await _paymentRepository.GetPaymentByOrderId(orderId);
            var paymentMethod = payment == null ? null : await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId);

            if (order == null || payment == null || paymentMethod == null)
            {
                if (ownsTransaction)
                    await _unitOfWork.RollbackTransactionAsync();
                return false;
            }

            var transactions =
                await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id);

            var now = _timeProvider.GetUtcNow().UtcDateTime;

            if (!UnpaidOrderExpiryRules.ShouldExpire(
                    order,
                    payment,
                    paymentMethod,
                    transactions,
                    now,
                    _unpaidOrderOptions))
            {
                if (ownsTransaction)
                    await _unitOfWork.RollbackTransactionAsync();
                return false;
            }

            _audit.Use(auditReason);
            await CancelOrderCoreAsync(order);

            payment.PaymentStatus = PaymentStatus.Failed;
            order.PaymentStatus = PaymentStatus.Failed;

            foreach (var transaction in transactions.Where(x => x.PaymentStatus == PaymentStatus.Pending))
            {
                transaction.PaymentStatus = PaymentStatus.Failed;
            }

            await _unitOfWork.SaveChangesAsync();
            if (ownsTransaction)
                await _unitOfWork.CommitTransactionAsync();

            return true;
        }
        catch (Exception ex) when (ownsTransaction && ex is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException or ConflictException)
        {
            // IPN/thao tác khác đổi payment/tồn kho/đơn giữa lúc kiểm và lúc ghi: không hủy, lượt sau xét lại
            await _unitOfWork.RollbackTransactionAsync();
            _logger.LogWarning("Đơn {OrderId}: trạng thái thanh toán vừa thay đổi khi hủy quá hạn, hoãn tới lượt sau.", orderId);
            return false;
        }
        catch
        {
            // Trong transaction của caller (đóng tay): lỗi đi lên để caller rollback cả nhật ký
            if (ownsTransaction)
                await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // false = không hủy lượt này: chưa tới hạn, VNPay báo đã thanh toán (đã ghi nhận) hoặc chưa chắc chắn
    private async Task<bool> ReconcileBeforeExpiryAsync(int orderId, CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdAsync(orderId);
        var payment = order == null ? null : await _paymentRepository.GetPaymentByOrderId(orderId);
        var paymentMethod = payment == null ? null : await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId);

        if (order == null || payment == null || paymentMethod == null)
            return false;

        var transactions =
            await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (!UnpaidOrderExpiryRules.ShouldExpire(order, payment, paymentMethod, transactions, now, _unpaidOrderOptions))
            return false;

        var result = await _vnPayService.ReconcileBeforeExpiryAsync(orderId, now, cancellationToken);

        if (result.Outcome == PaymentReconcileOutcome.Paid)
            _logger.LogInformation("Đơn {OrderId} đã thanh toán tại VNPay (QueryDR), không hủy.", orderId);
        else if (result.Outcome == PaymentReconcileOutcome.Unknown)
            await RecordUnresolvedReconcileAsync(orderId, result.Reason, now);

        return result.Outcome == PaymentReconcileOutcome.NotPaid;
    }

    // QueryDR chưa chắc chắn: không hủy; ghi lần thử + lý do, hẹn lần sau (backoff có trần),
    // đủ ReconcileReviewAfterAttempts lần thì đánh dấu cần admin xem. Lượt thử vẫn tiếp tục.
    private async Task RecordUnresolvedReconcileAsync(int orderId, string reason, DateTime now)
    {
        // Bước đối soát có thể để lại entity bẩn (xung đột ghi): đọc lại trạng thái mới
        _unitOfWork.ClearChangeTracker();

        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);

        if (payment == null || payment.PaymentStatus != PaymentStatus.Pending)
            return;

        var needsReview = UnpaidOrderExpiryRules.RecordUnresolved(payment, reason, now, _unpaidOrderOptions);

        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            // Payment vừa đổi trạng thái (IPN): lượt sau xét trên trạng thái mới
            return;
        }

        if (needsReview)
        {
            _logger.LogError(
                "Đơn {OrderId}: VNPay chưa xác định được thanh toán sau {Attempts} lần ({Reason}); cần admin kiểm tra (api/admin/payments/vnpay/reconciliation).",
                orderId,
                payment.ReconcileAttempts,
                payment.LastReconcileResult);
        }
        else
        {
            _logger.LogWarning(
                "Đơn {OrderId}: chưa xác định được thanh toán VNPay ({Reason}), hoãn hủy tới {NextAt:o}.",
                orderId,
                payment.LastReconcileResult,
                payment.NextReconcileAt);
        }
    }

    private async Task CancelOrderCoreAsync(Order order)
    {
        // Entity đã load có thể cũ: khóa order + shipment rồi kiểm lại trên DB. Chặn (1) hủy 2 lần (trả tồn 2 lần)
        // khi 2 thao tác hủy chạy sát nhau, (2) hủy trong lúc kho vừa claim mua label (label cho đơn đã hủy).
        var locked = await _orderRepository.LockOrderForUpdateAsync(order.Id)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng này.");

        if (locked.Status == OrderFulfillmentStatus.Cancelled)
            throw new ConflictException("Đơn hàng vừa được hủy bởi thao tác khác.");

        if (locked.HoldsCarrierLabel)
        {
            throw new BadRequestException(
                "Đơn hàng đã mua label vận chuyển, cần hủy/void label trước khi hủy đơn.");
        }

        if (order.OrderWarehouses
            .SelectMany(x => x.Shipments)
            .Any(x => x.LabelPurchaseStatus.HoldsCarrierLabel()))
        {
            throw new BadRequestException(
                "Đơn hàng đã mua label vận chuyển, cần hủy/void label trước khi hủy đơn.");
        }

        foreach (var orderWarehouse in order.OrderWarehouses)
        {
            foreach (var item in orderWarehouse.Items)
            {
                await _lineStock.ReleaseAsync(item.OrderItemId, item.ProductVariantId, orderWarehouse.WarehouseId, item.Quantity);
            }

            foreach (var shipment in orderWarehouse.Shipments)
            {
                foreach (var parcel in shipment.Parcels)
                {
                    parcel.Status = ParcelStatus.Cancelled;
                }

                shipment.Status = OrderWarehouseShipmentStatus.Cancelled;
            }

            orderWarehouse.Status = OrderWarehouseStatus.Cancelled;
        }

        if (await _promotionUsageService.HasReservationsAsync(order.Id))
        {
            await _promotionUsageService.ReleaseAllAsync(order.Id, "Hủy đơn hàng");
        }
        else
        {
            // Order đặt trước khi có PromotionUsageReservation: trả theo OrderPromotion như cũ
            var orderPromotions =
                await _orderRepository.GetOrderPromotionsAsync(order.Id);

            await _voucherService.ReleaseVouchersAsync(
                orderPromotions
                    .Where(x => x.PromotionVoucherId.HasValue)
                    .Select(x => x.PromotionVoucherId!.Value)
                    .ToList(),
                OrderCustomer.RequireUserId(order));

            await _couponService.ReleaseCouponsAsync(
                orderPromotions
                    .Where(x => x.PromotionCouponId.HasValue)
                    .Select(x => x.PromotionCouponId!.Value)
                    .ToList());
        }

        // Không xóa order, chỉ chuyển state để lưu lại cho audit, thống kê
        order.OrderFulfillmentStatus = OrderFulfillmentStatus.Cancelled;
        order.UpdatedAt = DateTime.UtcNow;
    }

    // =========================================================
    // UPDATE ORDER INFO
    // =========================================================

    // Chỉ đổi người nhận/phương thức thanh toán; địa chỉ quyết định kho, parcel
    // và phí ship đã tính lúc đặt nên đổi địa chỉ phải hủy đơn và đặt lại.
    public async Task UpdateOrderByIdAsync(
        int orderId,
        UpdateOrderDto dto)
    {
        var order =
            await _orderRepository.GetByIdAsync(orderId)
            ?? throw new NotFoundException($"Không tìm thấy đơn hàng {orderId}.");

        if (order.UserID != _currentUserService.UserId)
        {
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");
        }

        if (order.OrderFulfillmentStatus != OrderFulfillmentStatus.PendingConfirmation)
        {
            throw new BadRequestException(
                "Đơn hàng của bạn đã được xét duyệt, không thể thay đổi thông tin đơn hàng.");
        }

        var payment =
            await _paymentRepository.GetPaymentByOrderId(orderId)
            ?? throw new NotFoundException(
                "Không tìm thấy thông tin trạng thái thanh toán của đơn hàng.");

        if (payment.PaymentStatus == PaymentStatus.Paid)
        {
            throw new BadRequestException(
                "Đơn hàng của bạn đã được thanh toán, không thể thay đổi thông tin đơn hàng.");
        }

        // ProvinceID/WardID: snapshot chỉ lưu tên (FullName lúc đặt) → đổi Id sang tên rồi so; Id không tồn tại = khác
        var requestedProvinceName = dto.ProvinceID is { } provinceId
            ? (await _provinceRepository.GetByIdAsync(provinceId))?.FullName ?? $"#{provinceId}"
            : null;
        var requestedWardName = dto.WardID is { } wardId
            ? (await _wardRepository.GetByIdAsync(wardId))?.FullName ?? $"#{wardId}"
            : null;

        if (!IsSameAddress(order, dto, requestedProvinceName, requestedWardName))
        {
            throw new BadRequestException(
                "Đổi địa chỉ giao hàng bằng PUT api/Order/{orderId}/shipping-address/{userAddressId} (chọn địa chỉ đã lưu).");
        }

        var currentPaymentMethod =
            await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId);

        var requestedPaymentMethod =
            await _paymentService.ValidatePaymentMethodAsync(dto.PaymentMethodId);

        if (currentPaymentMethod?.PaymentCode != "COD" &&
            requestedPaymentMethod.PaymentCode == "COD")
        {
            throw new BadRequestException(
                "Không thể chuyển đổi thanh toán online sang phương thức COD.");
        }

        payment.PaymentMethodId = requestedPaymentMethod.Id;

        order.ReceiverName = dto.ReceiverName;
        order.ReceiverPhone = dto.ReceiverPhone;
        order.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();
    }

    // Endpoint này không đổi địa chỉ: mọi trường địa chỉ được gửi mà khác snapshot → từ chối (trước s14 chỉ so
    // ShippingAddress, đổi City/StateProvince/PostalCode bị bỏ qua im lặng; trước s15 ProvinceID/WardID cũng vậy).
    // Tỉnh/phường so theo tên đã đổi từ Id (snapshot chỉ lưu tên).
    internal static bool IsSameAddress(Order order, UpdateOrderDto dto, string? requestedProvinceName, string? requestedWardName)
    {
        return Same(dto.ShippingAddress, order.ShippingAddressDetail) &&
               (dto.StateProvince == null || Same(dto.StateProvince, order.ShippingStateProvince)) &&
               (dto.City == null || Same(dto.City, order.ShippingCity)) &&
               (dto.PostalCode == null || Same(dto.PostalCode, order.ShippingPostalCode)) &&
               (requestedProvinceName == null || Same(requestedProvinceName, order.ShippingProvinceName)) &&
               (requestedWardName == null || Same(requestedWardName, order.ShippingWardName));

        static bool Same(string? requested, string? current) =>
            string.Equals(requested?.Trim() ?? "", current?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);
    }

    // =========================================================
    // CHANGE SHIPPING ADDRESS (decision 9: chỉ khi admin chưa xác nhận)
    // =========================================================
    //
    // Địa chỉ quyết định kho, parcel, rate và phí ship: tính lại toàn bộ như lúc đặt
    // (allocation mới, giữ method khách đã chọn nếu còn), trả tồn kho cũ, giữ tồn kho mới.
    // Giảm giá hàng giữ nguyên (không phụ thuộc địa chỉ); reward shipping theo item áp lại
    // từ snapshot lúc đặt. Đơn đã thanh toán chỉ đổi được khi tổng tiền không đổi.

    public async Task<PlaceOrderResultDto> ChangeShippingAddressAsync(
        int orderId,
        int userAddressId)
    {
        var userId = _currentUserService.UserId;
        var droppedGiftNotes = new List<string>();

        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng này.");

        if (order.UserID != userId)
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");

        if (order.FulfilmentMethod == FulfilmentMethod.StorePickup)
            throw new BadRequestException("Đơn nhận tại cửa hàng không có địa chỉ giao để đổi.");

        if (order.OrderFulfillmentStatus != OrderFulfillmentStatus.PendingConfirmation)
        {
            throw new BadRequestException(
                "Đơn hàng đã được xác nhận, không thể đổi địa chỉ giao hàng.");
        }

        if (order.OrderWarehouses
            .SelectMany(x => x.Shipments)
            .Any(x => x.LabelPurchaseStatus.HoldsCarrierLabel()))
        {
            throw new BadRequestException(
                "Đơn hàng đã mua label vận chuyển, không thể đổi địa chỉ giao hàng.");
        }

        if (string.IsNullOrWhiteSpace(order.PromotionEvaluationJson))
        {
            throw new BadRequestException(
                "Đơn hàng này không hỗ trợ đổi địa chỉ, vui lòng hủy đơn và đặt lại.");
        }

        var address =
            await _userAddressRepository.GetByIdAndUserIdAsync(userAddressId, userId)
            ?? throw new NotFoundException("Không tìm thấy địa chỉ giao hàng của bạn.");

        var evaluation =
            JsonSerializer.Deserialize<PromotionEvaluationResultDto>(order.PromotionEvaluationJson)
            ?? throw new BadRequestException("Không đọc được khuyến mãi của đơn hàng.");

        var payment =
            await _paymentRepository.GetPaymentByOrderId(orderId)
            ?? throw new NotFoundException("Không tìm thấy thông tin thanh toán của đơn hàng.");

        var paymentMethod =
            await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId)
            ?? throw new NotFoundException("Không tìm thấy phương thức thanh toán của đơn hàng.");

        // Đơn COD đổi địa chỉ: địa chỉ mới phải còn thuộc thị trường có COD
        if (paymentMethod.PaymentMethodType == PaymentMethodType.Cod && !_codAvailabilityPolicy.IsAvailable(address.Country?.CountryCode))
            throw new BadRequestException(CodEligibilityRules.MarketMessage);

        var lines = order.OrderItems
            .Where(x => !x.IsFreeLine)
            .GroupBy(x => x.ProductVariantID)
            .Select(g => new FulfillmentLine(g.Key, g.Sum(x => x.Quantity), $"#{g.Key}"))
            .ToList();

        var giftRequests = order.OrderItems
            .Where(x => x.IsGift && x.GiftPromotionId.HasValue)
            .Select(x => new GiftRequest(x.ProductVariantID, x.Quantity, x.GiftPromotionId!.Value, null))
            .ToList();

        var previousMethods = order.OrderWarehouses
            .SelectMany(x => x.Items)
            .Where(x => x.Type == OrderWarehouseItemType.Product)
            .GroupBy(x => x.ProductVariantId)
            .ToDictionary(x => x.Key, x => x.First().CheckoutShippingType);

        var shippingMethods = await _shipmentMethodRepository.GetAllAsync();

        var defaultMethod = shippingMethods
            .Where(x => x.IsActive && x.IsDefault)
            .OrderBy(x => x.Id)
            .FirstOrDefault()?
            .ShipmentMethodType;

        var isPaid = payment.PaymentStatus == PaymentStatus.Paid;

        // Lập phương án + báo giá carrier (HTTP) TRƯỚC transaction/khóa đơn: carrier chậm không giữ khóa đơn
        // (không chặn hủy / hết hạn / claim label của đơn này). Tồn đơn đang giữ được tính như còn trống;
        // trong transaction giữ tồn thật kiểm lại (ReserveStockAsync) → hết hàng giữa chừng thì rollback.
        var heldStock = new StockCredit(order.OrderWarehouses
            .SelectMany(w => w.Items.Select(i => (w.WarehouseId, i.ProductVariantId, i.Quantity))));

        var plan =
            await _shippingOptionService.BuildShippingPlanAsync(
                lines
                    .Select(x => new OrderItemDto
                    {
                        ProductVariantId = x.ProductVariantId,
                        Quantity = x.Quantity,
                        // s15r: add-on đóng gói của dòng (ApplyAsync tự bỏ add-on không đổi quy cách)
                        PackagingAddOnIds = order.OrderItems
                            .Where(i => !i.IsFreeLine && i.ProductVariantID == x.ProductVariantId)
                            .SelectMany(i => i.AddOns.Select(a => a.AddOnId))
                            .ToList()
                    })
                    .ToList(),
                address,
                ShippingInsurance.UnitValues(order.ShippingInsuranceSelected, order.OrderItems),
                heldStock);

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            // Khóa order rồi kiểm lại trên DB: admin vừa xác nhận / đơn vừa bị hủy (hết hạn, khách hủy) thì
            // không phân bổ lại (tránh giữ tồn cho đơn đã hủy hoặc trả tồn 2 lần)
            var locked = await _orderRepository.LockOrderForUpdateAsync(order.Id);

            if (locked == null ||
                locked.Status != OrderFulfillmentStatus.PendingConfirmation ||
                locked.HoldsCarrierLabel)
            {
                throw new ConflictException(
                    "Đơn hàng vừa thay đổi trạng thái, không thể đổi địa chỉ giao hàng.");
            }

            // Trả tồn kho + xóa phân bổ cũ trước khi giữ tồn theo phương án mới
            foreach (var orderWarehouse in order.OrderWarehouses)
            {
                foreach (var item in orderWarehouse.Items)
                {
                    await _lineStock.ReleaseAsync(item.OrderItemId, item.ProductVariantId, orderWarehouse.WarehouseId, item.Quantity);
                }
            }

            await _orderRepository.RemoveFulfillmentAsync(order.Id);
            await _unitOfWork.SaveChangesAsync();

            order.OrderWarehouses.Clear();

            var selectedMethods = new Dictionary<int, ShippingMethodType>();

            foreach (var line in lines)
            {
                var option = plan.ItemOptions
                    .FirstOrDefault(x => x.ProductVariantId == line.ProductVariantId);

                if (option == null ||
                    option.Quantity != line.Quantity ||
                    option.ShippingMethods.Count == 0)
                {
                    throw new BadRequestException(
                        "Không có phương thức vận chuyển phù hợp tới địa chỉ mới cho một số sản phẩm.");
                }

                CheckoutPricing.ApplyShippingPromotions(
                    line.ProductVariantId,
                    option.ShippingMethods,
                    evaluation);

                CheckoutPricing.SelectShippingMethod(
                    line.ProductVariantId,
                    option.ShippingMethods,
                    previousMethods.TryGetValue(line.ProductVariantId, out var previous)
                        ? previous
                        : null,
                    defaultMethod);

                selectedMethods[line.ProductVariantId] =
                    CheckoutPricing.GetSelectedMethod(line.ProductVariantId, option.ShippingMethods).Method;
            }

            var (shippingFee, shippingDiscount) =
                CheckoutPricing.CalculateSelectedShippingFee(
                    plan.ItemOptions
                        .Where(x => selectedMethods.ContainsKey(x.ProductVariantId))
                        .Select(x => (x.ProductVariantId, x.ShippingMethods)),
                    evaluation,
                    order.Currency);

            var productDiscount =
                CheckoutPricing.RoundDiscount(evaluation.TotalDiscountAmount, order.Currency);

            // Tổng trước phí thu hộ (phí ship mới)
            var total =
                CheckoutPricing.CalculateOrderTotal(
                    order.SubTotal,
                    productDiscount,
                    order.AddOnAmount,
                    order.LoyaltyDiscountAmount,
                    shippingFee,
                    shippingDiscount,
                    order.Currency);

            // Đơn COD: xét lại điều kiện COD với hãng / tổng mới (như lúc đặt) rồi tính lại phí thu hộ theo tổng mới,
            // với mức phí đã snapshot lúc đặt (admin đổi cài đặt sau đó không ảnh hưởng đơn này)
            decimal codFee;
            if (!isPaid && paymentMethod.PaymentMethodType == PaymentMethodType.Cod)
            {
                var cod = await _codEligibility.CheckAsync(
                    userId,
                    address.Country?.CountryCode,
                    CodEligibilityRules.SelectedProviders(plan.ItemOptions.Where(x => selectedMethods.ContainsKey(x.ProductVariantId))),
                    total);
                if (!cod.Available)
                    throw new BadRequestException(cod.Reason!);
                codFee = CodFeeRules.Fee(total, new CodFeeTerms(order.CodFeeFixedAmount, order.CodFeePerMille), order.Currency);
            }
            else
            {
                codFee = order.CodFeeAmount;
            }
            total += codFee;

            if (isPaid && total != order.TotalAmount)
            {
                throw new BadRequestException(
                    "Đơn hàng đã thanh toán và phí giao tới địa chỉ mới làm thay đổi tổng tiền. Vui lòng hủy đơn và đặt lại.");
            }

            var fulfillment =
                BuildFulfillment(
                    lines,
                    order.Currency,
                    plan,
                    selectedMethods);

            // s15r: vật tư add-on phân bổ lại theo kho mới (bắt buộc: thiếu → 400, rollback)
            var materials = await AllocateMaterialsAsync(MaterialRequestsOf(order), fulfillment);

            var gifts = await AllocateGiftsAsync(giftRequests, fulfillment, materials);
            var giftAllocations = gifts.Allocated;
            droppedGiftNotes = OrderGiftRules.DroppedGiftNotes(gifts);
            RemoveDroppedGiftItems(order, gifts.Dropped);

            AttachFulfillment(order, fulfillment);
            AttachMaterials(order, materials);
            AttachGifts(order, giftAllocations);

            foreach (var orderWarehouse in order.OrderWarehouses)
            {
                foreach (var item in orderWarehouse.Items)
                {
                    await _lineStock.ReserveAsync(item.OrderItemId, item.ProductVariantId, orderWarehouse.WarehouseId, item.Quantity);
                }
            }

            foreach (var orderItem in order.OrderItems.Where(x => !x.IsFreeLine))
            {
                orderItem.WarehouseId = fulfillment.PrimaryWarehouseByVariant[orderItem.ProductVariantID];
            }

            ApplyShippingAddress(order, address);

            var mainMethodType = selectedMethods.Values
                .GroupBy(x => x)
                .OrderByDescending(x => x.Count())
                .First().Key;

            order.ShippingMethodId =
                shippingMethods.FirstOrDefault(x => x.ShipmentMethodType == mainMethodType)?.Id
                ?? order.ShippingMethodId;
            order.ShippingFee = shippingFee;
            order.DiscountAmount = productDiscount + shippingDiscount;
            order.TotalAmount = total;
            order.UpdatedAt = DateTime.UtcNow;

            // Snapshot tiền thực trả theo item theo phí ship mới
            ApplyItemPricingSnapshot(
                order,
                evaluation,
                productDiscount,
                plan.ItemOptions.Where(x => selectedMethods.ContainsKey(x.ProductVariantId)));

            order.CodFeeAmount = codFee;
            OrderItemPricing.ApplyCodFee(order.OrderItems, codFee, order.Currency);

            if (!isPaid && payment.Amount != total)
            {
                payment.Amount = total;

                // URL thanh toán cũ mang số tiền cũ: vô hiệu (nếu khách vẫn trả, IPN ghi nhận
                // tiền để hoàn chứ không đánh dấu đơn đã thanh toán)
                var transactions =
                    await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id);

                foreach (var transaction in transactions.Where(x => x.PaymentStatus == PaymentStatus.Pending))
                {
                    transaction.PaymentStatus = PaymentStatus.Failed;
                }
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return new PlaceOrderResultDto
        {
            OrderId = order.Id,
            TotalAmount = order.TotalAmount,
            PaymentMethodCode = paymentMethod.PaymentCode,
            PaymentUrl = isPaid ? null : await TryCreatePaymentUrlAsync(order.Id, paymentMethod),
            Notes = droppedGiftNotes
        };
    }

    // =========================================================
    // CONFIRM (admin)
    // =========================================================
    //
    // Sau khi xác nhận, trạng thái tiếp theo (Packing -> ... -> Delivered) do
    // luồng đóng gói/vận chuyển tính bằng OrderFulfillmentStatusCalculator.

    public async Task ConfirmOrderAsync(int orderId)
    {
        var order =
            await _orderRepository.GetByIdAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng này.");

        if (order.OrderFulfillmentStatus != OrderFulfillmentStatus.PendingConfirmation)
        {
            throw new BadRequestException(
                "Trạng thái đơn hàng phải đang chờ xác nhận mới có thể xác nhận.");
        }

        var payment =
            await _paymentRepository.GetPaymentByOrderId(orderId)
            ?? throw new NotFoundException(
                "không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");

        var paymentMethod =
            await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId)
            ?? throw new NotFoundException("Không tìm thấy phương thức thanh toán.");

        if (!PaymentMethodRules.PaysOnHandover(paymentMethod.PaymentMethodType) &&
            payment.PaymentStatus != PaymentStatus.Paid)
        {
            throw new BadRequestException(
                "Đơn hàng phải được thanh toán trước nếu khách hàng chọn thanh toán online.");
        }

        order.OrderFulfillmentStatus = OrderFulfillmentStatus.Confirmed;
        order.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();
    }
}

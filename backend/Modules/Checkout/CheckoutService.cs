using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AutoMapper;
using es;
using InteractHub.Api.Infrastructure.Redis;
using StackExchange.Redis;
namespace Checkout
{
    public partial class CheckoutService : ICheckoutService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IRedisService _redisService;

        private readonly IProductVariantRepository _productVariantRepository;
        private readonly ICartRepository _cartRepository;
        private readonly ICartItemRepository _cartItemRepository;
        private readonly IUserAddressRepository _userAddressRepository;

        private readonly IPromotionService _promotionService;
        private readonly IPromotionRepository _promotionRepository;

        private readonly IPaymentMethodRepository _paymentMethodRepository;
        private readonly IShipmentMethodRepository _shipmentMethodRepository;
        private readonly IPromotionEngine _promotionEngine;
        private readonly IShippingOptionService _shippingOptionService;
        private readonly ISellableStock _sellableStock;
        private readonly ICheckoutCalculationService _checkoutCalculationService;
        private readonly IShippingSystemConfigRepository _shippingSystemConfigRepository;
        private readonly IParcelSystemConfigRepository _parcelSystemConfigRepository;
        private readonly ICurrentUserService _userCurrentService;
        // s15v O3-2: quầy đặt hộ khách → khách của checkout là khách đó (CounterCheckoutContext), còn lại là người đăng nhập
        private readonly CounterCheckoutContext _counter;
        private int CustomerId => _counter.CustomerOr(_userCurrentService.UserId);
        private readonly IMapper _mapper;
        private readonly string _orderCurrency;
        private readonly ICodAvailabilityPolicy _codAvailabilityPolicy;
        private readonly ICodEligibility _codEligibility;
        private readonly IGiftAvailability _giftAvailability;

        private readonly ICouponCodeResolver _couponCodes;
        private readonly ILoyaltyService _loyalty;
        private readonly IAddOnSelectionResolver _addOns;
        private readonly ICartAddOnService _cartAddOns;
        private readonly ICartCheckoutLines _cartLines;
        private readonly IModifierService _modifiers;
        private readonly IStorePickupPlanner _pickup;
        private readonly IVariantPurchaseAvailability _purchaseAvailability;
        private readonly IUserRepository _users;
        private readonly IVoucherService _vouchers;

        public CheckoutService(
            IUnitOfWork unitOfWork,
            IRedisService redisService,
            IProductVariantRepository productVariantRepository,
            ICartRepository cartRepository,
            ICartItemRepository cartItemRepository,
            IUserAddressRepository userAddressRepository,
            IPromotionService promotionService,
            IPromotionRepository promotionRepository,
            IPaymentMethodRepository paymentMethodRepository,
            IShipmentMethodRepository shipmentMethodRepository,
            IPromotionEngine promotionEngine,
            IShippingOptionService shippingOptionService,
            ISellableStock sellableStock,
            ICheckoutCalculationService checkoutCalculationService,
            IShippingSystemConfigRepository shippingSystemConfigRepository,
            IParcelSystemConfigRepository parcelSystemConfigRepository,
            ICurrentUserService userCurrentService,
            IMapper mapper,
            IOptions<StoreCurrencyOptions> storeCurrencyOptions,
            ICodAvailabilityPolicy codAvailabilityPolicy,
            ICodEligibility codEligibility,
            IGiftAvailability giftAvailability,
            ICouponCodeResolver couponCodes,
            ILoyaltyService loyalty,
            IAddOnSelectionResolver addOns,
            ICartAddOnService cartAddOns,
            ICartCheckoutLines cartLines,
            IModifierService modifiers,
            IStorePickupPlanner pickup,
            IUserRepository users,
            CounterCheckoutContext counter,
            IVoucherService vouchers,
            IVariantPurchaseAvailability purchaseAvailability)
        {
            _vouchers = vouchers;
            _purchaseAvailability = purchaseAvailability;
            _pickup = pickup;
            _counter = counter;
            _loyalty = loyalty;
            _addOns = addOns;
            _cartAddOns = cartAddOns;
            _cartLines = cartLines;
            _modifiers = modifiers;
            _couponCodes = couponCodes;
            _giftAvailability = giftAvailability;
            _codAvailabilityPolicy = codAvailabilityPolicy;
            _codEligibility = codEligibility;
            _orderCurrency = CurrencyPrecision.Normalize(storeCurrencyOptions.Value.BaseCurrency);
            _unitOfWork = unitOfWork;
            _redisService = redisService;

            _productVariantRepository = productVariantRepository;
            _cartRepository = cartRepository;
            _cartItemRepository = cartItemRepository;
            _userAddressRepository = userAddressRepository;

            _promotionService = promotionService;
            _promotionRepository = promotionRepository;

            _paymentMethodRepository = paymentMethodRepository;
            _shipmentMethodRepository = shipmentMethodRepository;
            _promotionEngine = promotionEngine;
            _users = users;
            _shippingOptionService = shippingOptionService;
            _sellableStock = sellableStock;
            _checkoutCalculationService = checkoutCalculationService;
            _shippingSystemConfigRepository = shippingSystemConfigRepository;
            _parcelSystemConfigRepository = parcelSystemConfigRepository;

            _userCurrentService = userCurrentService;
            _mapper = mapper;
        }


        //nhận orderItem
        //validate order null, quantity =0
        // flow: nhận các item muốn mua -> validate các thứ -> tính toán allocation(warehouse allocation,gọi rates,với shipping method đã chọn
        //tính toán logic để chia shipments hợp lý chọn best option với từng shipment, tính toán logic để chia parcel, chia các parcel vô shipment)
        //-> trả về danh sách các parcel,shipments,warehouse phục vụ cho vận chuyển item
        //-> tính toán autoPromotion -> trả về toàn bộ data checkoutSession để lưu cache
        //-> map qua checkoutResultDto để trả cho client hiển thị
   public async Task<CheckoutResultDto> CheckoutMyCartAsync()
{
    var userId = CustomerId;

    var cartCacheKey =
        RedisKeys.CartCalculation(userId);

    var cartCache =
        await _redisService.GetAsync<CartCalculationCache>(
            cartCacheKey);

    if (cartCache == null)
    {
        throw new BadRequestException(
            "Giỏ hàng chưa được tính toán. Vui lòng chọn sản phẩm trước khi checkout.");
    }

    if (cartCache.Items == null ||
        cartCache.Items.Count == 0)
    {
        throw new BadRequestException(
            "Không có sản phẩm nào được chọn.");
    }

    // ============================================================
    // 1. Lấy UserAppliedPromotion hiện tại
    // ============================================================

    var implementations =
        cartCache.UserAppliedImplementations
        ?? [];

    // ============================================================
    // 2. Build checkout từ CartCalculationCache
    // ============================================================

    var result =
        await BuildCheckoutFromCartAsync(
            cartCache,
            implementations);

    // ============================================================
    // 3. Cart calculation cache không còn cần nữa
    // ============================================================

    await _redisService.DeleteAsync(
        cartCacheKey);

    return result;
}

//hàm core update checkoutData theo userAppliedPromotions(dùng chung cho hàm lần đầu checkout và cả khi user apply promotion)
private async Task<CheckoutResultDto> BuildCheckoutFromCartAsync(
    CartCalculationCache cartCache,
    List<PromotionImplementation> implementations)
{
    var orderItems =
        cartCache.Items
            .Select(x => new OrderItemDto
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity
            })
            .ToList();

    if (orderItems.Count == 0)
    {
        throw new BadRequestException(
            "Không có sản phẩm nào để checkout.");
    }

    var userId = CustomerId;

    // Cart đã có AutoPromotion từ CartCalculationCache.
    // Chỉ xử lý UserAppliedPromotion.
    var promotionResult =
        await _promotionEngine.ApplyUserPromotionAsync(
            orderItems,
            cartCache.AutoPromotions,
            implementations,
            implementations.LastOrDefault(),
            userId);

    // 1d-online: dòng phiên = dòng giỏ đã chọn (cấu hình riêng); tổng theo variant phải khớp lần tính giỏ
    var lines = await _cartLines.GetAsync(userId, cartCache.CartItemIds);
    var cartTotals = orderItems.GroupBy(x => x.ProductVariantId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
    var lineTotals = lines.GroupBy(x => x.ProductVariantId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
    if (lines.Count == 0 || cartTotals.Count != lineTotals.Count || cartTotals.Any(x => lineTotals.GetValueOrDefault(x.Key) != x.Value))
        throw new BadRequestException("Giỏ hàng vừa thay đổi: chọn lại sản phẩm để tính lại giỏ trước khi thanh toán.");

    return await BuildCheckoutAsync(
        lines,
        promotionResult,
        implementations,
        userId,
        fromCart: true);
}
// s15v O3-2: phiên nhiều dòng do quầy đặt hộ khách (không từ giỏ): cùng đường dựng phiên với giỏ hàng, add-on theo lựa chọn truyền vào
public async Task<CheckoutResultDto> CheckoutLinesAsync(List<CheckoutLineInput> lines)
{
    if (!_counter.IsCounter)
        throw new ForbiddenException("Chỉ quầy mới tạo phiên checkout nhiều dòng.");
    var drafts = (lines ?? []).Select(x => new CheckoutLineDraft(x.ProductVariantId, x.Quantity, x.ModifierOptionIds, x.AddOns ?? [], null)).ToList();
    if (drafts.Count == 0 || drafts.Any(x => x.ProductVariantId <= 0 || x.Quantity <= 0))
        throw new BadRequestException("Chọn ít nhất một sản phẩm, số lượng lớn hơn 0.");
    var orderItems = drafts.GroupBy(x => x.ProductVariantId)
        .Select(g => new OrderItemDto { ProductVariantId = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToList();
    var promotionResult = await _promotionEngine.RecalculatePromotionsAsync(orderItems, [], CustomerId);
    return await BuildCheckoutAsync(drafts, promotionResult, [], CustomerId, fromCart: false);
}

// 1d-online: mỗi dòng nháp = một cấu hình (variant + tùy chọn + add-on); khuyến mại / giao hàng tính theo tổng variant.
// fromCart: đặt xong xóa đúng các dòng giỏ đã mua.
private async Task<CheckoutResultDto> BuildCheckoutAsync(
    List<CheckoutLineDraft> lines,
    UserAppliedPromotionEvaluationResult promotionResult,
    List<PromotionImplementation> implementations,
    int userId,
    bool fromCart)
{
    // ============================================================
    // 1. Promotion evaluation
    // ============================================================

    var promotion =
        promotionResult.Evaluation;

    // ============================================================
    // 2. Get ProductVariants
    // ============================================================

    var productVariantIds =
        lines
            .Select(x => x.ProductVariantId)
            .Distinct()
            .ToList();

    var productVariants =
        await _productVariantRepository
            .GetAllProductVariantByIdsAsync(
                productVariantIds);

    if (productVariants == null ||
        productVariants.Count() != productVariantIds.Count)
    {
        throw new BadRequestException(
            "Một hoặc một vài sản phẩm không tồn tại.");
    }

    if (productVariants.Any(x => !ProductAvailability.IsSellable(x)))
    {
        throw new BadRequestException(
            "Một hoặc một vài sản phẩm đã ngừng bán, vui lòng bỏ khỏi giỏ hàng.");
    }

    var productVariantDict =
        productVariants.ToDictionary(
            x => x.Id);

    // ============================================================
    // 3. Shipping/parcel config snapshot
    // ============================================================

    var (shippingSystemConfigSnapshot, parcelSystemConfigSnapshot) =
        await GetConfigSnapshotsAsync();

    // ============================================================
    // 5. Address
    // ============================================================

    var userAddress =
        await GetCheckoutAddressAsync();

    // ============================================================
    // 6. Build CheckoutItems
    // ============================================================

    // 1d-online: tùy chọn chế biến từng dòng (nhóm gắn món, mặc định điền vào); dòng trùng cấu hình gộp lại
    var choices = await ResolveModifiersAsync(lines.Select(x => (productVariantDict[x.ProductVariantId].ProductID, x.ModifierOptionIds)).ToList());
    lines = MergeDrafts(lines, choices);
    choices = await ResolveModifiersAsync(lines.Select(x => (productVariantDict[x.ProductVariantId].ProductID, x.ModifierOptionIds)).ToList());

    var checkoutItems =
        lines
            .Select(item =>
            {
                var productVariant =
                    productVariantDict[
                        item.ProductVariantId];

                var itemPromotion =
                    promotion.Items.FirstOrDefault(
                        x =>
                            x.ProductVariantId ==
                            item.ProductVariantId);

                var discountAmount =
                    itemPromotion?.DiscountAmount ?? 0m;

                var primaryImage =
                    ProductImageRules.ForVariant(productVariant)
                        .FirstOrDefault();

                var optionValues =
                    productVariant.ProductVariantValues
                        .Select(x => new OptionValueDto
                        {
                            OptionValueID =
                                x.OptionValueID,

                            OptionName =
                                x.OptionValue
                                    .ProductOptions
                                    .OptionName,

                            OptionValueName =
                                x.OptionValue
                                    .Value
                        })
                        .ToList();

                // Một chỗ dựng quà (CheckoutPricing.BuildGiftedItems); trước đây chép tay ở đây và quên ProductVariantId
                // → quà mang variant 0, GiftAvailability coi là hết hàng và bỏ quà
                var giftedItems = CheckoutPricing.BuildGiftedItems(itemPromotion?.Promotions);

                return new CheckoutItem
                {
                    CartItemId =
                        item.CartItemId,

                    ProductVariantId =
                        productVariant.Id,

                    ProductId =
                        productVariant.ProductID,

                    CategoryId =
                        productVariant.Product.CategoryID,

                    SKU =
                        productVariant.SKU,

                    IsRequiredSeparateParcel =
                        productVariant.IsRequiredSeparateParcel,

                    ProductName =
                        productVariant.Product.ProductName,

                    OptionValues =
                        optionValues,

                    Quantity =
                        item.Quantity,

                    PrimaryProductImage =
                        primaryImage?.ImageUrl,

                    UnitPrice =
                        productVariant.Price,

                    DiscountAmount =
                        discountAmount,

                    Promotions =
                        itemPromotion?.Promotions
                        ?? [],

                    CheckoutItemGifted =
                        giftedItems,

                    PackagingSpec =
                        ToPackagingSnapshot(
                            productVariant.PackagingSpec),

                    PromotionTotalUnitPrice =
                        productVariant.Price *
                        item.Quantity -
                        discountAmount
                };
            })
            .ToList();

    // s15r: add-on của dòng (giỏ / quầy) kiểm + tính lại theo giá hiện tại; không hợp lệ → 400, khách sửa ở giỏ
    for (var i = 0; i < checkoutItems.Count; i++)
    {
        if (lines[i].AddOns.Count > 0)
            checkoutItems[i].AddOns = await _addOns.ResolveAsync(checkoutItems[i].ProductId, checkoutItems[i].Quantity, lines[i].AddOns);
        ApplyChoices(checkoutItems[i], choices[i]);
    }
    CheckoutLineRules.ApplyItemDiscounts(checkoutItems, promotion, _orderCurrency);
    CheckoutLineRules.EnsureSamePackaging(checkoutItems);
    CheckoutLineRules.Number(checkoutItems);

    // ============================================================
    // 7. OrderItemCommand
    // ============================================================

    var orderItemCommands =
        CheckoutLineRules.ByVariantCommands(checkoutItems);

    // ============================================================
    // 8. Fulfillment + Shipping
    // ============================================================

    var core =
        await CheckoutCoreAsync(
            orderItemCommands,
            userAddress);

    // ============================================================
    // 9. Apply promotion lên shipping
    // ============================================================

    ApplyShippingPromotions(
        core.ItemShippingOptions,
        promotion);

    // ============================================================
    // 10. Shipment methods
    // ============================================================

    var shipmentMethods =
        await _shipmentMethodRepository
            .GetAllAsync();

    if (shipmentMethods == null ||
        !shipmentMethods.Any())
    {
        throw new NotFoundException(
            "Không tìm thấy shipment method nào.");
    }

    // ============================================================
    // 11. Default shipping method
    // ============================================================

    ApplyDefaultShippingMethods(
        core.ItemShippingOptions,
        shipmentMethods);

    // ============================================================
    // 12. Calculate shipping
    // ============================================================

    core.TotalShippingFee =
        CalculateSelectedShippingFee(
            core.ItemShippingOptions);

    // ============================================================
    // 13. Build CheckoutSession
    // ============================================================

    var session =
        BuildCheckoutSession(
            userId,
            userAddress,
            checkoutItems,
            core,
            promotion,
            shippingSystemConfigSnapshot,
            parcelSystemConfigSnapshot);

    // Lưu AutoPromotions (đã evaluate ở cart) để Apply/Remove voucher
    // không evaluate lại; voucher/coupon user đã áp dụng để đặt hàng evaluate lại
    session.AutoPromotions =
        promotionResult.AutoPromotions;

    session.UserAppliedImplementations =
        implementations;

    session.IsFromCart = fromCart;

    // ============================================================
    // 14. Redis
    // ============================================================

    var checkoutKey =
        RedisKeys.CheckoutSession(
            userId,
            session.CheckoutSessionId);

    await ReconcileCodAsync(session);
    await _giftAvailability.MarkAsync(session);
    await _redisService.SetAsync(
        checkoutKey,
        session,
        TimeSpan.FromMinutes(30));

    // ============================================================
    // 15. Return
    // ============================================================

    if (core.PickupStore != null)
        return await OpenAtPickupAsync(session, core);

    var result = BuildCheckoutResult(
        session,
        userAddress,
        core,
        promotion);
    ApplyCodToResult(result, session);
    return result;
}
        // s15v F&B 1b+: chưa có địa chỉ → null (phiên có thể mở ở chế độ nhận tại cửa hàng; giao tận nơi báo lỗi như trước)
        private async Task<UserAddress?> GetCheckoutAddressAsync()
        {
            var userAddress =
                await _userAddressRepository
                    .GetCurrentDefaultAddressAsync(
                        CustomerId);

            if (userAddress != null)
                return userAddress;

            var addresses =
                await _userAddressRepository
                    .GetUserAddressesByUserIdAsync(
                        CustomerId);

            return addresses?.FirstOrDefault();
        }
    
public async Task<CheckoutResultDto> CheckoutItemAsync(
    int id,
    CheckoutItemDto dto)
{
    if (dto == null || dto.Quantity <= 0)
    {
        throw new BadRequestException(
            "Số lượng sản phẩm không hợp lệ.");
    }

    // Cần Product, ảnh, option value, packaging spec để dựng checkout item
    var productVariant =
        (await _productVariantRepository
            .GetAllProductVariantByIdsAsync([id]))
        .FirstOrDefault();

    if (productVariant == null)
    {
        throw new NotFoundException(
            "Không tìm thấy sản phẩm.");
    }

    if (!ProductAvailability.IsSellable(productVariant))
        throw new BadRequestException(ProductAvailability.NotSellableMessage);

    // s15r: add-on chọn khi mua ngay — kiểm trước khi gọi khuyến mại / carrier
    var addOns = await _addOns.ResolveAsync(productVariant.ProductID, dto.Quantity, dto.AddOns ?? []);
    // 1d-online: tùy chọn chế biến của "mua ngay" (một dòng)
    var choices = (await ResolveModifiersAsync([(productVariant.ProductID, dto.ModifierOptionIds)]))[0];

    var userId =
        CustomerId;

    // ============================================================
    // 1. Evaluate Auto Promotion
    // ============================================================

    var orderItems =
        new List<OrderItemDto>
        {
            new()
            {
                ProductVariantId = id,
                Quantity = dto.Quantity
            }
        };

    // RecalculatePromotionsAsync (không có voucher) trả cả AutoPromotions
    // đã align, để sau này apply voucher ở checkout không evaluate lại
    var promotionResult =
        await _promotionEngine.RecalculatePromotionsAsync(
            orderItems,
            [],
            userId);

    // ============================================================
    // 2. Build Checkout
    // ============================================================

    return await BuildCheckoutFromPromotionAsync(
        userId,
        productVariant,
        dto.Quantity,
        addOns,
        promotionResult.Evaluation,
        promotionResult.AutoPromotions,
        choices);
}

private async Task<CheckoutResultDto>
    BuildCheckoutFromPromotionAsync(
        int userId,
        ProductVariants productVariant,
        int quantity,
        List<CheckoutItemAddOn> addOns,
        PromotionEvaluationResultDto promotion,
        List<AlignedPromotion> autoPromotions,
        List<ResolvedModifierChoice> choices)
{
    // ============================================================
    // 1. Shipping/parcel config snapshot
    // ============================================================

    var (shippingSystemConfigSnapshot, parcelSystemConfigSnapshot) =
        await GetConfigSnapshotsAsync();

    // ============================================================
    // 3. Address
    // ============================================================

    var userAddress =
        await GetCheckoutAddressAsync();

    // ============================================================
    // 4. Checkout core
    // ============================================================

    var orderItems =
        new List<OrderItemCommand>
        {
            new()
            {
                ProductVariantId =
                    productVariant.Id,

                Quantity =
                    quantity,

                PackagingAddOnIds =
                    CheckoutPricing.PackagingAddOnIds(addOns)
            }
        };

    var core =
        await CheckoutCoreAsync(
            orderItems,
            userAddress);

    // ============================================================
    // 5. Shipping promotion
    // ============================================================

    ApplyShippingPromotions(
        core.ItemShippingOptions,
        promotion);

    // ============================================================
    // 6. Shipment methods
    // ============================================================

    var shipmentMethods =
        await _shipmentMethodRepository
            .GetAllAsync();

    if (shipmentMethods == null ||
        !shipmentMethods.Any())
    {
        throw new NotFoundException(
            "Không tìm thấy shipment method nào.");
    }

    ApplyDefaultShippingMethods(
        core.ItemShippingOptions,
        shipmentMethods);

    // ============================================================
    // 7. Shipping fee
    // ============================================================

    core.TotalShippingFee =
        CalculateSelectedShippingFee(
            core.ItemShippingOptions);

    // ============================================================
    // 8. Build checkout item
    // ============================================================

    var primaryImage =
        ProductImageRules.ForVariant(productVariant)
            .FirstOrDefault();

    var optionValues =
        productVariant.ProductVariantValues
            .Select(x => new OptionValueDto
            {
                OptionValueID =
                    x.OptionValueID,

                OptionName =
                    x.OptionValue
                        .ProductOptions
                        .OptionName,

                OptionValueName =
                    x.OptionValue.Value
            })
            .ToList();

    var itemPromotion =
        promotion.Items.FirstOrDefault(
            x =>
                x.ProductVariantId ==
                productVariant.Id);

    var discountAmount =
        itemPromotion?.DiscountAmount ?? 0m;

    var checkoutItem =
        new CheckoutItem
        {
            ProductVariantId =
                productVariant.Id,

            ProductId =
                productVariant.ProductID,

            CategoryId =
                productVariant.Product.CategoryID,

            SKU =
                productVariant.SKU,

            IsRequiredSeparateParcel =
                productVariant.IsRequiredSeparateParcel,

            ProductName =
                productVariant.Product.ProductName,

            OptionValues =
                optionValues,

            Quantity =
                quantity,

            PrimaryProductImage =
                primaryImage?.ImageUrl,

            UnitPrice =
                productVariant.Price,

            DiscountAmount =
                discountAmount,

            CheckoutItemGifted =
                CheckoutPricing.BuildGiftedItems(itemPromotion?.Promotions),

            PackagingSpec =
                ToPackagingSnapshot(
                    productVariant.PackagingSpec),

            PromotionTotalUnitPrice =
                productVariant.Price * quantity
                - discountAmount,

            AddOns =
                addOns,

            LineId = 1
        };
    ApplyChoices(checkoutItem, choices);

    // ============================================================
    // 9. Build session
    // ============================================================

    var session =
        BuildCheckoutSession(
            userId,
            userAddress,
            [checkoutItem],
            core,
            promotion,
            shippingSystemConfigSnapshot,
            parcelSystemConfigSnapshot);

    // ============================================================
    // 10. Snapshot Auto Promotion
    // ============================================================

    session.AutoPromotions =
        autoPromotions;

    session.UserAppliedImplementations =
        [];

    // ============================================================
    // 11. Save Redis
    // ============================================================

    var checkoutKey =
        RedisKeys.CheckoutSession(
            userId,
            session.CheckoutSessionId);

    await ReconcileCodAsync(session);
    await _giftAvailability.MarkAsync(session);
    await _redisService.SetAsync(
        checkoutKey,
        session,
        TimeSpan.FromMinutes(30));

    // ============================================================
    // 12. Response
    // ============================================================

    if (core.PickupStore != null)
        return await OpenAtPickupAsync(session, core);

    var result = BuildCheckoutResult(
        session,
        userAddress,
        core,
        promotion);
    ApplyCodToResult(result, session);
    return result;
}

    private CheckoutSession BuildCheckoutSession(
    int userId,
    UserAddress userAddress,
    List<CheckoutItem> checkoutItems,
    CheckoutCoreResult core,
    PromotionEvaluationResultDto promotion,
    ShippingSystemConfigSnapshot shippingSystemConfig,
    ParcelSystemConfigSnapshot parcelSystemConfig)
{
    var defaultPaymentMethod =
        core.PaymentMethods.FirstOrDefault(x => x.IsDefault)
        ?? core.PaymentMethods.First();

    var totalOrderSubtotal =
        checkoutItems.Sum(x =>
            x.UnitPrice * x.Quantity);

    var (shippingFee, shippingDiscount) =
        CheckoutPricing.CalculateSelectedShippingFee(
            core.ItemShippingOptions
                .Select(x => (x.ProductVariantId, x.ShippingMethods)),
            promotion,
            _orderCurrency);

    var discountOnTotal =
        CheckoutPricing.RoundDiscount(promotion.TotalDiscountAmount, _orderCurrency);

    var totalPromotionAppliedOrderPrice =
        CheckoutPricing.CalculateOrderTotal(
            totalOrderSubtotal,
            discountOnTotal,
            checkoutItems.Sum(x => x.AddOnAmount),
            0m,   // phiên mới chưa dùng điểm
            shippingFee,
            shippingDiscount,
            _orderCurrency);

    return new CheckoutSession
    {
        CheckoutSessionId =
            Guid.NewGuid(),

        UserId =
            userId,

        CounterStoreId = _counter.StoreId,
        CounterShiftId = _counter.ShiftId,

        Currency =
            _orderCurrency,

        CreatedAt =
            DateTime.UtcNow,

        UserAddress =
            userAddress,

        UserLocationSnapshot = userAddress == null
            ? new UserLocationSnapshot()
            : new UserLocationSnapshot
            {
                CountryId = userAddress.CountryId,
                StateProvince = userAddress.StateProvince,
                City = userAddress.City,
                PostalCode = userAddress.PostalCode,
                AddressDetail = userAddress.AddressDetail
            },

        CheckoutItems =
            checkoutItems,

        ShippingSystemConfig =
            shippingSystemConfig,

        ParcelSystemConfig =
            parcelSystemConfig,

        Shipments =
            core.ItemShippingOptions
                .Select(x => new CheckoutShipmentCache
                {
                    ProductVariantId =
                        x.ProductVariantId,

                    Quantity =
                        x.Quantity,

                    IsSplitShipment =
                        x.IsSplitShipment,

                    Shipments =
                        x.Shipments,

                    ShippingMethods =
                        x.ShippingMethods
                })
                .ToList(),

        PaymentMethodId =
            defaultPaymentMethod.PaymentMethodId,

        PaymentMethodName =
            defaultPaymentMethod.Name,

        PaymentMethodCode =
            defaultPaymentMethod.Code,

        IsOnlinePayment =
            defaultPaymentMethod.IsOnline,

        TotalShippingFee =
            shippingFee,

        DiscountShippingFee =
            shippingDiscount,

        DiscountOnTotal =
            discountOnTotal,

        LastPromotionEvaluation =
            promotion,

        OrderGifted =
            CheckoutPricing.BuildGiftedItems(
                promotion.Order?.Promotions),

        TotalOrderSubtotal =
            totalOrderSubtotal,

        TotalPromotionAppliedOrderPrice =
            totalPromotionAppliedOrderPrice
    };
}

      private CheckoutResultDto BuildCheckoutResult(
    CheckoutSession session,
    UserAddress userAddress,
    CheckoutCoreResult core,
    PromotionEvaluationResultDto promotion)
{
    return new CheckoutResultDto
    {
        CheckoutSessionId =
            session.CheckoutSessionId,

        UserAddress =
            _mapper.Map<UserAddressResponseDto>(
                userAddress),

        CheckoutItems =
            session.CheckoutItems,

        Shipments =
            session.Shipments,

        PaymentMethodId =
            session.PaymentMethodId,

        PaymentMethodName =
            session.PaymentMethodName,

        TotalShippingFee =
            session.TotalShippingFee,

        DiscountShippingFee =
            session.DiscountShippingFee,

        DiscountOnTotal =
            session.DiscountOnTotal,

        Promotions =
            session.Promotions,

        IsFreeShipping =
            session.TotalShippingFee > 0 &&
            session.DiscountShippingFee >=
            session.TotalShippingFee,

        OrderGifted =
            session.OrderGifted,

        PaymentMethods =
            core.PaymentMethods,

        TotalOrderSubtotal =
            session.TotalOrderSubtotal,

        TotalPromotionAppliedOrderPrice =
            session.TotalPromotionAppliedOrderPrice,

        CustomerNote =
            session.CustomerNote,

        AddOnAmount =
            session.AddOnAmount
    };
}
        //Orchestrator function
   private async Task<CheckoutCoreResult> CheckoutCoreAsync(
    List<OrderItemCommand> items,
    UserAddress? userAddress)
{
    // ==========================================
    // 1. SHIPPING
    // ==========================================

    var itemDtos = items
        .Select(x => new OrderItemDto
        {
            ProductVariantId = x.ProductVariantId,
            Quantity = x.Quantity,
            PackagingAddOnIds = x.PackagingAddOnIds
        })
        .ToList();

    // s15v F&B 1b+: giao tận nơi không được (chưa có địa chỉ, ngoài hỏa tốc của món, kho không giao…) mà có cửa hàng nhận đủ đơn
    // → phiên mở ở chế độ nhận tại cửa hàng (cửa hàng đủ hàng đầu tiên; khách đổi cửa hàng / đổi lại giao tận nơi được), kèm lý do.
    // Không có cửa hàng nào → lỗi giao hàng như trước (fail closed).
    try
    {
        if (userAddress == null)
            throw new BadRequestException("Bạn chưa có địa chỉ giao hàng.");
        return await DeliveryCoreAsync(items, itemDtos, userAddress);
    }
    catch (BadRequestException delivery)
    {
        // User 2026-11-06: không bao giờ chỉ-nhận — hàng không đủ ở kho giao hàng thì không mở nhận tại cửa hàng thay thế.
        // Còn hàng giao được nhưng giao lỗi vì địa chỉ / tuyến (chưa có địa chỉ, ngoài vùng hỏa tốc…) → vẫn mở nhận tại cửa hàng.
        await _purchaseAvailability.EnsureDeliverableAsync(CheckoutLineRules.Needed(itemDtos));
        var stores = await _pickup.EligibleStoresAsync(itemDtos);
        if (stores.Count == 0)
            throw;
        var pickupPlan = await _pickup.BuildPlanAsync(stores[0].StoreId, itemDtos);
        var core = await PaymentCoreAsync(pickupPlan.Plan.ItemOptions, userAddress);
        core.PickupStore = stores[0];
        core.DeliveryUnavailableReason = delivery.Message;
        return core;
    }
}

private async Task<CheckoutCoreResult> DeliveryCoreAsync(List<OrderItemCommand> items, List<OrderItemDto> itemDtos, UserAddress userAddress)
{
    var itemShippingOptions =
        await _shippingOptionService
            .GetItemShippingOptionsAsync(
                itemDtos,
                userAddress);

    // Fail closed: item không có phương thức vận chuyển dùng được (rate bị loại vì thiếu tỷ giá
    // hợp lệ, provider không có dịch vụ, kho không hỗ trợ method...) thì không cho checkout,
    // tránh hiển thị phí ship 0 (trước đây: checkout trả phí 0, tới lúc đặt hàng mới bị từ chối)
    var coveredVariantIds =
        itemShippingOptions
            .Where(x => x.ShippingMethods.Count > 0)
            .Select(x => x.ProductVariantId)
            .ToHashSet();

    var uncovered = items.Select(x => x.ProductVariantId).Where(x => !coveredVariantIds.Contains(x)).ToList();
    if (uncovered.Count > 0)
    {
        // F&B 1b (FB17): món làm khi gọi chỉ giao hỏa tốc — nói rõ lý do thay vì "thử lại sau"
        if ((await _sellableStock.MadeToOrderAsync(uncovered)).Count > 0)
            throw new BadRequestException(OrderLineStockRules.MadeToOrderNoDeliveryMessage);
        throw new BadRequestException(
            "Hiện không có phương thức vận chuyển khả dụng cho đơn hàng này, vui lòng thử lại sau.");
    }

    return await PaymentCoreAsync(itemShippingOptions, userAddress);
}

private async Task<CheckoutCoreResult> PaymentCoreAsync(List<ItemShippingOptionDto> itemShippingOptions, UserAddress? userAddress)
{
    // ==========================================
    // 2. PAYMENT METHODS
    // ==========================================

    // Phương thức của quầy POS (tiền mặt / chuyển khoản tại quầy) không hiện ở checkout online
    var paymentMethods =
        (await _paymentMethodRepository.GetAllAsync())
            .Where(x => PaymentMethodRules.IsForChannel(x, SalesChannel.Online))
            .ToList();

    if (paymentMethods == null ||
        !paymentMethods.Any())
    {
        throw new NotFoundException(
            "Không có bất kỳ phương thức thanh toán nào.");
    }

    var defaultPaymentId =
        GetDefaultPaymentMethod(
            userAddress?.Country?.CountryCode ?? "",
            paymentMethods);

    var checkoutPaymentMethods =
        paymentMethods
            .Select(x => new CheckoutPaymentMethodDto
            {
                PaymentMethodId =
                    x.Id,

                Name =
                    x.PaymentName,

                Code =
                    x.PaymentCode,

                IsOnline =
                    x.PaymentMethodType ==
                    PaymentMethodType.Online,

                IsCod = x.PaymentMethodType == PaymentMethodType.Cod,

                IsAvailable =
                    x.isActive &&
                    (x.PaymentMethodType != PaymentMethodType.Cod ||
                     _codAvailabilityPolicy.IsAvailable(userAddress?.Country?.CountryCode)),

                IsDefault =
                    x.Id ==
                    defaultPaymentId
            })
            .ToList();

    // ==========================================
    // 3. RETURN
    // ==========================================

    return new CheckoutCoreResult
    {
        ItemShippingOptions =
            itemShippingOptions,

        PaymentMethods =
            checkoutPaymentMethods,

        DefaultPaymentMethodId =
            defaultPaymentId
    };
}

 

    // Snapshot cấu hình shipping/parcel hiện hành vào checkout session
    private async Task<(ShippingSystemConfigSnapshot, ParcelSystemConfigSnapshot)>
        GetConfigSnapshotsAsync()
    {
        var shippingSystemConfig =
            await _shippingSystemConfigRepository
                .GetSystemConfigAsync()
            ?? throw new NotFoundException(
                "Không tìm thấy cấu hình shipping system.");

        var parcelSystemConfig =
            await _parcelSystemConfigRepository
                .GetCurrentAsync()
            ?? throw new NotFoundException(
                "Không tìm thấy cấu hình parcel system.");

        return (
            new ShippingSystemConfigSnapshot
            {
                OversizedMaxWeight = shippingSystemConfig.OversizedMaxWeight,
                OversizedMaxLength = shippingSystemConfig.OversizedMaxLength,
                OversizedMaxWidth = shippingSystemConfig.OversizedMaxWidth,
                OversizedMaxHeight = shippingSystemConfig.OversizedMaxHeight,
                OversizedMaxDimensionSum = shippingSystemConfig.OversizedMaxDimensionSum
            },
            new ParcelSystemConfigSnapshot
            {
                MaxParcelWeight = parcelSystemConfig.MaxParcelWeight,
                MaxParcelLength = parcelSystemConfig.MaxParcelLength,
                MaxParcelWidth = parcelSystemConfig.MaxParcelWidth,
                MaxParcelHeight = parcelSystemConfig.MaxParcelHeight,
                MaxParcelDimensionSum = parcelSystemConfig.MaxParcelDimensionSum
            });
    }

    private static PackagingSnapshot? ToPackagingSnapshot(
        PackagingSpec? packagingSpec)
    {
        if (packagingSpec == null)
            return null;

        return new PackagingSnapshot
        {
            PackagingSpecId = packagingSpec.Id,
            Weight = packagingSpec.Weight,
            Length = packagingSpec.Length,
            Width = packagingSpec.Width,
            Height = packagingSpec.Height
        };
    }

       private int GetDefaultPaymentMethod(
    string countryCode,
    List<PaymentMethods> paymentMethods)
{
    return CheckoutPricing.GetDefaultPaymentMethodId(
        _codAvailabilityPolicy.IsAvailable(countryCode),
        paymentMethods);
}

    private void ApplyShippingPromotions(
    List<ItemShippingOptionDto> itemShippingOptions,
    PromotionEvaluationResultDto promotion)
{
    foreach (var itemShipping in itemShippingOptions)
    {
        CheckoutPricing.ApplyShippingPromotions(
            itemShipping.ProductVariantId,
            itemShipping.ShippingMethods,
            promotion);
    }
}

private void ApplyDefaultShippingMethods(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<ShippingMethod> shipmentMethods)
{
    var defaultShipmentMethod = shipmentMethods
        .Where(x => x.IsActive && x.IsDefault)
        .OrderBy(x => x.Id)
        .FirstOrDefault();

    foreach (var itemShipping in itemShippingOptions)
    {
        CheckoutPricing.SelectShippingMethod(
            itemShipping.ProductVariantId,
            itemShipping.ShippingMethods,
            null,
            defaultShipmentMethod?.ShipmentMethodType);
    }
}

// Phí ship gốc của các method đang chọn (giảm phí ship tính riêng ở session)
private decimal CalculateSelectedShippingFee(
    List<ItemShippingOptionDto> itemShippingOptions)
{
    return CheckoutPricing
        .CalculateSelectedShippingFee(
            itemShippingOptions
                .Select(x => (x.ProductVariantId, x.ShippingMethods)),
                null,
                _orderCurrency)
        .ShippingFee;
}


    // =========================================================
    // CHECKOUT SESSION OPERATIONS (sau khi đã tạo session)
    // =========================================================
    //
    // Mọi thao tác đọc session theo RedisKeys.CheckoutSession(user hiện tại, id),
    // tính lại qua CheckoutCalculationService (PromotionEngine + shipping option),
    // lưu lại TTL 30 phút và trả CheckoutResultDto.

    public async Task<CheckoutResultDto> GetCheckoutAsync(Guid checkoutSessionId)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        return await BuildSessionResultAsync(session);
    }

    // Đổi phương thức vận chuyển của 1 item (ProductVariantId) hoặc mọi item hỗ trợ method đó
    public async Task<CheckoutResultDto> ChangeShippingMethodAsync(
        Guid checkoutSessionId,
        ChangeCheckoutShippingMethodRequest request)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        var targets = session.Shipments
            .Where(x =>
                request.ProductVariantId == null ||
                x.ProductVariantId == request.ProductVariantId)
            .ToList();

        if (targets.Count == 0)
        {
            throw new BadRequestException(
                "Sản phẩm không có trong phiên checkout.");
        }

        var changed = 0;

        foreach (var shipment in targets)
        {
            var method = shipment.ShippingMethods
                .FirstOrDefault(x => x.Method == request.Method);

            if (method == null)
            {
                // Chỉ đổi 1 item: method phải khả dụng cho item đó
                if (request.ProductVariantId != null)
                {
                    throw new BadRequestException(
                        $"Phương thức vận chuyển {request.Method} không khả dụng cho sản phẩm này.");
                }

                continue;
            }

            foreach (var other in shipment.ShippingMethods)
            {
                other.IsSelected = other == method;
            }

            changed++;
        }

        if (changed == 0)
        {
            throw new BadRequestException(
                $"Phương thức vận chuyển {request.Method} không khả dụng cho sản phẩm nào.");
        }

        var updated =
            await _checkoutCalculationService
                .ChangingShipmentMethodCalculationAsync(session);

        return await SaveAndBuildResultAsync(updated);
    }

    // Khách bật/tắt bảo hiểm vận chuyển: báo giá lại toàn bộ (giá trị khai báo đổi phí carrier), giữ method đã chọn
    public async Task<CheckoutResultDto> ChangeShippingInsuranceAsync(
        Guid checkoutSessionId,
        bool enabled)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        if (session.ShippingInsuranceSelected == enabled)
            return await BuildSessionResultAsync(session);

        if (enabled && session.FulfilmentMethod == FulfilmentMethod.StorePickup)
            throw new BadRequestException("Nhận tại cửa hàng không có vận chuyển nên không mua bảo hiểm vận chuyển.");

        session.ShippingInsuranceSelected = enabled;

        var updated =
            await _checkoutCalculationService
                .ChangingShippingInsuranceCalculationAsync(session);

        return await SaveAndBuildResultAsync(updated);
    }

    public async Task<CheckoutResultDto> ChangePaymentMethodAsync(
        Guid checkoutSessionId,
        int paymentMethodId)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        var paymentMethod =
            await _paymentMethodRepository.GetByIdAsync(paymentMethodId)
            ?? throw new NotFoundException("Phương thức thanh toán không tồn tại.");

        if (!paymentMethod.isActive || !PaymentMethodRules.IsForCheckout(paymentMethod, session.FulfilmentMethod))
        {
            throw new BadRequestException(
                "Phương thức thanh toán hiện không khả dụng.");
        }

        if (paymentMethod.PaymentMethodType == PaymentMethodType.Cod
            && await CodDecisionAsync(session) is { Available: false } cod)
            throw new BadRequestException(cod.Reason!);

        ApplyPaymentMethod(session, paymentMethod);

        return await SaveAndBuildResultAsync(session);
    }

    private static void ApplyPaymentMethod(CheckoutSession session, PaymentMethods paymentMethod)
    {
        session.PaymentMethodId = paymentMethod.Id;
        session.PaymentMethodName = paymentMethod.PaymentName;
        session.PaymentMethodCode = paymentMethod.PaymentCode;
        session.IsOnlinePayment =
            paymentMethod.PaymentMethodType == PaymentMethodType.Online;
    }

    // s15v CC1a: cửa hàng nhận được cả đơn (đang bán, nhận đơn online, đủ mọi món)
    public async Task<List<PickupStoreSnapshot>> GetPickupStoresAsync(Guid checkoutSessionId)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);
        return await _pickup.EligibleStoresAsync(CheckoutLineRules.ByVariant(session.CheckoutItems));
    }

    // s15v CC1a: đổi cách nhận hàng → phương án / phí / khuyến mại / tổng tính lại như đổi địa chỉ; phương thức thanh toán
    // không hợp cách mới (COD khi nhận tại cửa hàng, trả tại quầy khi giao) → đổi sang mặc định của cách mới
    public async Task<CheckoutResultDto> ChangeFulfilmentAsync(Guid checkoutSessionId, ChangeCheckoutFulfilmentRequest request) =>
        await ApplyFulfilmentAsync(await GetSessionOrThrowAsync(checkoutSessionId), request);

    // s15v F&B 1b+: phiên vừa dựng mà giao tận nơi không được → chuyển ngay sang nhận tại cửa hàng (cùng đường với khách tự chọn).
    // Người nhận: địa chỉ mặc định, không có thì tên / SĐT của tài khoản.
    private async Task<CheckoutResultDto> OpenAtPickupAsync(CheckoutSession session, CheckoutCoreResult core)
    {
        session.DeliveryUnavailableReason = core.DeliveryUnavailableReason;
        string? name = session.UserAddress?.ReceiverName, phone = session.UserAddress?.ReceiverPhone;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone))
        {
            var user = await _users.GetByIdAsync(session.UserId);
            name = string.IsNullOrWhiteSpace(name) ? user?.FullName ?? user?.UserName : name;
            phone = string.IsNullOrWhiteSpace(phone) ? user?.PhoneNumber : phone;
        }
        return await ApplyFulfilmentAsync(session, new ChangeCheckoutFulfilmentRequest
        {
            Method = FulfilmentMethod.StorePickup, StoreId = core.PickupStore!.StoreId, ContactName = name, ContactPhone = phone
        });
    }

    private async Task<CheckoutResultDto> ApplyFulfilmentAsync(CheckoutSession session, ChangeCheckoutFulfilmentRequest request)
    {
        if (request.Method == FulfilmentMethod.StorePickup)
        {
            var storeId = request.StoreId ?? throw new BadRequestException("Chọn cửa hàng nhận hàng.");
            await _purchaseAvailability.EnsureDeliverableAsync(
                CheckoutLineRules.Needed(CheckoutLineRules.ByVariant(session.CheckoutItems)));
            var name = (request.ContactName ?? session.UserAddress?.ReceiverName)?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100)
                throw new BadRequestException("Nhập tên người nhận (tối đa 100 ký tự).");
            var phone = PhoneNumberRules.Normalize(request.ContactPhone ?? session.UserAddress?.ReceiverPhone)
                        ?? throw new BadRequestException("Nhập số điện thoại người nhận để cửa hàng liên hệ.");

            session.FulfilmentMethod = FulfilmentMethod.StorePickup;
            session.PickupStoreId = storeId;
            session.PickupContactName = name;
            session.PickupContactPhone = phone;
            // Không có vận chuyển → không có bảo hiểm vận chuyển
            session.ShippingInsuranceSelected = false;
        }
        else
        {
            if (session.UserAddress == null)
                throw new BadRequestException("Bạn chưa có địa chỉ giao hàng.");
            session.FulfilmentMethod = FulfilmentMethod.Delivery;
            session.DeliveryUnavailableReason = null;
            session.PickupStoreId = null;
            session.PickupStore = null;
            session.PickupContactName = null;
            session.PickupContactPhone = null;
        }

        var updated = await _checkoutCalculationService.ChangingUserAddressCalculationAsync(session);

        var methods = await _paymentMethodRepository.GetAllAsync();
        var current = methods.FirstOrDefault(x => x.Id == updated.PaymentMethodId);
        if (current == null || !current.isActive || !PaymentMethodRules.IsForCheckout(current, updated.FulfilmentMethod))
        {
            var allowed = methods.Where(x => x.isActive && PaymentMethodRules.IsForCheckout(x, updated.FulfilmentMethod)).ToList();
            var fallback = updated.FulfilmentMethod == FulfilmentMethod.StorePickup
                ? allowed.FirstOrDefault(x => x.PaymentMethodType == PaymentMethodType.PayAtStore) ?? allowed.FirstOrDefault()
                : allowed.FirstOrDefault(x => x.Id == GetDefaultPaymentMethod(updated.UserAddress?.Country?.CountryCode ?? "", allowed));
            ApplyPaymentMethod(updated, fallback ?? throw new NotFoundException("Không có phương thức thanh toán nào khả dụng."));
        }

        return await SaveAndBuildResultAsync(updated);
    }

    // Đổi địa chỉ giao: kho, parcel, rate tính lại; giữ method user đã chọn nếu còn
    public async Task<CheckoutResultDto> ChangeAddressAsync(
        Guid checkoutSessionId,
        int userAddressId)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        var userAddress =
            await _userAddressRepository.GetByIdAsync(
                userAddressId,
                query => query.Include(x => x.Country))
            ?? throw new NotFoundException("Không tìm thấy địa chỉ.");

        if (userAddress.UserId != CustomerId)
        {
            throw new ForbiddenException("Địa chỉ không thuộc về bạn.");
        }

        if (session.FulfilmentMethod == FulfilmentMethod.StorePickup)
            throw new BadRequestException("Đơn đang chọn nhận tại cửa hàng; chuyển sang giao tận nơi trước khi đổi địa chỉ.");

        session.UserAddress = userAddress;
        session.UserLocationSnapshot = new UserLocationSnapshot
        {
            CountryId = userAddress.CountryId,
            StateProvince = userAddress.StateProvince,
            City = userAddress.City,
            PostalCode = userAddress.PostalCode,
            AddressDetail = userAddress.AddressDetail
        };

        var updated =
            await _checkoutCalculationService
                .ChangingUserAddressCalculationAsync(session);

        return await SaveAndBuildResultAsync(updated);
    }

    // Áp voucher/coupon: PromotionEngine kiểm tra voucher/coupon mới với user,
    // sau đó tính lại promotion + phí ship + tổng của session
    public async Task<CheckoutResultDto> ApplyPromotionAsync(
        Guid checkoutSessionId,
        PromotionImplementation implementation)
    {
        await _couponCodes.ResolveAsync(implementation);
        ValidateImplementation(implementation);

        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        if (session.UserAppliedImplementations.Any(x =>
                (implementation.VoucherId.HasValue && x.VoucherId == implementation.VoucherId) ||
                (implementation.CouponId.HasValue && x.CouponId == implementation.CouponId)))
        {
            throw new BadRequestException("Voucher/coupon này đã được áp dụng.");
        }

        var check = await _promotionEngine.ApplyUserPromotionAsync(
            CheckoutLineRules.ByVariant(session.CheckoutItems),
            session.AutoPromotions,
            session.UserAppliedImplementations,
            implementation,
            session.UserId);

        // s15s: hàng trong phiên checkout cố định → mã không có hiệu lực thì báo lý do (trước: 200 mà không giảm gì)
        if (check.NewImplementationNotAppliedReason is { } notApplied)
            throw new BadRequestException(notApplied);

        session.UserAppliedImplementations.Add(implementation);

        var updated =
            implementation.VoucherId.HasValue
                ? await _checkoutCalculationService.ApplyVoucherCalculationAsync(session)
                : await _checkoutCalculationService.ApplyCouponCalculationAsync(session);

        return await SaveAndBuildResultAsync(updated);
    }

    public async Task<CheckoutResultDto> RemovePromotionAsync(
        Guid checkoutSessionId,
        PromotionImplementation implementation)
    {
        await _couponCodes.ResolveAsync(implementation);
        ValidateImplementation(implementation);

        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        var updated =
            implementation.VoucherId.HasValue
                ? await _checkoutCalculationService.RemoveVoucherCalculationAsync(
                    implementation.VoucherId.Value,
                    session)
                : await _checkoutCalculationService.RemoveCouponCalculationAsync(
                    implementation.CouponId!.Value,
                    session);

        return await SaveAndBuildResultAsync(updated);
    }

    private static void ValidateImplementation(PromotionImplementation? implementation)
    {
        if (implementation == null ||
            implementation.VoucherId.HasValue == implementation.CouponId.HasValue)
        {
            throw new BadRequestException(
                "Phải chọn đúng một voucher hoặc một coupon.");
        }
    }

    private async Task<CheckoutSession> GetSessionOrThrowAsync(Guid checkoutSessionId)
    {
        var userId = CustomerId;

        var session =
            await _redisService.GetAsync<CheckoutSession>(
                RedisKeys.CheckoutSession(userId, checkoutSessionId))
            ?? throw new NotFoundException(
                "Phiên checkout không tồn tại hoặc đã hết hạn.");

        if (session.UserId != userId || !_counter.Owns(session))
        {
            throw new ForbiddenException("Phiên checkout không thuộc về bạn.");
        }

        return session;
    }

    // COD theo đơn (design/cod.md): thị trường, hãng của mọi kiện đang chọn, hạn mức, khách bom hàng. Nhận tại cửa hàng không có COD.
    private Task<CodDecision> CodDecisionAsync(CheckoutSession session) =>
        CodDecisionAsync(session, session.TotalPromotionAppliedOrderPrice - session.CodFeeAmount);

    private Task<CodDecision> CodDecisionAsync(CheckoutSession session, decimal baseTotal) =>
        session.FulfilmentMethod != FulfilmentMethod.Delivery
            ? Task.FromResult(CodDecision.No(CodEligibilityRules.MarketMessage))
            : _codEligibility.CheckAsync(
                session.UserId,
                session.UserAddress?.Country?.CountryCode,
                CodEligibilityRules.SelectedProviders(session.Shipments),
                baseTotal);

    // Sau mỗi lần tính lại phiên: ghi lý do không cho COD; phiên đang chọn COD mà không còn hợp lệ (vượt hạn mức, đổi hãng…)
    // → chuyển về phương thức online mặc định để khách không đặt được đơn COD sai luật.
    // Phí thu hộ (khách trả, shop đặt): tổng = tổng trước phí + phí; tính lại theo phương thức đang chọn.
    private async Task ReconcileCodAsync(CheckoutSession session)
    {
        var baseTotal = session.TotalPromotionAppliedOrderPrice - session.CodFeeAmount;
        var cod = await CodDecisionAsync(session, baseTotal);
        session.CodUnavailableReason = cod.Reason;
        var methods = await _paymentMethodRepository.GetAllAsync();
        var codSelected = methods.FirstOrDefault(x => x.Id == session.PaymentMethodId)?.PaymentMethodType == PaymentMethodType.Cod;
        if (codSelected && !cod.Available)
        {
            var online = methods.FirstOrDefault(x =>
                x.isActive && x.PaymentMethodType == PaymentMethodType.Online && PaymentMethodRules.IsForCheckout(x, session.FulfilmentMethod));
            if (online != null)
            {
                ApplyPaymentMethod(session, online);
                codSelected = false;
            }
        }
        session.CodFeeAmount = codSelected && cod.Available
            ? CodFeeRules.Fee(baseTotal, await _codEligibility.FeeTermsAsync(), session.Currency)
            : 0m;
        session.TotalPromotionAppliedOrderPrice = baseTotal + session.CodFeeAmount;
    }

    // Phương thức COD trong kết quả: dùng được hay không + lý do; đánh dấu phương thức đang chọn
    private static void ApplyCodToResult(CheckoutResultDto result, CheckoutSession session)
    {
        result.PaymentMethodId = session.PaymentMethodId;
        result.CodFeeAmount = session.CodFeeAmount;
        result.TotalPromotionAppliedOrderPrice = session.TotalPromotionAppliedOrderPrice;
        foreach (var method in result.PaymentMethods)
        {
            method.IsDefault = method.PaymentMethodId == session.PaymentMethodId;
            if (method.IsCod)
            {
                method.IsAvailable = method.IsAvailable && session.CodUnavailableReason == null;
                method.UnavailableReason = session.CodUnavailableReason;
            }
        }
    }

    private async Task<CheckoutResultDto> SaveAndBuildResultAsync(CheckoutSession session)
    {
        await ReconcileCodAsync(session);
        await _giftAvailability.MarkAsync(session);
        await _redisService.SetAsync(
            RedisKeys.CheckoutSession(session.UserId, session.CheckoutSessionId),
            session,
            TimeSpan.FromMinutes(30));

        return await BuildSessionResultAsync(session);
    }

    // Kết quả cho session đã có: danh sách phương thức thanh toán đánh dấu cái đang chọn
    private async Task<CheckoutResultDto> BuildSessionResultAsync(CheckoutSession session)
    {
        var paymentMethods = (await _paymentMethodRepository.GetAllAsync())
            .Where(x => PaymentMethodRules.IsForCheckout(x, session.FulfilmentMethod))
            .ToList();

        return new CheckoutResultDto
        {
            CheckoutSessionId = session.CheckoutSessionId,
            UserAddress = _mapper.Map<UserAddressResponseDto>(session.UserAddress),
            FulfilmentMethod = session.FulfilmentMethod,
            PickupStore = session.PickupStore,
            PickupContactName = session.PickupContactName,
            PickupContactPhone = session.PickupContactPhone,
            DeliveryUnavailableReason = session.DeliveryUnavailableReason,
            CheckoutItems = session.CheckoutItems,
            Shipments = session.Shipments,
            PaymentMethodId = session.PaymentMethodId,
            PaymentMethodName = session.PaymentMethodName,
            TotalShippingFee = session.TotalShippingFee,
            ShippingInsuranceSelected = session.ShippingInsuranceSelected,
            InsuredValue = ShippingInsurance.InsuredValue(session),
            DiscountShippingFee = session.DiscountShippingFee,
            DiscountOnTotal = session.DiscountOnTotal,
            Promotions = session.Promotions ?? [],
            IsFreeShipping =
                session.TotalShippingFee > 0 &&
                session.DiscountShippingFee >= session.TotalShippingFee,
            OrderGifted = session.OrderGifted ?? [],
            PaymentMethods = paymentMethods
                .Select(x => new CheckoutPaymentMethodDto
                {
                    PaymentMethodId = x.Id,
                    Name = x.PaymentName,
                    Code = x.PaymentCode,
                    IsOnline = x.PaymentMethodType == PaymentMethodType.Online,
                    IsCod = x.PaymentMethodType == PaymentMethodType.Cod,
                    IsAvailable = x.isActive &&
                        (x.PaymentMethodType != PaymentMethodType.Cod ||
                         (_codAvailabilityPolicy.IsAvailable(session.UserAddress?.Country?.CountryCode) && session.CodUnavailableReason == null)),
                    UnavailableReason = x.PaymentMethodType == PaymentMethodType.Cod ? session.CodUnavailableReason : null,
                    IsDefault = x.Id == session.PaymentMethodId
                })
                .ToList(),
            TotalOrderSubtotal = session.TotalOrderSubtotal,
            TotalPromotionAppliedOrderPrice = session.TotalPromotionAppliedOrderPrice,
            LoyaltyPointsUsed = session.LoyaltyPoints,
            LoyaltyDiscountAmount = session.LoyaltyDiscountAmount,
            Loyalty = await BuildLoyaltyOptionsAsync(session),
            CustomerNote = session.CustomerNote,
            AddOnAmount = session.AddOnAmount,
            CodFeeAmount = session.CodFeeAmount
        };
    }

    // =========================================================
    // s15r: GHI CHÚ CỦA KHÁCH (OrderNoteRules) — không ảnh hưởng giá/ship nên không tính lại
    // =========================================================

    public async Task<CheckoutResultDto> SetCustomerNoteAsync(Guid checkoutSessionId, string? note)
    {
        var normalized = OrderNoteRules.NormalizeOrderNote(note);
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        session.CustomerNote = normalized;

        return await SaveAndBuildResultAsync(session);
    }

    // s15r: đổi add-on của 1 dòng trong phiên (thay cả bộ): tính lại tổng + kẹp điểm; add-on đóng gói đổi → báo giá ship lại.
    // G2: route cũ theo variant còn chạy khi món chỉ có một dòng
    public async Task<CheckoutResultDto> SetItemAddOnsAsync(Guid checkoutSessionId, int productVariantId, List<AddOnSelectionInput> selections)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);
        return await SetAddOnsAsync(session, CheckoutLineRules.SingleByVariant(session.CheckoutItems, productVariantId), selections);
    }

    // 1d-online: theo dòng phiên
    public async Task<CheckoutResultDto> SetLineAddOnsAsync(Guid checkoutSessionId, int lineId, List<AddOnSelectionInput> selections)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);
        return await SetAddOnsAsync(session, CheckoutLineRules.Line(session.CheckoutItems, lineId), selections);
    }

    private async Task<CheckoutResultDto> SetAddOnsAsync(CheckoutSession session, CheckoutItem item, List<AddOnSelectionInput> selections)
    {
        var before = CheckoutPricing.PackagingAddOnIds(item.AddOns);
        item.AddOns = await _addOns.ResolveAsync(item.ProductId, item.Quantity, selections ?? []);
        CheckoutLineRules.EnsureSamePackaging(session.CheckoutItems);

        // Add-on đổi quy cách đóng gói → báo giá ship lại (giữ method đã chọn); không đổi → chỉ tính lại tổng
        if (!before.SequenceEqual(CheckoutPricing.PackagingAddOnIds(item.AddOns)))
            session = await _checkoutCalculationService.ChangingShippingInsuranceCalculationAsync(session);
        else
            CheckoutCalculationService.RecalculateTotal(session);

        return await SaveAndBuildResultAsync(session);
    }

    public async Task<CheckoutResultDto> SetItemNoteAsync(Guid checkoutSessionId, int productVariantId, string? note)
    {
        var normalized = OrderNoteRules.NormalizeItemNote(note);
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        CheckoutLineRules.SingleByVariant(session.CheckoutItems, productVariantId).CustomerNote = normalized;

        return await SaveAndBuildResultAsync(session);
    }

    public async Task<CheckoutResultDto> SetLineNoteAsync(Guid checkoutSessionId, int lineId, string? note)
    {
        var normalized = OrderNoteRules.NormalizeItemNote(note);
        var session = await GetSessionOrThrowAsync(checkoutSessionId);

        CheckoutLineRules.Line(session.CheckoutItems, lineId).CustomerNote = normalized;

        return await SaveAndBuildResultAsync(session);
    }

    // ---------- 1d-online: tùy chọn chế biến ----------

    // Mỗi dòng: lựa chọn đã giải theo nhóm đang gắn món (ModifierRules); một truy vấn nhóm cho mọi sản phẩm
    private async Task<List<List<ResolvedModifierChoice>>> ResolveModifiersAsync(IReadOnlyList<(int ProductId, IReadOnlyList<int>? OptionIds)> lines)
    {
        var groups = await _modifiers.SnapshotsAsync(lines.Select(x => x.ProductId).Distinct().ToList());
        return lines.Select(x => ModifierRules.Resolve(groups.GetValueOrDefault(x.ProductId) ?? [], x.OptionIds)).ToList();
    }

    private static void ApplyChoices(CheckoutItem item, List<ResolvedModifierChoice> choices)
    {
        item.ModifierOptionIds = choices.Select(x => x.OptionId).ToList();
        item.Modifiers = choices.Select(x => ModifierRules.Label(x.GroupName, x.OptionName)).ToList();
    }

    // Dòng nháp cùng variant + cùng lựa chọn đã giải + cùng add-on + cùng dòng giỏ gộp một (quét / thêm trùng)
    private static List<CheckoutLineDraft> MergeDrafts(List<CheckoutLineDraft> lines, List<List<ResolvedModifierChoice>> choices)
    {
        var merged = new List<(string Key, CheckoutLineDraft Line)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var key = $"{lines[i].ProductVariantId}#{ModifierRules.Key(choices[i])}#{PosSaleRules.AddOnKey(lines[i].AddOns)}#{lines[i].CartItemId}";
            var index = merged.FindIndex(x => x.Key == key);
            var line = lines[i] with { ModifierOptionIds = choices[i].Select(x => x.OptionId).ToList() };
            if (index >= 0)
                merged[index] = (key, merged[index].Line with { Quantity = merged[index].Line.Quantity + line.Quantity });
            else
                merged.Add((key, line));
        }
        return merged.Select(x => x.Line).ToList();
    }

    // =========================================================
    // s15q: DÙNG ĐIỂM (loyalty-extras A) — áp sau khuyến mại + voucher, chỉ trừ tiền hàng
    // =========================================================

    public async Task<CheckoutLoyaltyOptionsDto> GetLoyaltyOptionsAsync(Guid checkoutSessionId) =>
        await BuildLoyaltyOptionsAsync(await GetSessionOrThrowAsync(checkoutSessionId));

    // points = 0: bỏ dùng điểm. Kiểm bật/tắt, tối thiểu, số dư, tối đa % (LoyaltyRedeemRules); trừ điểm thật lúc đặt hàng.
    public async Task<CheckoutResultDto> ApplyLoyaltyPointsAsync(Guid checkoutSessionId, int points)
    {
        var session = await GetSessionOrThrowAsync(checkoutSessionId);
        var options = await _loyalty.GetRedeemOptionsAsync(session.UserId);

        if (points > 0 && !options.Enabled)
            throw new BadRequestException("Chương trình dùng điểm giảm giá đang tạm tắt.");

        var error = LoyaltyRedeemRules.Validate(
            points, options.SpendablePoints, CheckoutPricing.GoodsAmount(session.TotalOrderSubtotal, session.DiscountOnTotal, session.AddOnAmount), options.Terms);
        if (error != null)
            throw new BadRequestException(error);

        session.LoyaltyPoints = points;
        session.LoyaltyTerms = points > 0 ? options.Terms : null;
        CheckoutCalculationService.RecalculateTotal(session);

        return await SaveAndBuildResultAsync(session);
    }

    private async Task<CheckoutLoyaltyOptionsDto> BuildLoyaltyOptionsAsync(CheckoutSession session)
    {
        var options = await _loyalty.GetRedeemOptionsAsync(session.UserId);
        var maxForOrder = LoyaltyRedeemRules.MaxPointsForOrder(
            CheckoutPricing.GoodsAmount(session.TotalOrderSubtotal, session.DiscountOnTotal, session.AddOnAmount), options.Terms);

        return new CheckoutLoyaltyOptionsDto
        {
            Enabled = options.Enabled,
            SpendablePoints = options.SpendablePoints,
            PointValue = options.Terms.PointValue,
            MaxRedeemPercent = options.Terms.MaxPercent,
            MinPoints = options.Terms.MinPoints,
            MaxUsablePoints = options.Enabled ? Math.Min(options.SpendablePoints, maxForOrder) : 0,
            ApplyOrder = "Sau khuyến mại và voucher",
            PointsUsed = session.LoyaltyPoints,
            DiscountAmount = session.LoyaltyDiscountAmount
        };
    }

    }
}




using AutoMapper;
using es;
using InteractHub.Api.Infrastructure.Redis;
using StackExchange.Redis;
namespace Checkout
{
    public class CheckoutService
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
        private readonly ICurrentUserService _userCurrentService;
        private readonly IMapper _mapper;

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
            ICurrentUserService userCurrentService,
            IMapper mapper)
        {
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
    var userId = _userCurrentService.UserId;

    var cartCacheKey =
        GetCartCalculationCacheKey(userId);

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

    var userId = _userCurrentService.UserId;

    // Cart đã có AutoPromotion từ CartCalculationCache.
    // Chỉ xử lý UserAppliedPromotion.
    var promotionResult =
        await _promotionEngine.ApplyUserPromotionAsync(
            orderItems,
            cartCache.AutoPromotions,
            implementations,
            implementations.LastOrDefault(),
            userId);

    return await BuildCheckoutAsync(
        orderItems,
        promotionResult,
        userId);
}
private async Task<CheckoutResultDto> BuildCheckoutAsync(
    List<OrderItemDto> orderItems,
    UserAppliedPromotionEvaluationResult promotionResult,
    int userId)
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
        orderItems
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

    var productVariantDict =
        productVariants.ToDictionary(
            x => x.Id);

    // ============================================================
    // 3. Shipping config
    // ============================================================

    var shippingSystemConfig =
        await _shippingSystemConfigRepository
            .GetAsync();

    if (shippingSystemConfig == null)
    {
        throw new NotFoundException(
            "Không tìm thấy cấu hình shipping system.");
    }

    var parcelSystemConfig =
        await _parcelSystemConfigRepository
            .GetAsync();

    if (parcelSystemConfig == null)
    {
        throw new NotFoundException(
            "Không tìm thấy cấu hình parcel system.");
    }

    // ============================================================
    // 4. Config snapshot
    // ============================================================

    var shippingSystemConfigSnapshot =
        new ShippingSystemConfigSnapshot
        {
            Version =
                shippingSystemConfig.Version
        };

    var parcelSystemConfigSnapshot =
        new ParcelSystemConfigSnapshot
        {
            Version =
                parcelSystemConfig.Version
        };

    // ============================================================
    // 5. Address
    // ============================================================

    var userAddress =
        await GetCheckoutAddressAsync();

    // ============================================================
    // 6. Build CheckoutItems
    // ============================================================

    var checkoutItems =
        orderItems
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
                    productVariant.ProductImages
                        .FirstOrDefault(
                            x => x.IsPrimary);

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

                var giftedItems =
                    itemPromotion?.Promotions
                        .SelectMany(x => x.Rewards)
                        .Where(x => x.Gift != null)
                        .Select(x => new GiftedItem
                        {
                            ProductId =
                                x.Gift!.ProductId,

                            PrimaryImageUrl =
                                x.Gift.PrimaryImageUrl,

                            Quantity =
                                x.Gift.Quantity
                        })
                        .ToList()
                    ?? [];

                return new CheckoutItem
                {
                    ProductVariantId =
                        productVariant.Id,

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
                        productVariant.PackagingSpec,

                    PromotionTotalUnitPrice =
                        productVariant.Price *
                        item.Quantity -
                        discountAmount
                };
            })
            .ToList();

    // ============================================================
    // 7. OrderItemCommand
    // ============================================================

    var orderItemCommands =
        orderItems
            .Select(x => new OrderItemCommand
            {
                ProductVariantId =
                    x.ProductVariantId,

                Quantity =
                    x.Quantity
            })
            .ToList();

    // ============================================================
    // 8. Fulfillment + Shipping
    // ============================================================

    var core =
        await CheckoutCoreAsync(
            orderItemCommands,
            userAddress,
            shippingSystemConfig,
            parcelSystemConfig);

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
            userAddress,
            checkoutItems,
            core,
            promotion,
            shippingSystemConfigSnapshot,
            parcelSystemConfigSnapshot);

    // QUAN TRỌNG:
    // BuildCheckoutSession phải lưu AutoPromotions
    // để sau này Apply/Remove voucher không evaluate lại.
    session.AutoPromotions =
        promotionResult.ActiveUserPromotions
            // đoạn này KHÔNG đúng nếu ActiveUserPromotions
            // chỉ chứa user promotion.
            // Xem lưu ý bên dưới.
            ;

    // ============================================================
    // 14. Redis
    // ============================================================

    var checkoutKey =
        GetCheckoutSessionCacheKey(
            userId,
            session.CheckoutSessionId);

    await _redisService.SetAsync(
        checkoutKey,
        session,
        TimeSpan.FromMinutes(30));

    // ============================================================
    // 15. Return
    // ============================================================

    return BuildCheckoutResult(
        session,
        userAddress,
        core,
        promotion);
}
private PromotionEvaluationResultDto
    BuildCheckoutPromotionFromCartCache(
        CartCalculationCache cache)
{
    return new PromotionEvaluationResultDto
    {
        Items =
            cache.Items,

        Order =
            cache.Order,

        TotalDiscountAmount =
            cache.TotalDiscountAmount,

        DiscountOnShipping =
            cache.DiscountOnShipping,

        FreeShipping =
            cache.FreeShipping,

        OrderRewards =
            cache.OrderRewards
    };
}
        private async Task<UserAddress> GetCheckoutAddressAsync()
        {
            var userAddress =
                await _userAddressRepository
                    .GetCurrentDefaultAddressAsync();

            if (userAddress != null)
                return userAddress;

            var addresses =
                await _userAddressRepository
                    .GetAllAsync();

            if (addresses == null || !addresses.Any())
            {
                throw new BadRequestException(
                    "Bạn chưa có địa chỉ giao hàng.");
            }

            return addresses[0];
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

    var productVariant =
        await _productVariantRepository.GetByIdAsync(id);

    if (productVariant == null)
    {
        throw new NotFoundException(
            "Không tìm thấy sản phẩm.");
    }

    var userId =
        _userCurrentService.UserId;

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

    var promotionResult =
        await _promotionEngine.EvaluateAsync(
            orderItems,
            userId);

    // ============================================================
    // 2. Build Checkout
    // ============================================================

    return await BuildCheckoutFromPromotionAsync(
        userId,
        productVariant,
        dto.Quantity,
        promotionResult,
        []);
}

private async Task<CheckoutResultDto>
    BuildCheckoutFromPromotionAsync(
        int userId,
        ProductVariants productVariant,
        int quantity,
        PromotionEvaluationResultDto promotion,
        List<AlignedPromotion> autoPromotions)
{
    // ============================================================
    // 1. Shipping config
    // ============================================================

    var shippingSystemConfig =
        await _shippingSystemConfigRepository
            .GetAsync();

    if (shippingSystemConfig == null)
    {
        throw new NotFoundException(
            "Không tìm thấy cấu hình shipping system.");
    }

    var parcelSystemConfig =
        await _parcelSystemConfigRepository
            .GetAsync();

    if (parcelSystemConfig == null)
    {
        throw new NotFoundException(
            "Không tìm thấy cấu hình parcel system.");
    }

    // ============================================================
    // 2. Config snapshot
    // ============================================================

    var shippingSystemConfigSnapshot =
        new ShippingSystemConfigSnapshot
        {
            Version =
                shippingSystemConfig.Version
        };

    var parcelSystemConfigSnapshot =
        new ParcelSystemConfigSnapshot
        {
            Version =
                parcelSystemConfig.Version
        };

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
                    quantity
            }
        };

    var core =
        await CheckoutCoreAsync(
            orderItems,
            userAddress,
            shippingSystemConfig,
            parcelSystemConfig);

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
        productVariant.ProductImages
            .FirstOrDefault(
                x => x.IsPrimary);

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

    var packagingSnapshot =
        new PackagingSnapshot
        {
            ProductVariantId =
                productVariant.Id,

            Weight =
                productVariant.PackagingSpec.Weight,

            Length =
                productVariant.PackagingSpec.Length,

            Width =
                productVariant.PackagingSpec.Width,

            Height =
                productVariant.PackagingSpec.Height
        };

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
                itemPromotion?.Promotions
                    .SelectMany(x => x.Rewards)
                    .Where(x => x.Gift != null)
                    .Select(x => new GiftedItem
                    {
                        ProductId =
                            x.Gift!.ProductId,

                        PrimaryImageUrl =
                            x.Gift.PrimaryImageUrl,

                        Quantity =
                            x.Gift.Quantity
                    })
                    .ToList()
                ?? [],

            PackagingSpec =
                packagingSnapshot,

            PromotionTotalUnitPrice =
                productVariant.Price * quantity
                - discountAmount
        };

    // ============================================================
    // 9. Build session
    // ============================================================

    var session =
        BuildCheckoutSession(
            userAddress,
            [checkoutItem],
            core,
            promotion,
            shippingSystemConfigSnapshot,
            parcelSystemConfigSnapshot);

    // ============================================================
    // 10. Snapshot Auto Promotion
    // ============================================================

    session.UserId =
        userId;

    session.AutoPromotions =
        autoPromotions;

    session.UserAppliedImplementations =
        [];

    // ============================================================
    // 11. Save Redis
    // ============================================================

    var checkoutKey =
        GetCheckoutSessionCacheKey(
            userId,
            session.CheckoutSessionId);

    await _redisService.SetAsync(
        checkoutKey,
        session,
        TimeSpan.FromMinutes(30));

    // ============================================================
    // 12. Response
    // ============================================================

    return BuildCheckoutResult(
        session,
        core);
}

    private CheckoutSession BuildCheckoutSession(
    UserAddress userAddress,
    List<CheckoutItem> checkoutItems,
    CheckoutCoreResult core,
    PromotionEvaluationResultDto promotion,
    ShippingSystemConfigSnapshot shippingSystemConfig,
    ParcelSystemConfigSnapshot parcelSystemConfig,
    List<PackagingSnapshot> packagingSnapshots)
{
    var defaultPaymentMethod =
        core.PaymentMethods.FirstOrDefault(x => x.IsDefault)
        ?? core.PaymentMethods.First();

    var totalOrderSubtotal =
        checkoutItems.Sum(x =>
            x.UnitPrice * x.Quantity);

    var totalPromotionAppliedOrderPrice =
        totalOrderSubtotal
        - promotion.TotalDiscountAmount
        - promotion.DiscountOnShipping
        + core.TotalShippingFee;

    return new CheckoutSession
    {
        CheckoutSessionId =
            Guid.NewGuid(),

        UserAddress =
            userAddress,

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

        TotalShippingFee =
            core.TotalShippingFee,

        DiscountShippingFee =
            promotion.DiscountOnShipping,

        DiscountOnTotal =
            promotion.TotalDiscountAmount,

        OrderGifted =
            promotion.OrderRewards
                .Select(x => new GiftedItem
                {
                    ProductId =
                        x.Gift.ProductId,

                    PrimaryImageUrl =
                        x.Gift.PrimaryImageUrl,

                    Quantity =
                        x.Gift.Quantity
                })
                .ToList(),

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
            session.TotalPromotionAppliedOrderPrice
    };
}
        //Orchestrator function
   private async Task<CheckoutCoreResult> CheckoutCoreAsync(
    List<OrderItemCommand> items,
    UserAddress userAddress)
{
    // ==========================================
    // 1. SHIPPING
    // ==========================================

    var itemShippingOptions =
        await _shippingAllocationService
            .GetItemShippingOptionsAsync(
                items,
                userAddress);

    // ==========================================
    // 2. PAYMENT METHODS
    // ==========================================

    var paymentMethods =
        await _paymentMethodRepository.GetAllAsync();

    if (paymentMethods == null ||
        !paymentMethods.Any())
    {
        throw new NotFoundException(
            "Không có bất kỳ phương thức thanh toán nào.");
    }

    var defaultPaymentId =
        GetDefaultPaymentMethod(
            userAddress.Country.CountryCode,
            paymentMethods);

    var checkoutPaymentMethods =
        paymentMethods
            .Select(x => new CheckoutPaymentMethodDto
            {
                PaymentMethodId =
                    x.Id,

                Name =
                    x.PaymentName,

                IsAvailable =
                    x.isActive,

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

 

       private int GetDefaultPaymentMethod(
    string countryCode,
    List<PaymentMethods> paymentMethods)
{
    var activePaymentMethods =
        paymentMethods
            .Where(x => x.isActive)
            .ToList();

    var codPayment =
        activePaymentMethods
            .FirstOrDefault(x =>
                x.PaymentMethodType ==
                PaymentMethodType.Cod);

    var onlinePayment =
        activePaymentMethods
            .FirstOrDefault(x =>
                x.PaymentMethodType ==
                PaymentMethodType.Online);

    var normalizedCountryCode =
        countryCode.Trim().ToUpperInvariant();

    var defaultPayment =
        normalizedCountryCode switch
        {
            "VN" or "ID" or "TH" or "PH"
                => codPayment,

            _ => onlinePayment
        };

    if (defaultPayment == null)
    {
        throw new NotFoundException(
            "Không tìm thấy phương thức thanh toán mặc định khả dụng.");
    }

    return defaultPayment.Id;
}
    

    private void ApplyShippingPromotions(
    List<ItemShippingOptionDto> itemShippingOptions,
    PromotionEvaluationResultDto promotion)
{
    if (itemShippingOptions == null ||
        itemShippingOptions.Count == 0 ||
        promotion?.Items == null ||
        promotion.Items.Count == 0)
    {
        return;
    }

    foreach (var itemShipping in itemShippingOptions)
    {
        var itemPromotion = promotion.Items
            .FirstOrDefault(x =>
                x.ProductVariantId ==
                itemShipping.ProductVariantId);

        if (itemPromotion == null)
            continue;

        var shippingRewards = itemPromotion.Promotions
            .SelectMany(x => x.Rewards)
            .Where(IsShippingReward)
            .ToList();

        if (shippingRewards.Count == 0)
            continue;

        foreach (var shippingMethod in itemShipping.ShippingMethods)
        {
            shippingMethod.TotalPromotionAppliedShippingFee =
                ApplyShippingRewards(
                    shippingMethod.TotalShippingFee,
                    shippingRewards);
        }
    }
}

private bool IsShippingReward(
    PromotionRewardResultDto reward)
{
    return reward.RewardType ==
               PromotionRewardTypes.FreeShipping
           || reward.RewardType ==
               PromotionRewardTypes.DiscountPercentageOnShipping
           || reward.RewardType ==
               PromotionRewardTypes.DiscountFixedPriceOnShipping;
}

private decimal ApplyShippingRewards(
    decimal shippingFee,
    List<PromotionRewardResultDto> rewards)
{
    var fee = shippingFee;

    foreach (var reward in rewards)
    {
        switch (reward.RewardType)
        {
            case PromotionRewardTypes.FreeShipping:

                fee = 0m;
                break;

            case PromotionRewardTypes.DiscountPercentageOnShipping:

                fee = fee - (fee *
                       reward.DiscountAmount /
                       100m);

                break;

            case PromotionRewardTypes.DiscountFixedPriceOnShipping:

                fee -= reward.DiscountAmount;

                break;
        }

        if (fee <= 0m)
        {
            fee = 0m;
            break;
        }
    }

    return Math.Max(0m, fee);
}

private void ApplyDefaultShippingMethods(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<ShippingMethod> shipmentMethods)
{
    if (itemShippingOptions == null ||
        itemShippingOptions.Count == 0)
    {
        return;
    }

    var defaultShipmentMethod = shipmentMethods
        .Where(x => x.IsActive && x.IsDefault)
        .OrderBy(x => x.Id)
        .FirstOrDefault();

    foreach (var itemShipping in itemShippingOptions)
    {
        foreach (var method in itemShipping.ShippingMethods)
        {
            method.IsSelected = false;
        }

        ItemShippingMethodDto? selectedMethod = null;

        if (defaultShipmentMethod != null)
        {
            selectedMethod = itemShipping.ShippingMethods
                .FirstOrDefault(x =>
                    x.Method ==
                    defaultShipmentMethod.ShipmentMethodType);
        }

        // Nếu default method không available cho item
        // thì chọn method rẻ nhất available.
        selectedMethod ??= itemShipping.ShippingMethods
            .OrderBy(x => x.TotalPromotionAppliedShippingFee)
            .FirstOrDefault();

        if (selectedMethod == null)
        {
            throw new BadRequestException(
                $"Sản phẩm {itemShipping.ProductVariantId} " +
                "không có phương thức vận chuyển phù hợp.");
        }

        selectedMethod.IsSelected = true;
    }
}

private bool HasProductNotInCart(
    List<OrderItemDto> checkoutItems,
    List<CartItem> cartItems)
{
    var cartProductVariantIds =
        cartItems
            .Select(x => x.Id)
            .ToHashSet();

    return checkoutItems.Any(
        x => !cartProductVariantIds.Contains(
            x.ProductVariantId));
}

private decimal CalculateSelectedShippingFee(
    List<ItemShippingOptionDto> itemShippingOptions)
{
    decimal totalShippingFee = 0m;

    foreach (var itemShipping in itemShippingOptions)
    {
        var selectedMethod = itemShipping.ShippingMethods
            .SingleOrDefault(x => x.IsSelected);

        if (selectedMethod == null)
        {
            throw new BadRequestException(
                $"Sản phẩm {itemShipping.ProductVariantId} " +
                "chưa có phương thức vận chuyển được chọn.");
        }

        totalShippingFee +=
            selectedMethod.TotalPromotionAppliedShippingFee;
    }

    return totalShippingFee;
}

    }
}




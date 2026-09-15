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
            IUserCurrentService userCurrentService,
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


        private CheckoutSession BuildCheckoutSession(
            CheckoutCoreResult core,
            UserAddress userAddress,
            List<CheckoutItem> checkoutItems,
            PromotionResultDto promotion)
        {
            var defaultPayment =
                GetDefaultPaymentMethod(core.PaymentMethods);

            var subtotal =
                checkoutItems.Sum(x =>
                    x.UnitPrice * x.Quantity);

            return new CheckoutSession
            {
                CheckoutSessionId =
                    Guid.NewGuid(),

                AddressId =
                    userAddress.Id,

                CheckoutItems =
                    checkoutItems,

                Shipments =
                    MapShipmentToCache(core.Shipments),

                ShippingMethodId =
                    core.ShippingMethodId,

                ShippingMethodName =
                    core.ShippingMethodName,

                PaymentMethodId =
                    defaultPayment.PaymentMethodId,

                PaymentMethodName =
                    defaultPayment.Name,

                TotalShippingFee =
                    core.TotalShippingFee,

                DiscountShippingFee =
                    promotion.DiscountShippingFee,

                DiscountOnTotal =
                    promotion.DiscountOnTotal,

                Promotions =
                    promotion.Promotions,

                OrderGifted =
                    promotion.GiftedItems?
                        .Select(x => new GiftedItem
                        {
                            ProductVariantId =
                                x.ProductVariantId,

                            Quantity =
                                x.Quantity
                        })
                        .ToList(),

                TotalOrderSubtotal =
                    subtotal,

                TotalPromotionAppliedOrderPrice =
                    subtotal
                    - promotion.DiscountOnTotal
                    - promotion.DiscountShippingFee
                    + core.TotalShippingFee
            };
        }

        //nhận orderItem
        //validate order null, quantity =0
        // flow: nhận các item muốn mua -> validate các thứ -> tính toán allocation(warehouse allocation,gọi rates,với shipping method đã chọn
        //tính toán logic để chia shipments hợp lý chọn best option với từng shipment, tính toán logic để chia parcel, chia các parcel vô shipment)
        //-> trả về danh sách các parcel,shipments,warehouse phục vụ cho vận chuyển item
        //-> tính toán autoPromotion -> trả về toàn bộ data checkoutSession để lưu cache
        //-> map qua checkoutResultDto để trả cho client hiển thị
        public async Task<CheckoutResultDto> CheckoutMyCartAsync(
          List<OrderItemDto> dto)
        {
            // =========================================================
            // 1. Validate request
            // =========================================================

            if (dto == null || dto.Count == 0)
            {
                throw new BadRequestException(
                    "Bạn chưa chọn sản phẩm để checkout.");
            }

            // =========================================================
            // 2. Get product variants
            // =========================================================

            var productVariantIds =
                dto.Select(x => x.ProductVariantId)
                    .Distinct()
                    .ToList();

            var productVariants =
                await _productVariantRepository
                    .GetAllProductVariantByIdsAsync(productVariantIds);

            if (productVariants.ToList().Count != productVariantIds.Count)
            {
                throw new BadRequestException(
                    "Một hoặc một vài sản phẩm không tồn tại.");
            }

            var productVariantDict =
                productVariants.ToDictionary(x => x.Id);

            // =========================================================
            // 3. Get cart
            // =========================================================

            var userId =
                _userCurrentService.UserId;

            var userCart =
                await _cartRepository
                    .GetByUserIdAsync(userId);

            if (userCart == null)
            {
                throw new NotFoundException(
                    "Bạn chưa tạo giỏ hàng.");
            }

            var cartItems =
                await _cartItemRepository
                    .GetCartItemsByCartId(userCart.Id);

            if (cartItems == null || !cartItems.Any())
            {
                throw new BadRequestException(
                    "Giỏ hàng của bạn đang trống.");
            }

            // =========================================================
            // 4. Validate selected items
            // =========================================================

            var hasProductNotInCart =
                await HasProductNotInCart(
                    dto,
                    cartItems);

            if (hasProductNotInCart)
            {
                throw new BadRequestException(
                    "Trong danh sách sản phẩm bạn chọn có sản phẩm không tồn tại trong giỏ hàng.");
            }

            // =========================================================
            // 5. Get address
            // =========================================================

            var userAddress =
                await GetCheckoutAddressAsync();

            // =========================================================
            // 6. Evaluate promotions
            // =========================================================

            var promotion =
                await _promotionEngine
                    .EvaluateAsync(
                        dto,
                        userId);

            // =========================================================
            // 7. Build checkout items
            // =========================================================

            var checkoutItems =
                dto.Select(item =>
                {
                    var productVariant =
                        productVariantDict[
                            item.ProductVariantId];

                    var itemPromotion =
                        promotion.Items.FirstOrDefault(
                            x =>
                                x.ProductVariantId ==
                                item.ProductVariantId);

                    // =====================================================
                    // Discount
                    // =====================================================

                    var discountAmount =
                        itemPromotion?.DiscountAmount ?? 0m;

                    // =====================================================
                    // Primary image
                    // =====================================================

                    var primaryImage =
                        productVariant.ProductImages
                            .FirstOrDefault(x => x.IsPrimary);

                    // =====================================================
                    // Options
                    // =====================================================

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

                    // =====================================================
                    // Gifts
                    // =====================================================

                    var giftedItems =
                        itemPromotion?.Promotions
                            .SelectMany(x => x.Rewards)
                            .Select(y => y.Gift)
                            .Select(gift => new GiftedItem
                            {
                                ProductVariantId =
                                    gift.ProductId,

                                Quantity =
                                    gift.Quantity
                            })
                            .ToList()
                        ?? new List<GiftedItem>();

                    // =====================================================
                    // Checkout item
                    // =====================================================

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
                            ?? new List<PromotionResultDto>(),

                        CheckoutItemGifted =
                            giftedItems,

                        PromotionTotalUnitPrice =
                            productVariant.Price *
                            item.Quantity -
                            discountAmount
                    };
                })
                .ToList();

            // =========================================================
            // 8. Build order items
            // =========================================================

            var orderItems =
                dto.Select(x => new OrderItemCommand
                {
                    ProductVariantId =
                        x.ProductVariantId,

                    Quantity =
                        x.Quantity
                })
                .ToList();

            // =========================================================
            // 9. Checkout core
            // =========================================================

            var core =
                await CheckoutCoreAsync(
                    orderItems,
                    userAddress);

            // =========================================================
            // 10. Build session
            // =========================================================

            var session =
                BuildCheckoutSession(
                    userAddress,
                    checkoutItems,
                    core,
                    promotion);

            // =========================================================
            // 11. Save Redis
            // =========================================================

            await _redisService.SetAsync(
                $"key{userId}-{session.CheckoutSessionId}",
                session);

            // =========================================================
            // 12. Return
            // =========================================================
            /// 
            /// {
            ///  ...userAddress
            ///  ...OptedShipment
            ///  ...OptedPayment
            ///  ...ShipmentMethods
            ///  ...PaymentMethods
            ///  CheckoutItems{
            ///  product1{
            ///  Warehouses Allocations
            ///  Parcel Allocations
            ///  Shipment Allocations
            ///  ... ProductVariants,
            ///  Message
            ///  ShippingInfo
            ///  ...Promotions
            ///  Gifts
            ///  TotalPrice
            ///  TotalPriceAppliedPromotion
            /// }
            /// product2{
            /// Warehouses Allocations
            ///  Parcel Allocations
            ///  Shipment Allocations
            ///  ... ProductVariants,
            ///  Message
            ///  ShippingInfo
            ///  ...Promotions
            ///  Gifts
            ///  TotalPrice
            ///  TotalPriceAppliedPromotion
            /// }
            /// }
            /// UserAppliedPromotions:{
            ///  Vouchers: {
            ///   ...Voucher1,
            ///   ...Voucher2
            /// }
            ///  Coupons: {
            ///   ...Coupon1,
            ///   ...Coupon2
            /// }
            /// 
            /// ...PaymentDetailInfos
            /// TotalPayment: 999k
            /// }
            ///  
            /// }
            /// }
            /// 
            /// </summary>
            /// <param name="session"></param>
            /// <param name="userAddress"></param>
            /// <param name="core"></param>
            /// <param name="promotion.IsFreeShipping"></param>
            /// <returns></returns>
            return BuildCheckoutResult(
                session,
                userAddress,
                core,
                promotion.IsFreeShipping);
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
            // =========================================================
            // 1. Get product variant
            // =========================================================

            var productVariant =
                await _productVariantRepository
                    .GetByIdAsync(id);

            if (productVariant == null)
            {
                throw new NotFoundException(
                    "Không tìm thấy sản phẩm.");
            }

            // =========================================================
            // 2. Get address
            // =========================================================
            var userId = _userCurrentService.UserId;
            var userAddress =
                await GetCheckoutAddressAsync();

            // =========================================================
            // 3. Validate promotion
            // =========================================================

            var promotion =
                await _promotionRepository
                    .ValidatePromotionRuleOnItem(id, dto);

            // =========================================================
            // 4. Build order items
            // =========================================================

            var orderItems = new List<OrderItemCommand>
    {
        new()
        {
            ProductVariantId = id,
            Quantity = dto.Quantity
        }
    };

            // =========================================================
            // 5. Checkout core
            // =========================================================

            var core =
                await CheckoutCoreAsync(
                    userAddress.Id,
                    orderItems);

            // =========================================================
            // 6. Build checkout item
            // =========================================================

            var primaryImage =
                productVariant.ProductImages
                    .FirstOrDefault(x => x.IsPrimary);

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

            var promotionTotalUnitPrice =
                productVariant.Price * dto.Quantity
                - promotion.PromotionDiscount;

            var checkoutItem = new CheckoutItem
            {
                ProductVariantId =
                    id,

                ProductName =
                    productVariant.Product.ProductName,

                OptionValues =
                    optionValues,

                Quantity =
                    dto.Quantity,

                PrimaryProductImage =
                    primaryImage?.ImageUrl,

                UnitPrice =
                    productVariant.Price,

                DiscountAmount =
                    promotion.PromotionDiscount,

                CheckoutItemGifted =
                    promotion.Gift,

                PromotionTotalUnitPrice =
                    promotionTotalUnitPrice
            };

            // =========================================================
            // 7. Build session
            // =========================================================

            var session =
                BuildCheckoutSession(
                    userAddress,
                    [checkoutItem],
                    core,
                    promotion);

            // =========================================================
            // 8. Save Redis
            // =========================================================

            await _redisService.SetAsync(
               $"key{userId}-{session.CheckoutSessionId}",
               session,
               TimeSpan.FromMinutes(30));

            // =========================================================
            // 9. Return
            // =========================================================

            return BuildCheckoutResult(
                session,
                userAddress,
                core,
                promotion.IsFreeShipping);
        }
        private CheckoutSession BuildCheckoutSession(
          UserAddress userAddress,
          List<CheckoutItem> checkoutItems,
          CheckoutCoreResult core,
          PromotionEvaluationResultDto promotion)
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

                UserAddressId =
                    userAddress.Id,

                CheckoutItems =
                    checkoutItems,

                Shipments =
                    core.Shipments
                        .Select(x => new CheckoutShipmentCache
                        {
                            WarehouseId =
                                x.WarehouseId,

                            WarehouseName =
                                x.WarehouseName,

                            ShippingFee =
                                x.ShippingFee,

                            EstimatedMinDays =
                                x.EstimatedMinDays,

                            EstimatedMaxDays =
                                x.EstimatedMaxDays,

                            Parcels =
                                x.Parcels
                        })
                        .ToList(),

                ShippingMethodId =
                    core.ShippingMethodId,

                ShippingMethodName =
                    core.ShippingMethodName,

                PaymentMethodId =
                    defaultPaymentMethod.PaymentMethodId,

                PaymentMethodName =
                    defaultPaymentMethod.Name,

                TotalShippingFee =
                    core.TotalShippingFee,

                DiscountShippingFee =
                    promotion.DiscountShippingFee,

                DiscountOnTotal =
                    promotion.DiscountOnTotal,

                Promotions =
                    promotion.Promotions,

                OrderGifted =
                    promotion.GiftedItems?
                        .Select(x => new GiftedItem
                        {
                            ProductVariantId =
                                x.ProductVariantId,

                            Quantity =
                                x.Quantity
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
            bool isFreeShipping)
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

                ShippingMethodId =
                    session.ShippingMethodId,

                ShippingMethodName =
                    session.ShippingMethodName,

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
                    isFreeShipping,

                OrderGifted =
                    session.OrderGifted,

                PaymentMethods =
                    core.PaymentMethods,

                ShipmentMethods =
                    core.ShipmentMethods,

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
            // =========================================================
            // 1. Calculate warehouse + shipment + shipping method + parcel
            // =========================================================

            var bestOption = await _shippingAllocationService.FindBestShipmentAllocationAsync(
                items, userAddress);

            // =========================================================
            // 2. Check COD
            // =========================================================


            // var isSupportedCod =
            //     IsSupportedCodPaymentMethod(bestOption);

            // =========================================================
            // 3. Get payment methods
            // =========================================================

            var paymentMethods =
                await _paymentMethodRepository.GetAllAsync();

            if (paymentMethods == null || !paymentMethods.Any())
            {
                throw new NotFoundException(
                    "Không có bất kỳ phương thức thanh toán nào.");
            }
            var defaultPaymentId = GetDefaultPaymentMethod(userAddress.Country.CountryCode, paymentMethods);

            // =========================================================
            // 4. Get shipment methods
            // =========================================================

            var shipmentMethods =
                await _shipmentMethodRepository.GetAllAsync();

            if (shipmentMethods == null || !shipmentMethods.Any())
            {
                throw new NotFoundException(
                    "Không tìm thấy shipment method nào.");
            }
            
            var defaultShipment = shipmentMethods.FirstOrDefault(x=>x.ShipmentMethodType == ShippingMethodType.Economy);
            // =========================================================
            // 5. Build shipments
            // =========================================================

            var shipments = bestOption
                .Select(x => new CheckoutShipmentDto
                {
                    WarehouseId =
                        x.WarehouseId,

                    WarehouseName =
                        x.WarehouseName,

                    ShippingFee =
                        x.ShippingFee,

                    EstimatedMinDays =
                        x.EstimatedMinDays,

                    EstimatedMaxDays =
                        x.EstimatedMaxDays,

                    Parcels =
                        x.Items
                })
                .ToList();

            // =========================================================
            // 6. Total shipping fee
            // =========================================================

            var totalShippingFee =
                shipments.Sum(x => x.ShippingFee);

            // =========================================================
            // 7. Payment availability
            // =========================================================

            var checkoutPaymentMethods =
                paymentMethods
                    .Select(x => new CheckoutPaymentMethodDto
                    {
                        PaymentMethodId =
                            x.PaymentMethodId,

                        Name =
                            x.PaymentMethodName,

                        IsAvailable =
                            x.PaymentMethodName == "COD"
                                ? isSupportedCod
                                : x.IsActive,

                        IsDefault =
                            x.IsDefault
                    })
                    .ToList();

            // =========================================================
            // 8. Shipment availability
            // =========================================================

            var checkoutShipmentMethods =
                shipmentMethods
                    .Select(method =>
                    {
                        var supported =
                            bestOption.SupportedShipments
                                .FirstOrDefault(x =>
                                    x.ShipmentMethodId ==
                                    method.ShipmentMethodId);

                        return new CheckoutShipmentMethodDto
                        {
                            ShipmentMethodId =
                                method.ShipmentMethodId,

                            Name =
                                method.MethodName,

                            IsAvailable =
                                supported?.IsAvailable ?? false,

                            IsDefault =
                                method.IsDefault
                        };
                    })
                    .ToList();

            // =========================================================
            // 9. Return
            // =========================================================

            return new CheckoutCoreResult
            {
                ShippingMethodId =
                    bestOption.ShippingMethodId,

                ShippingMethodName =
                    bestOption.ShippingMethodName,

                TotalShippingFee =
                    totalShippingFee,

                IsSupportedCod =
                    isSupportedCod,

                Shipments =
                    shipments,

                PaymentMethods =
                    checkoutPaymentMethods,

                ShipmentMethods =
                    checkoutShipmentMethods
            };
        }

        private CheckoutSession BuildCheckoutSession(
            CheckoutCoreResult core,
            UserAddress userAddress,
            List<CheckoutItem> checkoutItems,
            PromotionResult promotion)
        {
            var defaultPayment =
                GetDefaultPaymentMethod(core.PaymentMethods);

            var subtotal =
                checkoutItems.Sum(x =>
                    x.UnitPrice * x.Quantity);

            return new CheckoutSession
            {
                CheckoutSessionId =
                    Guid.NewGuid(),

                AddressId =
                    userAddress.UserAddressId,

                CheckoutItems =
                    checkoutItems,

                Shipments =
                    MapShipmentToCache(core.Shipments),

                ShippingMethodId =
                    core.ShippingMethodId,

                ShippingMethodName =
                    core.ShippingMethodName,

                PaymentMethodId =
                    defaultPayment.PaymentMethodId,

                PaymentMethodName =
                    defaultPayment.Name,

                TotalShippingFee =
                    core.TotalShippingFee,

                DiscountShippingFee =
                    promotion.DiscountShippingFee,

                DiscountOnTotal =
                    promotion.DiscountOnTotal,

                Promotions =
                    promotion.Promotions,

                OrderGifted =
                    promotion.GiftedItems?
                        .Select(x => new GiftedItem
                        {
                            ProductVariantId =
                                x.ProductVariantId,

                            Quantity =
                                x.Quantity
                        })
                        .ToList(),

                TotalOrderSubtotal =
                    subtotal,

                TotalPromotionAppliedOrderPrice =
                    subtotal
                    - promotion.DiscountOnTotal
                    - promotion.DiscountShippingFee
                    + core.TotalShippingFee
            };
        }


        private int GetDefaultPaymentMethod(
             string countryCode,List<PaymentMethods> paymentMethods)
        {
            var CodPayment = paymentMethods.FirstOrDefault(x=>x.PaymentMethodType == PaymentMethodType.Cod);
            var OnlinePayment = paymentMethods.Where(x=>x.PaymentMethodType == PaymentMethodType.Online).ToList();
            
            return countryCode.ToUpperInvariant() switch
            {
                "VN" => CodPayment.Id,
                "ID" => CodPayment.Id,
                "TH" => CodPayment.Id,
                "PH" => CodPayment.Id,

                _ => OnlinePayment[0].Id,
            };
        }
    }
}

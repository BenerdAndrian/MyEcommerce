using AutoMapper;
using InteractHub.Api.Infrastructure.Redis;

namespace Checkout
{
    // BẢN NHÁP KHÔNG DÙNG (session 4): không interface, không đăng ký DI, không controller,
    // không nơi nào gọi. Các thao tác của nó đã có ở CheckoutService (session endpoints);
    // dùng sai key Redis. Chờ quyết định xóa - xem docs/modules/checkout.md.
    public class CheckoutReconcileService
    {
        private readonly IRedisService _redisService;

        private readonly IVoucherService _voucherService;
        private readonly ICouponService _couponService;

        private readonly IUserAddressService _userAddressService;
        private readonly IPaymentService _paymentService;
        private readonly IShippingMethodService _shippingMethodService;

        private readonly IShippingRateService _shippingRateService;

        private readonly IProductVariantService _productVariantService;
        private readonly IPackagingSpecService _packagingService;
        private readonly IInventoryService _inventoryService;
        
         private readonly IPromotionVoucherRepository _promotionVoucherRepository;
        private readonly IPromotionService _promotionService;
        private readonly IWarehouseService _warehouseService;
        private readonly IShippingReconcileService _shippingReconcileService;
        private readonly ICheckoutCalculationService _checkoutCalculationService;
       
        private readonly ICheckoutChangeBuilder _checkoutChangeBuilder;
        private readonly ICheckoutChangeValidator _changeValidator;

        private readonly ICurrentUserService _userCurrentService;
        private readonly IMapper _mapper;

        public CheckoutReconcileService(
            IRedisService redisService,
            IVoucherService voucherService,
            ICouponService couponService,
            IUserAddressService addressService,
            IPaymentService paymentService,
            IProductVariantService productVariantService,
            IPackagingSpecService packagingService,
            IInventoryService inventoryService,
            IPromotionService promotionService,
            IWarehouseService warehouseService,
            ICheckoutCalculationService checkoutCalculationService,
            ICheckoutChangeBuilder checkoutChangeBuilder,
            ICheckoutChangeValidator changeValidator,
            ICurrentUserService userCurrentService,
            IMapper mapper)
        {
            _redisService = redisService;

            _voucherService = voucherService;
            _couponService = couponService;

            _userAddressService = addressService;
            _paymentService = paymentService;
            _productVariantService = productVariantService;
            _packagingService = packagingService;
            _inventoryService = inventoryService;

            _promotionService = promotionService;
            _warehouseService = warehouseService;

            _checkoutCalculationService = checkoutCalculationService;

            _checkoutChangeBuilder = checkoutChangeBuilder;
            _changeValidator = changeValidator;

            _userCurrentService = userCurrentService;
            _mapper = mapper;
        }
        //------------------------------------------------------------------------
        //tính toán trước các thay đổi với checkout session hiện tại
        //apply voucher to checkout
        public async Task<CheckoutResultDto> ApplyVoucherToCheckoutAsync(
        int voucherId,
        string checkoutSessionId)
        {
            var session =
                await _redisService.GetAsync<CheckoutSession>(
                    checkoutSessionId);

            if (session == null)
                throw new NotFoundException(
                    "Không tìm thấy checkout session.");
            
            var IsSucceed =
                await _voucherService.ValidateVoucherApplicationAsync(
                    voucherId,
                    session);

            if(!IsSucceed) throw new BadRequestException("Ko thỏa điều kiện để áp dụng voucher.");
            var voucher =
                (await _promotionVoucherRepository.GetByVoucherIdsAsync([voucherId]))
                    .First();

            session.UserAppliedPromotions ??= [];

            session.UserAppliedPromotions.Add(
                PromotionSnapshotMapper.ToUserAppliedCache(voucher));

            var updated =
                await _checkoutCalculationService
                    .ApplyVoucherCalculationAsync(session);

            await _redisService.SetAsync(
                checkoutSessionId,
                updated);

            return MapToCheckoutResultDto(updated);
        }

        public async Task<CheckoutResultDto>
          RemoveVoucherFromCheckoutSessionAsync(
              int voucherId,
              string checkoutSessionId)
        {
            var session =
                await _redisService.GetAsync<CheckoutSession>(
                    checkoutSessionId);

            if (session == null)
                throw new NotFoundException(
                    "Không tìm thấy checkout session.");

            var validatedResult =
                await _voucherService.ValidateVoucherRemoveAsync(
                    voucherId,
                    session);
            if(!validatedResult) throw new BadRequestException("voucher validation đã chặn");
             var voucher = await _promotionVoucherRepository.GetByIdAsync(voucherId);
            session.UserAppliedPromotions?
                .RemoveAll(x => x.VoucherId == voucherId);

            var updated =
                await _checkoutCalculationService
                    .RemoveVoucherCalculationAsync(
                        voucherId,
                        session);

            await _redisService.SetAsync(
                checkoutSessionId,
                updated);

            return MapToCheckoutResultDto(updated);
        }

        public async Task<CheckoutResultDto>
           ApplyCouponToCheckoutAsync(
               int couponId,
               string checkoutSessionId)
        {
            var session =
                await _redisService.GetAsync<CheckoutSession>(
                    checkoutSessionId);

            if (session == null)
                throw new NotFoundException(
                    "Không tìm thấy checkout session.");

            var coupon =
                await _couponService.ValidateCouponApplicationAsync(
                    couponId,
                    session);

            session.UserAppliedPromotions ??= [];

            session.UserAppliedPromotions.Add(coupon);

            var updated =
                await _checkoutCalculationService
                    .ApplyCouponCalculationAsync(session);

            await _redisService.SetAsync(
                checkoutSessionId,
                updated);

            return MapToCheckoutResultDto(updated);
        }
        public async Task<CheckoutResultDto> RemoveCouponFromCheckoutAsync(
            int couponId,
            string checkoutSessionId)
        {
            var checkoutSession =
                await _redisService.GetAsync<CheckoutSession>(checkoutSessionId);

            if (checkoutSession == null)
                throw new NotFoundException("Không tìm thấy checkout session.");

            var coupon =
                await _couponService.ValidateCouponRemoveAsync(
                    couponId,
                    checkoutSession);

            checkoutSession.UserAppliedPromotions?.RemoveAll(x => x.CouponId == couponId);

            var updatedCheckoutSession =
                await _checkoutCalculationService
                    .RemoveCouponCalculationAsync(
                        couponId,
                        checkoutSession);

            await _redisService.SetAsync(
                checkoutSessionId,
                updatedCheckoutSession);

            return MapToCheckoutResultDto(updatedCheckoutSession);
        }

        public async Task<CheckoutResultDto> ChangeUserAddress(
    int userAddressId,
    string checkoutSessionId)
{
    var session = await _redisService
        .GetAsync<CheckoutSession>(checkoutSessionId);

    if (session == null)
        throw new NotFoundException(
            "Không tìm thấy checkout session.");

    var userAddress = await _userAddressService
        .ValidateUserAddressAsync(userAddressId, session.UserAddress.UserId);

    session.UserAddress = userAddress;
    session.UserAddress = userAddress;

    var updated = await _checkoutCalculationService
        .ChangingUserAddressCalculationAsync(session);

    await _redisService.SetAsync(checkoutSessionId, updated);

    return MapToCheckoutResultDto(updated);
}

        public async Task<CheckoutResultDto>
          ChangePaymentMethod(
              int paymentMethodId,
              string checkoutSessionId)
        {
            var session =
                await _redisService.GetAsync<CheckoutSession>(
                    checkoutSessionId);

            if (session == null)
                throw new NotFoundException(
                    "Không tìm thấy checkout session.");

            var paymentMethod =
                await _paymentService
                    .ValidatePaymentMethodAsync(
                        paymentMethodId);

            session.PaymentMethodId =
                paymentMethod.Id;

            session.PaymentMethodName =
                paymentMethod.PaymentName;

            await _redisService.SetAsync(
                checkoutSessionId,
                session);

            return MapToCheckoutResultDto(session);
        }

        public async Task<CheckoutResultDto>
         ChangeShipmentMethod(
             int shippingMethodId,
             string checkoutSessionId)
        {
            var session =
                await _redisService.GetAsync<CheckoutSession>(
                    checkoutSessionId);

            if (session == null)
                throw new NotFoundException(
                    "Không tìm thấy checkout session.");

            var shippingMethod =
                await _shippingMethodService
                    .ValidateShippingMethodAsync(
                        shippingMethodId,
                        session);

            session.ShippingMethodId =
                shippingMethod.Id;

            session.ShippingMethodName =
                shippingMethod.Name;

            var updated =
                await _checkoutCalculationService
                    .ChangingShipmentMethodCalculationAsync(
                        session);

            await _redisService.SetAsync(
                checkoutSessionId,
                updated);

            return MapToCheckoutResultDto(updated);
        }
        //-----------------
        //reconcile lại checkout khi bấm order để kiểm tra lại dữ liệu có bị thay đổi trong lúc người dùng checkout ko
        public async Task<CheckoutReconcileResultDto> CheckoutReconcile(
           CheckoutSession checkoutSession)
        {
            var result = new CheckoutReconcileResultDto();

            var items = checkoutSession.CheckoutItems;

            // PRODUCT
            var productInputs =
       BuildProductReconcileInputs(checkoutSession);

            var productChanges =
                await _productVariantService
                    .CheckoutReconcile(productInputs);

            result.CheckoutChanges.AddRange(
                productChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // PACKAGING
            var packagingInputs =
                BuildPackagingReconcileInputs(checkoutSession);

            var packagingChanges =
                await _packagingService
                    .CheckoutReconcile(packagingInputs);

            result.CheckoutChanges.AddRange(
                packagingChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // INVENTORY
            var inventoryInputs =
                BuildInventoryReconcileInputs(checkoutSession);

            var inventoryChanges =
                await _inventoryService
                    .CheckoutReconcile(inventoryInputs);

            result.CheckoutChanges.AddRange(
                inventoryChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // PROMOTION
            if (checkoutSession.Promotions is not null)
            {
                var promotionInputs =
                    BuildPromotionReconcileInputs(
                        checkoutSession);

                var promotionChanges =
                    await _promotionService
                        .CheckoutReconcile(promotionInputs);

                result.CheckoutChanges.AddRange(
                    promotionChanges.Select(
                        x => _checkoutChangeBuilder.Build(x)));
            }


            // VOUCHER
            if (checkoutSession.UserAppliedPromotions is not null)
            {
                var voucherInputs =
                    BuildVoucherReconcileInputs(
                        checkoutSession);

                var voucherChanges =
                    await _voucherService
                        .CheckoutReconcile(voucherInputs);

                result.CheckoutChanges.AddRange(
                    voucherChanges.Select(
                        x => _checkoutChangeBuilder.Build(x)));
            }


            // COUPON
            if (checkoutSession.UserAppliedPromotions is not null)
            {
                var couponInputs =
                    BuildCouponReconcileInputs(
                        checkoutSession);

                var couponChanges =
                    await _couponService
                        .CheckoutReconcile(couponInputs);

                result.CheckoutChanges.AddRange(
                    couponChanges.Select(
                        x => _checkoutChangeBuilder.Build(x)));
            }


            // WAREHOUSE
            var warehouseInputs =
                BuildWarehouseReconcileInputs(
                    checkoutSession);

            var warehouseChanges =
                await _warehouseService
                    .CheckoutReconcile(warehouseInputs);

            result.CheckoutChanges.AddRange(
                warehouseChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // ADDRESS
            var addressInputs =
     BuildAddressReconcileInputs(
         checkoutSession);

            var addressChanges =
                await _userAddressService
                    .CheckoutReconcile(
                        addressInputs);

            result.CheckoutChanges.AddRange(
                addressChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // SHIPPING
            var shippingInput =
                BuildShippingReconcileInput(
                    checkoutSession);

            var shippingChanges =
                await _shippingReconcileService
                    .CheckoutReconcileAsync(shippingInput);

            result.CheckoutChanges.AddRange(
                shippingChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // PAYMENT
            var paymentInput = BuildPaymentReconcileInput(checkoutSession);
            var paymentChanges =
                await _paymentService
                    .CheckoutReconcile(
                        paymentInput);

            result.CheckoutChanges.AddRange(
                paymentChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            result.CheckoutStatus =
                result.CheckoutChanges.Count > 0
                    ? CheckoutSessionStatus.Changed
                    : CheckoutSessionStatus.Active;

            return result;
        }

        public async Task<CheckoutSession>
          UpdateCheckoutAfterReconcile(
              CheckoutSession checkoutSession,
              CheckoutReconcileResultDto reconcileResult)
        {
            if (reconcileResult.CheckoutChanges.Count == 0)
                return checkoutSession;
            //validate các change
            _changeValidator.Validate(reconcileResult.CheckoutChanges);

            return await _checkoutCalculationService
                .RebuildAsync(
                    checkoutSession,
                    reconcileResult);
        }
    

    //-----------------------------------------------
    //Build checkout input
   private List<ProductReconcileInput>
    BuildProductReconcileInputs(
        CheckoutSession checkoutSession)
        {
            return checkoutSession.CheckoutItems
                .Select(item => new ProductReconcileInput
                {
                    ProductVariantId =
                        item.ProductVariantId,

                    ProductId =
                        item.ProductId,

                    UnitPrice =
                        item.UnitPrice,

                    SKU =
                        item.SKU,

                    OptionValues =
                        item.OptionValues
                            .Select(x => new OptionValueSnapshot
                            {
                                OptionId =
                                    x.OptionId,

                                OptionValueId =
                                    x.OptionValueID,

                                OptionName =
                                    x.OptionName,

                                OptionValueName =
                                    x.OptionValueName
                            })
                            .ToList(),

                    IsRequiredSeparateParcel =
                        item.IsRequiredSeparateParcel
                })
                .ToList();
        }

        private List<PackagingReconcileInput>
       BuildPackagingReconcileInputs(
           CheckoutSession checkoutSession)
        {
            return checkoutSession.CheckoutItems
                .Where(x => x.PackagingSpec != null)
                .Select(x => new PackagingReconcileInput
                {
                    ProductVariantId =
                        x.ProductVariantId,

                    PackagingSpecId =
                        x.PackagingSpec!.PackagingSpecId,

                    Length =
                        x.PackagingSpec.Length,

                    Width =
                        x.PackagingSpec.Width,

                    Height =
                        x.PackagingSpec.Height,

                    Weight =
                        x.PackagingSpec.Weight,

                    Quantity =
                        x.Quantity
                })
                .ToList();
        }

        private List<InventoryReconcileInput> BuildInventoryReconcileInputs(
    CheckoutSession checkoutSession)
{
    return checkoutSession.Shipments
        .SelectMany(item => item.Shipments.Select(shipment => new
        {
            item.ProductVariantId,
            shipment.WarehouseId,
            shipment.Quantity
        }))
        .GroupBy(x => new
        {
            x.ProductVariantId,
            x.WarehouseId
        })
        .Select(group => new InventoryReconcileInput
        {
            ProductVariantId = group.Key.ProductVariantId,
            WarehouseId = group.Key.WarehouseId,
            Quantity = group.Sum(x => x.Quantity)
        })
        .ToList();
}

       private UserAddressReconcileInput BuildAddressReconcileInput(
    CheckoutSession checkoutSession)
{
    var address = checkoutSession.UserAddress
        ?? throw new InvalidOperationException(
            "Checkout session chưa có địa chỉ giao hàng.");

    return new UserAddressReconcileInput
    {
        UserAddressId = address.Id,
        AddressDetail = address.AddressDetail,
        StateProvince = address.StateProvince,
        City = address.City,
        PostalCode = address.PostalCode,
        ProvinceName = address.ProvinceName,
        WardName = address.WardName,
        CountryId = address.CountryId,
        Latitude = address.Latitude,
        Longitude = address.Longitude
    };
}

        private List<PromotionReconcileInput>
            BuildPromotionReconcileInputs(
                CheckoutSession checkoutSession)
        {
            return checkoutSession
                .Promotions
                .Select(x => new PromotionReconcileInput
                {
                    PromotionId =
                        x.PromotionId,

                    IsActive =
                        x.IsActive,

                    StartDate =
                        x.StartDate,

                    EndDate =
                        x.EndDate,

                    UsageLimit =
                        x.UsageLimit,

                    UsedCount =
                        x.UsedCount,

                    Priority =
                        x.Priority,

                    IsStackable =
                        x.IsStackable,

                    Rules =
                        x.Rules
                            .Select(r => new PromotionRuleSnapshot
                            {
                                RuleId = r.RuleId,
                                Type = r.Type,
                                Operator = r.Operator,
                                Value = r.Value,
                                StringValue =
                                    r.StringValue
                            })
                            .ToList(),

                    Rewards =
                        x.Rewards
                            .Select(r => new PromotionRewardSnapshot
                            {
                                RewardId = r.RewardId,
                                Type = r.Type,
                                Value = r.Value,
                                MaxDiscountAmount =
                                    r.MaxDiscountAmount,
                                Scope = r.Scope,
                                GiftProductVariantId =
                                    r.GiftProductVariantId
                            })
                            .ToList(),

                    Targets =
                        x.Targets
                            .Select(t => new PromotionTargetSnapshot
                            {
                                TargetId = t.TargetId,
                                Type = t.Type,
                                ProductId = t.ProductId,
                                ProductVariantId =
                                    t.ProductVariantId,
                                CategoryId =
                                    t.CategoryId,
                                TagId =
                                    t.TagId
                            })
                            .ToList()
                })
                .ToList();
        }

        private List<VoucherReconcileInput>
            BuildVoucherReconcileInputs(
                CheckoutSession checkoutSession)
        {
            if (checkoutSession.UserAppliedPromotions is null)
            {
                return [];
            }

            return checkoutSession
                .UserAppliedPromotions
                .Where(x =>
                    x.VoucherId.HasValue)
                .Select(x => new VoucherReconcileInput
                {
                    PromotionVoucherId =
                        x.VoucherId!.Value,

                    PromotionId =
                        x.PromotionId,

                    VoucherName =
                        x.VoucherName,

                    VoucherCode =
                        x.VoucherCode,

                    Description =
                        x.Description,

                    StartedAt =
                        x.StartedAt,

                    EndedAt =
                        x.EndedAt,

                    ValidTimeDays =
                        x.ValidTimeDays,

                    IsActive =
                        x.IsActive,

                    UsedCount =
                        x.UsedCount,

                    ReserveQuantity =
                        x.ReserveQuantity,

                    UsageLimit =
                        x.UsageLimit
                })
                .ToList();
        }

        private List<CouponReconcileInput>
            BuildCouponReconcileInputs(
                CheckoutSession checkoutSession)
        {
            if (checkoutSession.UserAppliedPromotions is null)
            {
                return [];
            }

            return checkoutSession
                .UserAppliedPromotions
                .Where(x =>
                    x.CouponId.HasValue)
                .Select(x => new CouponReconcileInput
                {
                    PromotionCouponId =
                        x.CouponId!.Value,

                    PromotionId =
                        x.PromotionId,

                    Code =
                        x.Code,

                    Description =
                        x.Description,

                    UsageLimit =
                        x.UsageLimit,

                    UsedCount =
                        x.UsedCount,

                    StartedAt =
                        x.StartedAt,

                    EndedAt =
                        x.EndedAt,

                    IsActive =
                        x.IsActive
                })
                .ToList();
        }

        private List<WarehouseReconcileInput>
            BuildWarehouseReconcileInputs(
                CheckoutSession checkoutSession)
        {
            return checkoutSession
                .Shipments
                .SelectMany(x => x.Shipments)
                .GroupBy(x => x.WarehouseId)
                .Select(x =>
                {
                    var warehouse = x.First();

                    return new WarehouseReconcileInput
                    {
                        WarehouseId =
                            warehouse.WarehouseId,

                        WarehouseName =
                            warehouse.WarehouseName,

                        Address =
                            warehouse.WarehouseAddress
                    };
                })
                .ToList();
        }

        private List<UserAddressReconcileInput>
            BuildAddressReconcileInputs(
                CheckoutSession checkoutSession)
        {
            if (checkoutSession.UserAddress is null)
            {
                return [];
            }

            var address =
                checkoutSession.UserAddress;

            return
            [
                new UserAddressReconcileInput
        {
            UserAddressId =
                address.Id,

            AddressDetail =
                address.AddressDetail,

            StateProvince =
                address.StateProvince,

            City =
                address.City,

            PostalCode =
                address.PostalCode,

            ProvinceName=
                address.ProvinceName,

            WardName =
                address.WardName,

            CountryId =
                address.CountryId,

            Latitude =
                address.Latitude,

            Longitude =
                address.Longitude
        }
            ];
        }

        private PaymentReconcileInput
    BuildPaymentReconcileInput(
        CheckoutSession checkoutSession)
{
    return new PaymentReconcileInput
    {
        PaymentMethodId =
            checkoutSession.PaymentMethodId,

        PaymentName =
            checkoutSession.PaymentMethodName,

        PaymentCode =
            checkoutSession.PaymentMethodCode,

        IsOnline =
            checkoutSession.IsOnlinePayment
    };
}

private ShippingReconcileInput BuildShippingReconcileInput(
    CheckoutSession checkoutSession)
{
    return new ShippingReconcileInput
    {
        Shipments =
            checkoutSession.Shipments
                .SelectMany(x => x.Shipments)
                .Select(x => new ShippingShipmentReconcileInput
                {
                    WarehouseId =
                        x.WarehouseId,

                    ShipmentNumber =
                        x.ShipmentNumber,

                    ShippingMethods =
                        x.ShippingMethods
                            .Select(method => new ShippingMethodReconcileInput
                            {
                                ShippingMethodId =
                                    method.ShippingMethodId,

                                ShippingMethodName =
                                    method.ShippingMethodName,

                                ShippingCode =
                                    method.ShippingCode
                            })
                            .ToList(),

                    ShippingRates =
                        x.ShippingRates
                            .Select(rate => new ShippingRateReconcileInput
                            {
                                ShippingMethodId =
                                    rate.ShippingMethodId,

                                ShippingCode =
                                    rate.ShippingCode,

                                Rate =
                                    rate.Rate,

                                EstimatedDeliveryDate =
                                    rate.EstimatedDeliveryDate
                            })
                            .ToList()
                })
                .ToList(),

        ShippingSystemConfig =
            checkoutSession.ShippingSystemConfig,

        ShippingRateCalculatedAt =
            checkoutSession.ShippingRateCalculatedAt,

        ForceRateValidation = false
    };
}
    
    


private CheckoutResultDto MapToCheckoutResultDto(
    CheckoutSession session)
{
    return new CheckoutResultDto
    {
        CheckoutSessionId = session.CheckoutSessionId,

        UserAddress = _mapper.Map<UserAddressResponseDto>(
            session.UserAddress),

        CheckoutItems = session.CheckoutItems,

        Shipments = session.Shipments,

        PaymentMethodId = session.PaymentMethodId,

        PaymentMethodName = session.PaymentMethodName,

        TotalShippingFee = session.TotalShippingFee,

        DiscountShippingFee = session.DiscountShippingFee,

        DiscountOnTotal = session.DiscountOnTotal,

        Promotions = session.Promotions ?? [],

        IsFreeShipping = session.TotalShippingFee
                         - session.DiscountShippingFee <= 0,

        OrderGifted = session.OrderGifted ?? [],

        TotalOrderSubtotal = session.TotalOrderSubtotal,

        TotalPromotionAppliedOrderPrice =
            session.TotalPromotionAppliedOrderPrice
    };
}

}
}



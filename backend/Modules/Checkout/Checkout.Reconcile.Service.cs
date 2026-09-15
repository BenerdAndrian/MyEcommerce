using AutoMapper;
using InteractHub.Api.Infrastructure.Redis;

namespace Checkout
{
    public class CheckoutReconcileService
    {
    private readonly IRedisService _redisService;

    private readonly IVoucherService _voucherService;
    private readonly ICouponService _couponService;

    private readonly IUserAddressService _addressService;
    private readonly IPaymentService _paymentService;
    private readonly IShippingService _shippingService;

    private readonly IProductVariantService _productVariantService;
    private readonly IPackagingSpecService _packagingService;
    private readonly IInventoryService _inventoryService;

    private readonly IPromotionService _promotionService;
    private readonly IWarehouseService _warehouseService;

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
        IShippingService shippingService,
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

        _addressService = addressService;
        _paymentService = paymentService;
        _shippingService = shippingService;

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

            var voucher =
                await _voucherService.ValidateVoucherApplicationAsync(
                    voucherId,
                    session);

            session.UserAppliedPromotions ??= [];

            session.UserAppliedPromotions.Add(voucher);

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

            var voucher =
                await _voucherService.ValidateVoucherRemoveAsync(
                    voucherId,
                    session);

            session.UserAppliedPromotions?
                .RemoveAll(x => x.VoucherId == voucherId);

            var updated =
                await _checkoutCalculationService
                    .RemoveVoucherCalculationAsync(
                        voucher,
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
        public async Task<CheckoutSession> RemoveCouponFromCheckoutAsync(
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
                    .RemoveCouponCalculationAsync(checkoutSession);

            await _redisService.SetAsync(
                checkoutSessionId,
                updatedCheckoutSession);

            return MapToCheckoutResultDto(updatedCheckoutSession);
        }

        public async Task<CheckoutResultDto>
         ChangeUserAddress(
             int userAddressId,
             string checkoutSessionId)
        {
            var session =
                await _redisService.GetAsync<CheckoutSession>(
                    checkoutSessionId);

            if (session == null)
                throw new NotFoundException(
                    "Không tìm thấy checkout session.");

            await _addressService
                .ValidateUserAddressAsync(
                    userAddressId,
                    session.UserId);

            session.UserAddressId = userAddressId;

            var updated =
                await _checkoutCalculationService
                    .ChangingUserAddressCalculationAsync(
                        session);

            await _redisService.SetAsync(
                checkoutSessionId,
                updated);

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
                paymentMethod.Name;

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
                await _shippingService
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
            var productInputs = items
                .Select(x => new ProductReconcileInput
                {
                    ProductId = x.ProductId,
                    ProductVariantId = x.ProductVariantId,
                    ProductName = x.ProductName,
                    SKU = x.SKU,
                    OptionValues = x.OptionValues,
                    UnitPrice = x.UnitPrice,
                    IsRequiredSeparateParcel =
                        x.IsRequiredSeparateParcel
                })
                .ToList();

            var productChanges =
                await _productVariantService
                    .CheckoutReconcile(productInputs);

            result.Changes.AddRange(
                productChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // PACKAGING
            var packagingInputs =
                BuildPackagingReconcileInputs(checkoutSession);

            var packagingChanges =
                await _packagingService
                    .CheckoutReconcile(packagingInputs);

            result.Changes.AddRange(
                packagingChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // INVENTORY
            var inventoryInputs =
                BuildInventoryReconcileInputs(checkoutSession);

            var inventoryChanges =
                await _inventoryService
                    .CheckoutReconcile(inventoryInputs);

            result.Changes.AddRange(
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

                result.Changes.AddRange(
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

                result.Changes.AddRange(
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

                result.Changes.AddRange(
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

            result.Changes.AddRange(
                warehouseChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // ADDRESS
            var addressInput =
                BuildAddressReconcileInput(
                    checkoutSession);

            var addressChanges =
                await _addressService
                    .CheckoutReconcile(addressInput);

            result.Changes.AddRange(
                addressChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // SHIPPING
            var shippingInput =
                BuildShippingReconcileInput(
                    checkoutSession);

            var shippingChanges =
                await _shippingService
                    .CheckoutReconcile(shippingInput);

            result.Changes.AddRange(
                shippingChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            // PAYMENT
            var paymentChanges =
                await _paymentService
                    .CheckoutReconcile(
                        checkoutSession.PaymentMethodId);

            result.Changes.AddRange(
                paymentChanges.Select(
                    x => _checkoutChangeBuilder.Build(x)));


            result.CheckoutStatus =
                result.Changes.Count > 0
                    ? CheckoutSessionStatus.Changed
                    : CheckoutSessionStatus.Active;

            return result;
        }

        public async Task<CheckoutSession>
          UpdateCheckoutAfterReconcile(
              CheckoutSession checkoutSession,
              CheckoutReconcileResultDto reconcileResult)
        {
            if (reconcileResult.Changes.Count == 0)
                return checkoutSession;
            //validate các change
            _changeValidator.Validate(reconcileResult.Changes);

            return await _checkoutCalculationService
                .RebuildAsync(
                    checkoutSession,
                    reconcileResult);
        }
    }
}

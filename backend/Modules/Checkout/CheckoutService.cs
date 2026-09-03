public class CheckoutService
{
    private readonly IUnitOfWork _unitOfWork;
    public CheckoutService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<CheckoutResultDto> CheckoutItemAsync(int id, CheckoutItemDto dto)
    {
        var productVariant = _productVariantRepository.GetProductVariantByIdAsync(id);
        //lấy default method (db nên có property IsDefault,sau này chuyển cũng dễ)
        //default payment là COD
        var userAddress = await _userAddressRepository.GetDefaultUserAddress();
        if (userAddress == null) userAddress = await _userAddressRepository.GetAllAsync()[0];
        //hàm này xem tìm các promotion auto áp lên product hiện tại + tính toán, kiểm tra xem order này hợp lệ ko(số lượng có hợp rule ko,...);
        //nó trả về số tiền đc discount tổng cộng + discountShippingFee + gift nếu có.
        var promotion = await _promotionRepository.ValidatePromotionRuleOnItem(id, dto);
        var promotionTotalUnitPrice = (dto.Quantity * productVariant.Price) - promotion.PromotionDiscount;
        var item = new OrderItemCommand
        {
            productVariantId = id,
            Quantity = dto.Quantity,
        };
        var items = new List<OrderItemCommand>()
       {
           item,
       };
        //bao gồm lấy shipping method default, và check available ko,ko thì lại lấy shipping method khác có priority cao hơn đến khi thỏa(shipment split đều hỗ trợ)

        var bestOption = await CheckoutCoreAsync(
         false,
         ShippingMethod,
         userAddress.userAddressId,
         items
        );
        //kiểm tra xem các split shipment có đều support COD ko? nếu chỉ 1 trong số shipment ko support thì coi như order ko support cod.
        var isSupportedCodPayment = isSupportedCodPaymentMethod(bestOption);
        //kiểm tra default shipment method, nếu 1 shipment ko hỗ trợ method đó thì coi như method đó unavailable,chuyển sang method có priority tăng dần, đáp ứng thì chọn
        var DefaultSupportedShipmentMethod = DefaultSupportedShipmentMethod(bestOption);
        var payment = _paymentMethodRepository.GetPaymentMethodName("COD");
        if (payment == null) payment = await _paymentMethodRepository.GetAllPaymentMethodAsync();
        var paymentMethods = await _paymentMethodRepository.GetAllPayments();
        if (paymentMethods == null || !paymentMethods.Any()) throw new NotFoundException("Không có bất kỳ phương thức thanh toán nào.");
        var shipmentMethods = await _shipmentMethodRepository.GetAllMethods();
        if (shipmentMethods == null || !shipmentMethods.Any()) throw new NotFoundException("không tìm thấy shipment method nào.");

        var optionValues = productVariant.ProductVariantValues.select(x => new OptionValueDto
        {
            OptionValueID = x.OptionValueId,
            OptionName = x.OptionValue.ProductOption.OptionName,
            OptionValueName = x.OptionValue.Value
        });
        var totalShippingFee = bestOption.Sum(x => x.ShippingFee);
        var checkoutItems = new CheckoutItem
        {
            ProductVariantId = id,
            ProductName = productVariant.Product.ProductName,
            OptionValues = optionValues,
            Quantity = dto.Quantity,
            PrimaryProductImage = productVariant.ProductImages.Select(x => x.IsPrimary),
            UnitPrice = productVariant.Price,
            DiscountAmount = promotion.PromotionDiscount,
            CheckoutItemGifted = promotion.Gift,
            PromotionTotalUnitPrice = promotionTotalUnitPrice
        };
        var shipments = bestOption.Select(x => new CheckoutShipmentDto
        {
            WarehouseId = x.WarehouseId,
            WarehouseName = x.WarehouseName,
            ShippingFee = x.ShippingFee,
            EstimatedMinDays = x.EstimatedMinDays,
            EstimatedMaxDays = x.EstimatedMaxDays,
            Items = x.Items
        });
        return new CheckoutResultDto
        {
            UserAddress = _mapper.Map<UserAddressResponseDto>(userAddress),
            CheckoutItems = checkoutItems,
            Shipments = shipments,
            ShippingMethodId = bestOption.ShippingMethodId,
            ShippingMethodName = bestOption.ShippingMethodName,
            PaymentMethodId = payment.PaymentMethodId,
            PaymentMethodName = payment.PaymentMethodName,
            TotalShippingFee = totalShippingFee,
            DiscountShippingFee = promotion.DiscountShippingFee,
            DiscountOnTotal = promotion.DiscountOnTotal,
            IsFreeShipping = promotion.IsFreeShipping,
            OrderGifted = promotion.GiftedItems.Select(x => new GiftedItem
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity
            }).ToList(),
            PaymentMethods = paymentMethods.Select(x => new CheckoutPaymentMethodDto
            {
                PaymentMethodId = x.PaymentMethodId,
                Name = x.PaymentMethodName,
                IsAvailable = x.PaymentMethodName == "COD" ? isSupportedCodPayment ? true : false : x.IsActive,
                IsDefault = x.IsDefault,
            }).ToList(),
            ShipmentMethods = shipments.Select(x => new CheckoutShipmentMethodDto
            {
                ShipmentMethodId = x.ShipmentMethodId,
                Name = x.MethodName,
                IsAvailable = bestOption.SupportedShipments.Select(x => x.ShipmentMethodId == x.ShipmentMethodId).Select(x => x.IsAvailable),
                IsDefault = x.IsDefault,
            }).ToList(),
            TotalPromotionAppliedOrderPrice = promotionTotalUnitPrice,
        };
    }

    public async Task<CheckoutResultDto> CheckoutMyCartAsync(List<CheckoutCartDto> dto)
    {
        var productVariantIds = dto.Select(x => x.ProductVariantId).Distinct().ToList();
        var productVariants = _productVariantRepository.GetAllByIds(productVariantIds);
        if (productVariants.Count != productVariantIds.Count) throw new BadRequestException("một hoặc một vài sản phẩm không có thật.");
        var userId = _userCurrentService.UserId;
        var userCart = _cartRepository.GetCartByUserIdAsync(userId);
        if (userCart == null) throw new NotFoundException("bạn chưa tạo giỏ hàng.");
        var cartItems = _cartItemRepository.GetAllCartItemByCartId(userCart.CartId);
        if (cartItems == null || !cartItems.Any()) throw new BadRequestException("Giỏ hàng của bạn đang trống.");
        var hasProductNotInCart = await HasProductNotInCart(dto, cartItems);
        if (hasProductNotInCart) throw new BadRequestException("trong danh sách sản phẩm bạn chọn có sản phẩm không tồn tại trong giỏ hàng.");
        //----------------------------build data cho checkoutResult-------------------------
        var userAddress = await _userAddressRepository.GetDefaultUserAddress();
        if (userAddress == null) userAddress = await _userAddressRepository.GetAllAsync()[0];
        //lấy các promotion có tác động lên các product trong danh sách dto, tính toán, validate, và áp dụng reward tương ứng...
        var promotions = await _promotionService.EvaluateAutoPromotionApplyOnMultipleItems(dto);
        var items = dto.Select(x => new OrderItemCommand
        {
            productVariantId = x.id,
            Quantity = x.Quantity,
        });
        var bestOption = await CheckoutCoreAsync(
       true,
       ShippingMethod,
       userAddress.userAddressId,
       items
      );
        var isSupportedCodPayment = isSupportedCodPaymentMethod(bestOption);
        //kiểm tra default shipment method, nếu 1 shipment ko hỗ trợ method đó thì coi như method đó unavailable,chuyển sang method có priority tăng dần, đáp ứng thì chọn
        var DefaultSupportedShipmentMethod = DefaultSupportedShipmentMethod(bestOption);
        var payment = _paymentMethodRepository.GetPaymentMethodName("COD");
        if (payment == null) payment = await _paymentMethodRepository.GetAllPaymentMethodAsync();
        var paymentMethods = await _paymentMethodRepository.GetAllPayments();
        if (paymentMethods == null || !paymentMethods.Any()) throw new NotFoundException("Không có bất kỳ phương thức thanh toán nào.");
        var shipmentMethods = await _shipmentMethodRepository.GetAllMethods();
        if (shipmentMethods == null || !shipmentMethods.Any()) throw new NotFoundException("không tìm thấy shipment method nào.");
        var OptionValues = productVariants.selectMany(x => x.ProductVariantValues.Select(x => new OptionValueDto
        {
            OptionValueID = x.OptionValueId,
            OptionName = x.OptionValue.ProductOption.OptionName,
            OptionValueName = x.OptionValue.Value
        }));
        var totalShippingFee = bestOption.Sum(x => x.ShippingFee);
        var orderTotalPrice = dto.Sum(x => (productVariants.FirstOrDefault(y => y.productVariantId == x.ProductVariantId).Price * x.Quantity) - promotions.Select(y => y.ProductVariantId == x.ProductVariantId).DiscountAmount) + (totalShippingFee - promotions.DiscountShippingFee);
        var checkoutItems = dto.Select(x => new CheckoutItem
        {
            ProductVariantId = x.ProductVariantId,
            ProductName = productVariants.FirstOrDefault(y => y.ProductVariantId == x.ProductVariantId).Select(x => x.ProductName),
            OptionValues = productVariants.FirstOrDefault(u => u.ProductVariantId == x.ProductVariantId).SelectMany(x => x.ProductVariantValues.Select(x => new OptionValueDto
            {
                OptionValueID = x.OptionValueId,
                OptionName = x.OptionValue.ProductOption.OptionName,
                OptionValueName = x.OptionValue.Value
            })),
            Quantity = x.Quantity,
            PrimaryProductImage = productVariants.FirstOrDefault(y => y.productVariantId == x.ProductVariantId).ProductImages.Select(x => x.IsPrimary),
            UnitPrice = productVariants.FirstOrDefault(y => y.productVariantId == x.ProductVariantId).Price,
            DiscountAmount = promotions.Select(y => y.ProductVariantId == x.ProductVariantId).DiscountAmount,
            CheckoutItemGifted = promotions.Select(y => y.ProductVariantId == x.ProductVariantId).Gift,
            PromotionTotalUnitPrice = (productVariants.FirstOrDefault(y => y.productVariantId == x.ProductVariantId).Price * x.Quantity) - promotions.Select(y => y.ProductVariantId == x.ProductVariantId).DiscountAmount,
        });
        //-------------------------

        var shipments = bestOption.Select(x => new CheckoutShipmentDto
        {
            WarehouseId = x.WarehouseId,
            WarehouseName = x.WarehouseName,
            ShippingFee = x.ShippingFee,
            EstimatedMinDays = x.EstimatedMinDays,
            EstimatedMaxDays = x.EstimatedMaxDays,
            Items = x.Items
        });
        return new CheckoutResultDto
        {
            UserAddress = _mapper.Map<UserAddressResponseDto>(userAddress),
            CheckoutItems = checkoutItems,
            Shipments = shipments,
            ShippingMethodId = bestOption.ShippingMethodId,
            ShippingMethodName = bestOption.ShippingMethodName,
            PaymentMethodId = payment[0].PaymentMethodId,
            PaymentMethodName = payment[0].PaymentMethodName,
            TotalShippingFee = totalShippingFee,
            DiscountShippingFee = promotions.DiscountShippingFee,
            DiscountOnTotal = promotions.DiscountOnTotal,
            IsFreeShipping = promotions.IsFreeShipping,
            OrderGifted = promotions.GiftedItems.Select(x => new GiftedItem
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity
            }).ToList(),
            PaymentMethods = paymentMethods.Select(x => new CheckoutPaymentMethodDto
            {
                PaymentMethodId = x.PaymentMethodId,
                Name = x.PaymentMethodName,
                IsAvailable = x.PaymentMethodName == "COD" ? isSupportedCodPayment ? true : false : x.IsActive,
                IsDefault = x.IsDefault,
            }).ToList(),
            ShipmentMethods = shipments.Select(x => new CheckoutShipmentMethodDto
            {
                ShipmentMethodId = x.ShipmentMethodId,
                Name = x.MethodName,
                IsAvailable = bestOption.SupportedShipments.Select(x => x.ShipmentMethodId == x.ShipmentMethodId).Select(x => x.IsAvailable),
                IsDefault = x.IsDefault,
            }).ToList(),
            TotalPromotionAppliedOrderPrice = orderTotalPrice,
        };
    }
    //Orchestrator function
    private async Task<CheckoutResultDto> CheckoutCoreAsync(
    int ShippingMethodId,
    List<OrderItemCommand> Items)
    {
        // chuẩn bị các data sản phẩm mua
        var checkoutData = await PrepareCheckoutData(Items);
        //chuẩn bị các data địa chỉ người dùng
        var userAddress = await _userAddressService.PrepareUserAddressData();
        //Chuẩn bị data promotion cho các sản phẩm
        var promotionResult = await _promotionEngine.EvaluateAsync(Items);
        //chuẩn bị xử lý fullfillment
        var ShipmentBestOption = await _shippingAllocationService.FindBestShipmentAllocationAsync(Items, ShippingMethodId, userAddress);
        //chuẩn bị data payment
        var supportedPaymentMethods = await _paymentService.OptSupportedPaymentMethod(ShipmentBestOption);
        //tạo data checkout gửi client
        var checkoutResultDto = BuildCheckoutResult(checkoutData, userAddress, promotionResult, ShipmentBestOption, supportedPaymentMethods);
        return checkoutResultDto;
    }
    public async Task PrepareCheckoutData(bool hasOrderMyCart, List<OrderItemCommand> items)
    {
        var productVariantIds = items.Select(x => x.ProductVariantId).Distinct.ToList();
        validateIds(productVariantIds);
        var productVariants = await _productVariantRepository.GetByIdsAsync(productVariantIds);
        if (productVariants.Count != productVariantIds.Count) throw new BadRequestException("Một hoặc một vài sản phẩm ko tồn tại.");
        var product = await _InventoryService.DoesStockHasEnoughInventory(items);
        if (product != null && product.Any()) throw new BadRequestException($"Các sản phẩm... được đặt vượt quá số lượng tồn kho.");
        if (hasOrderMyCart)
        {
            var userId = _currentUser.UserId;
            var cartItems = _cartRepository.GetCartItemByUserId(userId);
            if (cartItems == null) throw new NotFoundException("Không tìm thấy giỏ hàng của user.");
            if (!cartItems.Any()) throw new BadRequestException("giỏ hàng của bạn đang trống.");
            var hasProductInCart = await _cartService.HasProductInCart(productVariantIds, cartItems);
            if (!hasProductInCart) throw new BadRequestException("Một hoặc một vài sản phẩm ko có trong giỏ hàng");
        }


    }
    //-----------------------------------------------------------------------------------------------
    // private async Task CheckoutCoreAsync(
    // bool orderFromMyCart,
    // int ShippingMethodId,
    // int UserAddressId,
    // List<OrderItemCommand> Items
    // )

    // {
    //     await _unitOfWork.BeginTransactionAsync();
    //     var userAddress = await _userAddressRepository.GetByIdAsync(UserAddressId);
    //     if (userAddress == null) throw new NotFoundException("Không tìm thấy thông tin địa chỉ nhận hàng.");
    //     var unFullFilled = await _inventoryService.isAvailableQuantityFullfillForEachOrderItem(Items);

    //     if (unFullFilled.Any())
    //     {
    //         throw new BadRequestException($"Số lượng đặt của các mặt hàng có mã [{unFullFilled}] vượt quá số hàng có thể cung cấp của hệ thống");
    //     }
    //     var variantIds = Items.Select(x => x.productVariantId).Distinct().ToList();
    //     var notExistedProduct = await _productVartiantRepository.GetNotExistedProductAsync(variantIds);
    //     if (notExistedProduct.Any()) throw new BadRequestException($"Có các sản phẩm [{string.Join(", ", notExistedProduct)}] " + "không còn được bán hoặc không còn tồn tại.");
    //     //hàm bestOption: kiểm tra warehouse có đảm bảo số lượng ko(bao gồm full và partial stock, tính toán và lấy ra option shipping(provider,warehouse gần nhất) tối ưu nhất cho shipmentMethod user chọn)
    //     var bestOption = await _shippingAllocationService.FindBestShipmentAllocationAsync(Items, ShippingMethodId, userAddress);
    //     if (bestOption == null || !bestOption.Any()) throw new BadRequestException("Hiện chưa thể tìm đc lựa chọn tối ưu cho bạn.");
    //     return bestOption;
    // }
}
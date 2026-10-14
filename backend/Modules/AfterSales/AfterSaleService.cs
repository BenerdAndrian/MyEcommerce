using AutoMapper;
using Microsoft.EntityFrameworkCore;
using es;
using Infrastructure.Storage.Contracts;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Http.HttpResults;

namespace InteractHub.Api.Services;

public class AfterSalesService : IAfterSalesService
{
    // ============================================================
    // DEPENDENCIES
    // ============================================================


    private readonly IAfterSalesRepository _afterSalesRepository;
    private readonly IAftersaleImageService _aftersaleImageService;
    private readonly ICountriesRepository _countriesRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IOrderItemRepository _orderItemRepository;
    private readonly IUserAddressRepository _userAddressRepository;
    private readonly IOrderWarehouseRepository _orderWarehouseRepository;
    private readonly IOrderWarehouseShipmentRepository _orderWarehouseShipmentRepository;
    private readonly IAfterSaleShipmentRepository _afterSaleShipmentRepository;
    private readonly IOrderWarehouseShipmentProviderRepository
        _orderWarehouseShipmentProviderRepository;
    private readonly IOrderWarehouseShipmentParcelProviderRepository
        _orderWarehouseShipmentParcelProviderRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockRepository _stockRepository;

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUserService;
    private readonly IMapper _mapper;
    private readonly IImageService _imageService;
    private readonly IPackagingSpecService _packagingService;
    private readonly IWarehouseService _warehouseService;
    private readonly IParcelEstimationService _parcelEstimationService;
    private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IRedisService _redisService;
    private readonly IShippingCalculationService _shippingCalculation;
    private readonly IOrderItemLifecycleService _orderItemLifecycleService;
    private readonly IBusinessSettingsService _businessSettings;
    private readonly IPaymentRefundService _paymentRefundService;
    private readonly TimeProvider _timeProvider;

    // ============================================================
    // CONSTRUCTOR
    // ============================================================

    public AfterSalesService(
        IAfterSalesRepository afterSalesRepository,
        IOrderRepository orderRepository,
        IOrderItemRepository orderItemRepository,
        IUserAddressRepository userAddressRepository,
        IOrderWarehouseRepository orderWarehouseRepository,
        IOrderWarehouseShipmentRepository orderWarehouseShipmentRepository,
        IAfterSaleShipmentRepository afterSaleShipmentRepository,
        IOrderWarehouseShipmentProviderRepository
            orderWarehouseShipmentProviderRepository,
        IOrderWarehouseShipmentParcelProviderRepository
            orderWarehouseShipmentParcelProviderRepository,
        IProductVariantRepository productVariantRepository,
        IWarehouseRepository warehouseRepository,
        IStockRepository stockRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        IMapper mapper,
        IImageService imageService,
        IPackagingSpecService packagingService,
        IWarehouseService warehouseService,
        IParcelEstimationService parcelEstimationService,
        IShippingAllocationService shippingAllocationService,
        IRedisService redisService,
        IShippingCalculationService shippingCalculation,
        IAftersaleImageService aftersaleImageService,
        ICountriesRepository countriesRepository,
        IOrderItemLifecycleService orderItemLifecycleService,
        IBusinessSettingsService businessSettings,
        IPaymentRefundService paymentRefundService,
        TimeProvider timeProvider)
    {
        _orderItemLifecycleService = orderItemLifecycleService;
        _businessSettings = businessSettings;
        _paymentRefundService = paymentRefundService;
        _timeProvider = timeProvider;
        _aftersaleImageService = aftersaleImageService;
        _countriesRepository = countriesRepository;
        _afterSalesRepository = afterSalesRepository;
        _orderRepository = orderRepository;
        _orderItemRepository = orderItemRepository;
        _userAddressRepository = userAddressRepository;
        _orderWarehouseRepository = orderWarehouseRepository;
        _orderWarehouseShipmentRepository =
            orderWarehouseShipmentRepository;
        _afterSaleShipmentRepository = afterSaleShipmentRepository;
        _orderWarehouseShipmentProviderRepository =
            orderWarehouseShipmentProviderRepository;
        _orderWarehouseShipmentParcelProviderRepository =
            orderWarehouseShipmentParcelProviderRepository;
        _productVariantRepository = productVariantRepository;
        _warehouseRepository = warehouseRepository;
        _stockRepository = stockRepository;

        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _mapper = mapper;
        _imageService = imageService;
        _packagingService = packagingService;
        _warehouseService = warehouseService;
        _parcelEstimationService = parcelEstimationService;
        _shippingAllocationService = shippingAllocationService;
        _redisService = redisService;
        _shippingCalculation = shippingCalculation;
    }



    // ============================================================
    // GET ALL AFTER-SALES
    // Admin / Warehouse
    // ============================================================

    public async Task<PagedResult<AfterSalesDto>> GetAllAfterSalesAsync(
      AfterSalesQueryDto request,
      CancellationToken cancellationToken)
    {
        var afterSales =
            await _afterSalesRepository.QueryAfterSalesAsync(
                request,
                cancellationToken);

        return _mapper.Map<PagedResult<AfterSalesDto>>(afterSales);
    }


    // ============================================================
    // GET MY AFTER-SALES
    // Customer
    // ============================================================

    public async Task<PagedResult<AfterSalesDto>> GetMyAfterSalesAsync(
      AfterSalesQueryDto request,
      CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;

        var myAfterSales =
            await _afterSalesRepository.QueryByUserIdAsync(
                userId,
                request,
                cancellationToken);

        return _mapper.Map<PagedResult<AfterSalesDto>>(myAfterSales);
    }


    // ============================================================
    // GET AFTER-SALES DETAIL
    // Customer / Admin / Warehouse
    // ============================================================

    //chia quyen tranh viec, user 1 nhan id user khac xem duoc request cua user khac
    public async Task<AfterSaleDetailDto> GetAfterSalesByIdAsync(
        int afterSalesId,
        CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        var role = _currentUserService.Role;

        AfterSales? afterSale;

        if (role == "Customer")
        {
            afterSale =
                await _afterSalesRepository.GetByIdForUserAsync(
                    afterSalesId,
                    userId,
                    cancellationToken);

            if (afterSale == null)
                throw new NotFoundException(
                    "Không tìm thấy yêu cầu after-sale.");
        }
        else
        {
            afterSale =
                await _afterSalesRepository.GetByIdAsync(
                    afterSalesId,
                    cancellationToken);
        }

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy yêu cầu after-sale.");

        return _mapper.Map<AfterSaleDetailDto>(afterSale);
    }

    // ============================================================
    // CREATE RETURN REQUEST
    // Customer
    // ============================================================

    public async Task<AfterSaleDetailDto> CreateReturnRequestAsync(
     ReturnRequestModel request,
     CancellationToken cancellationToken)
    {
        // ============================================================
        // 1. GET CURRENT USER
        // ============================================================

        var userId = _currentUserService.UserId;


        // ============================================================
        // 2. GET ORDER
        // ============================================================

        var order = await _orderRepository.GetByIdWithItemsAsync(
            request.OrderId);

        if (order == null)
            throw new NotFoundException(
                "Không tìm thấy order.");


        // ============================================================
        // 3. CHECK ORDER OWNERSHIP
        // ============================================================

        if (order.UserID != userId)
            throw new ForbiddenException(
                "Order không thuộc về người dùng hiện tại.");


        // ============================================================
        // 4. GET ORDER ITEM
        // ============================================================

        var orderItem = order.OrderItems.FirstOrDefault(x =>
            x.Id == request.OrderItemId &&
            x.ProductVariantID == request.ProductVariantId);

        if (orderItem == null)
            throw new NotFoundException(
                "OrderItem không thuộc order hoặc ProductVariant không khớp.");


        // ============================================================
        // 5. CHECK PICKUP ADDRESS
        // ============================================================

        var pickupAddress = await _userAddressRepository.GetByIdAsync(
            request.PickUpAddressId,
            q => q.Include(x => x.Country));

        if (pickupAddress == null)
            throw new NotFoundException(
                "Không tìm thấy địa chỉ lấy hàng.");

        if (pickupAddress.UserId != userId)
            throw new ForbiddenException(
                "Bạn không có quyền sử dụng địa chỉ này.");


        // ============================================================
        // 6. CHECK ITEM DELIVERY STATUS
        // ============================================================

        _orderItemLifecycleService.EnsureAfterSalesAllowed(orderItem);


        // ============================================================
        // 7. VALIDATE QUANTITY
        // ============================================================

        if (request.Quantity <= 0)
            throw new BadRequestException(
                "Số lượng trả hàng phải lớn hơn 0.");

        if (request.Quantity > orderItem.Quantity)
            throw new BadRequestException(
                "Số lượng trả hàng không được lớn hơn số lượng đã mua.");


        // ============================================================
        // 8. CHECK EXISTING AFTER-SALES QUANTITY
        // ============================================================

        var totalAfterSalesQuantity =
            await _afterSalesRepository
                .GetTotalAfterSalesQuantityByOrderItemIdAsync(
                    orderItem.Id,
                    cancellationToken);

        var remainingQuantity =
            orderItem.Quantity - totalAfterSalesQuantity;

        if (request.Quantity > remainingQuantity)
        {
            throw new BadRequestException(
                $"Chỉ còn {remainingQuantity} sản phẩm có thể yêu cầu trả hàng.");
        }


        // ============================================================
        // 9. CREATE PICKUP ADDRESS SNAPSHOT
        // ============================================================

        var pickupAddressSnapshot = new AfterSaleAddressSnapshot
        {
            LogisticAddressType = LogisticAddressType.Pickup,

            ReceiverName = pickupAddress.ReceiverName,
            PhoneNumber = pickupAddress.ReceiverPhone,

            CountryName = pickupAddress.Country.CountryName,
            StateProvince = pickupAddress.StateProvince,
            City = pickupAddress.City,
            PostalCode = pickupAddress.PostalCode,

            ProvinceName = pickupAddress.ProvinceName,
            WardName = pickupAddress.WardName,
            AddressDetail = pickupAddress.AddressDetail,

            Latitude = pickupAddress.Latitude,
            Longitude = pickupAddress.Longitude
        };


        // ============================================================
        // 10. CREATE AFTER-SALES
        // ============================================================

        var returnRequest = new AfterSales
        {
            UserId = userId,

            OrderId = order.Id,

            AfterSaleType = AfterSaleType.Return,

            ReturnReason = request.Reason,

            Note = request.Note,

            RequestedAt = DateTime.UtcNow,

            // Hạn mở yêu cầu của item tại thời điểm tạo (policy 7.2)
            RequestDeadlineSnapshot = orderItem.AfterSalesDeadline,

            // Enum mặc định (0) là Approved: phải đặt Pending, trước đây request được "duyệt" ngay khi tạo
            AfterSaleRequestStatus = AfterSaleRequestStatus.Pending,
            InspectionStatus = InspectionStatus.Pending,

            Item = new AfterSalesItem
            {
                OrderItemId = orderItem.Id,

                ProductVariantId = orderItem.ProductVariantID,

                ReturnQuantity = request.Quantity
            },

            AfterSalePickUpAddressSnapshot =
                pickupAddressSnapshot
        };


        // ============================================================
        // 11. SAVE AFTER-SALES
        // ============================================================

        await _afterSalesRepository.AddAsync(
            returnRequest,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync();


        // ============================================================
        // 12. UPLOAD IMAGES
        // ============================================================

        if (request.ImageFiles is { Count: > 0 })
        {
            await _aftersaleImageService.UploadAfterSaleImagesAsync(
                returnRequest.Id,
                request.ImageFiles,
                "AfterSaleImages");
        }


        // ============================================================
        // 13. RETURN DETAIL DTO
        // ============================================================

        return new AfterSaleDetailDto
        {
            AfterSaleId = returnRequest.Id,

            OrderId = returnRequest.OrderId,

            AfterSaleType = returnRequest.AfterSaleType,

            ReturnReason = returnRequest.ReturnReason,

            ExchangeReason = returnRequest.ExchangeReason,

            RequestedAt = returnRequest.RequestedAt,

            InspectedAt = returnRequest.InspectedAt,

            Note = returnRequest.Note,

            AfterSaleItems =
                new AfterSaleItemDto
                {
                    OrderItemId = returnRequest.Item.OrderItemId,

                    ProductVariantId =
                        returnRequest.Item.ProductVariantId,

                    ReturnQuantity =
                        returnRequest.Item.ReturnQuantity
                },


            AfterSaleExchangeItems = null,

            PickUpAddress = new AfterSaleAddressSnapshotDto
            {
                ReceiverName =
                    pickupAddressSnapshot.ReceiverName,

                PhoneNumber =
                    pickupAddressSnapshot.PhoneNumber,

                CountryName =
                    pickupAddressSnapshot.CountryName,

                StateProvince =
                    pickupAddressSnapshot.StateProvince,

                City =
                    pickupAddressSnapshot.City,

                PostalCode =
                    pickupAddressSnapshot.PostalCode,

                ProvinceName =
                    pickupAddressSnapshot.ProvinceName,

                WardName =
                    pickupAddressSnapshot.WardName,

                AddressDetail =
                    pickupAddressSnapshot.AddressDetail,

                Latitude =
                    pickupAddressSnapshot.Latitude,

                Longitude =
                    pickupAddressSnapshot.Longitude
            },

            DeliveryAddress = null
        };
    }

    // ============================================================
    // CREATE EXCHANGE REQUEST
    // Customer
    // ============================================================

    public async Task<AfterSaleDetailDto> CreateExchangeRequestAsync(
      ExchangeRequestModel request,
      CancellationToken cancellationToken)
    {
        // ============================================================
        // 1. GET CURRENT USER
        // ============================================================

        var userId = _currentUserService.UserId;


        // ============================================================
        // 2. VALIDATE REQUEST
        // ============================================================

        if (request.ProductExchangeFrom == null)
            throw new BadRequestException(
                "Product exchange from is required.");

        if (request.ProductExchangeTo == null)
            throw new BadRequestException(
                "Product exchange to is required.");

        if (request.ProductExchangeFrom.Quantity <= 0)
            throw new BadRequestException(
                "Exchange quantity must be greater than zero.");

        if (request.ProductExchangeTo.Quantity <= 0)
            throw new BadRequestException(
                "Replacement quantity must be greater than zero.");


        // ============================================================
        // 3. GET ORDER
        // ============================================================

        var order = await _orderRepository.GetByIdWithItemsAsync(
            request.ProductExchangeFrom.OrderId);

        if (order == null)
            throw new NotFoundException(
                "Order not found.");


        // ============================================================
        // 4. CHECK ORDER OWNERSHIP
        // ============================================================

        if (order.UserID != userId)
            throw new ForbiddenException(
                "You are not allowed to create an exchange request for this order.");


        // ============================================================
        // 5. GET PICKUP ADDRESS
        // ============================================================

        var pickupAddress = await _userAddressRepository.GetByIdAsync(
            request.PickUpAddressId,
            q => q.Include(x => x.Country));

        if (pickupAddress == null)
            throw new NotFoundException(
                "Không tìm thấy địa chỉ lấy hàng.");


        // ============================================================
        // 6. CHECK PICKUP ADDRESS OWNERSHIP
        // ============================================================

        if (pickupAddress.UserId != userId)
            throw new ForbiddenException(
                "Bạn không có quyền sử dụng địa chỉ lấy hàng này.");


        // ============================================================
        // 7. GET DELIVERY ADDRESS
        // ============================================================

        var deliveryAddress = await _userAddressRepository.GetByIdAsync(
            request.DeliveryAddressId,
            q => q.Include(x => x.Country));

        if (deliveryAddress == null)
            throw new NotFoundException(
                "Không tìm thấy địa chỉ giao hàng.");


        // ============================================================
        // 8. CHECK DELIVERY ADDRESS OWNERSHIP
        // ============================================================

        if (deliveryAddress.UserId != userId)
            throw new ForbiddenException(
                "Bạn không có quyền sử dụng địa chỉ giao hàng này.");


        // ============================================================
        // 9. GET ORIGINAL ORDER ITEM
        // ============================================================

        var orderItem = await _orderItemRepository
            .GetByOrderIdAndProductVariantIdAsync(
                order.Id,
                request.ProductExchangeFrom.ProductVariantId,
                cancellationToken);

        if (orderItem == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm trong đơn hàng.");


        // ============================================================
        // 10. CHECK ITEM DELIVERY STATUS
        // ============================================================

        _orderItemLifecycleService.EnsureAfterSalesAllowed(orderItem);


        // ============================================================
        // 11. VALIDATE ORIGINAL QUANTITY
        // ============================================================

        if (request.ProductExchangeFrom.Quantity >
            orderItem.Quantity)
        {
            throw new BadRequestException(
                "Số lượng sản phẩm yêu cầu đổi không được vượt quá " +
                "số lượng đã mua.");
        }


        // ============================================================
        // 12. CHECK EXISTING AFTER-SALES QUANTITY
        // ============================================================

        var exchangedQuantity =
            await _afterSalesRepository
                .GetAfterSaleQuantityAsync(
                    order.Id,
                    orderItem.Id,
                    cancellationToken);

        var remainingQuantity =
            orderItem.Quantity - exchangedQuantity;

        if (request.ProductExchangeFrom.Quantity >
            remainingQuantity)
        {
            throw new BadRequestException(
                $"Chỉ còn {remainingQuantity} sản phẩm có thể yêu cầu đổi.");
        }


        // ============================================================
        // 13. GET ORIGINAL PRODUCT VARIANT
        // ============================================================

        var originalProductVariant =
            await _productVariantRepository.GetByIdAsync(
                request.ProductExchangeFrom.ProductVariantId);

        if (originalProductVariant == null)
            throw new NotFoundException(
                "Original product variant not found.");


        // ============================================================
        // 14. GET REPLACEMENT PRODUCT VARIANT
        // ============================================================

        var replacementProductVariant =
            await _productVariantRepository.GetByIdAsync(
                request.ProductExchangeTo.ProductVariantId);

        if (replacementProductVariant == null)
            throw new NotFoundException(
                "Replacement product variant not found.");


        // ============================================================
        // 15. CREATE PICKUP ADDRESS SNAPSHOT
        // ============================================================

        var pickupAddressSnapshot = new AfterSaleAddressSnapshot
        {
            LogisticAddressType = LogisticAddressType.Pickup,

            ReceiverName = pickupAddress.ReceiverName,
            PhoneNumber = pickupAddress.ReceiverPhone,

            CountryName = pickupAddress.Country.CountryName,
            StateProvince = pickupAddress.StateProvince,
            City = pickupAddress.City,
            PostalCode = pickupAddress.PostalCode,

            ProvinceName = pickupAddress.ProvinceName,
            WardName = pickupAddress.WardName,
            AddressDetail = pickupAddress.AddressDetail,

            Latitude = pickupAddress.Latitude,
            Longitude = pickupAddress.Longitude
        };


        // ============================================================
        // 16. CREATE DELIVERY ADDRESS SNAPSHOT
        // ============================================================

        var deliveryAddressSnapshot = new AfterSaleAddressSnapshot
        {
            LogisticAddressType = LogisticAddressType.Delivery,

            ReceiverName = deliveryAddress.ReceiverName,
            PhoneNumber = deliveryAddress.ReceiverPhone,

            CountryName = deliveryAddress.Country.CountryName,
            StateProvince = deliveryAddress.StateProvince,
            City = deliveryAddress.City,
            PostalCode = deliveryAddress.PostalCode,

            ProvinceName = deliveryAddress.ProvinceName,
            WardName = deliveryAddress.WardName,
            AddressDetail = deliveryAddress.AddressDetail,

            Latitude = deliveryAddress.Latitude,
            Longitude = deliveryAddress.Longitude
        };


        // ============================================================
        // 17. CREATE AFTER SALES
        // ============================================================

        var afterSales = new AfterSales
        {
            UserId = userId,

            OrderId = order.Id,

            AfterSaleType = AfterSaleType.Exchange,

            ExchangeReason = request.Reason,

            Note = request.Note,

            RequestedAt = DateTime.UtcNow,

            // Hạn mở yêu cầu của item tại thời điểm tạo (policy 7.2)
            RequestDeadlineSnapshot = orderItem.AfterSalesDeadline,

            // Enum mặc định (0) là Approved: phải đặt Pending, trước đây request được "duyệt" ngay khi tạo
            AfterSaleRequestStatus = AfterSaleRequestStatus.Pending,
            InspectionStatus = InspectionStatus.Pending,

            Item = new AfterSalesItem
            {
                OrderItemId = orderItem.Id,

                ProductVariantId =
                    request.ProductExchangeFrom.ProductVariantId,

                ReturnQuantity =
                    request.ProductExchangeFrom.Quantity
            },

            ExchangeItem = new AfterSalesExchangeItem
            {
                ProductVariantId =
                    request.ProductExchangeTo.ProductVariantId,

                Quantity =
                    request.ProductExchangeTo.Quantity
            },

            AfterSalePickUpAddressSnapshot =
                pickupAddressSnapshot,

            AfterSaleDeliveryAddressSnapshot =
                deliveryAddressSnapshot
        };


        // ============================================================
        // 18. SAVE
        // ============================================================

        await _afterSalesRepository.AddAsync(
            afterSales,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync();


        // ============================================================
        // 19. UPLOAD IMAGES
        // ============================================================

        if (request.ImageFiles is { Count: > 0 })
        {
            await _aftersaleImageService.UploadAfterSaleImagesAsync(
                afterSales.Id,
                request.ImageFiles,
                "Aftersale");
        }


        // ============================================================
        // 20. RETURN DETAIL DTO
        // ============================================================

        return new AfterSaleDetailDto
        {
            AfterSaleId = afterSales.Id,

            OrderId = afterSales.OrderId,

            AfterSaleType = afterSales.AfterSaleType,

            ReturnReason = afterSales.ReturnReason,

            ExchangeReason = afterSales.ExchangeReason,

            RequestedAt = afterSales.RequestedAt,

            InspectedAt = afterSales.InspectedAt,

            Note = afterSales.Note,

            AfterSaleItems =
                new AfterSaleItemDto
                {
                    OrderItemId = afterSales.Item.OrderItemId,

                    ProductVariantId =
                        afterSales.Item.ProductVariantId,

                    ReturnQuantity =
                        afterSales.Item.ReturnQuantity
                },


            AfterSaleExchangeItems =
                new AfterSaleExchangeItemDto
                {
                    ProductVariantId =
                        afterSales.ExchangeItem.ProductVariantId,

                    ExchangeQuantity =
                        afterSales.ExchangeItem.Quantity
                },


            PickUpAddress = new AfterSaleAddressSnapshotDto
            {
                ReceiverName =
                    pickupAddressSnapshot.ReceiverName,

                PhoneNumber =
                    pickupAddressSnapshot.PhoneNumber,

                CountryName =
                    pickupAddressSnapshot.CountryName,

                StateProvince =
                    pickupAddressSnapshot.StateProvince,

                City =
                    pickupAddressSnapshot.City,

                PostalCode =
                    pickupAddressSnapshot.PostalCode,

                ProvinceName =
                    pickupAddressSnapshot.ProvinceName,

                WardName =
                    pickupAddressSnapshot.WardName,

                AddressDetail =
                    pickupAddressSnapshot.AddressDetail,

                Latitude =
                    pickupAddressSnapshot.Latitude,

                Longitude =
                    pickupAddressSnapshot.Longitude
            },

            DeliveryAddress = new AfterSaleAddressSnapshotDto
            {
                ReceiverName =
                    deliveryAddressSnapshot.ReceiverName,

                PhoneNumber =
                    deliveryAddressSnapshot.PhoneNumber,

                CountryName =
                    deliveryAddressSnapshot.CountryName,

                StateProvince =
                    deliveryAddressSnapshot.StateProvince,

                City =
                    deliveryAddressSnapshot.City,

                PostalCode =
                    deliveryAddressSnapshot.PostalCode,

                ProvinceName =
                    deliveryAddressSnapshot.ProvinceName,

                WardName =
                    deliveryAddressSnapshot.WardName,

                AddressDetail =
                    deliveryAddressSnapshot.AddressDetail,

                Latitude =
                    deliveryAddressSnapshot.Latitude,

                Longitude =
                    deliveryAddressSnapshot.Longitude
            }
        };
    }

    // ============================================================
    // CANCEL RETURN / EXCHANGE REQUEST
    // Customer
    // ============================================================

    public async Task CancelAfterSalesRequestAsync(
     int afterSalesId,
     CancellationToken cancellationToken)
    {
        var afterSale = await _afterSalesRepository
            .GetByIdAsync(afterSalesId, cancellationToken);

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin yêu cầu.");

        var userId = _currentUserService.UserId;

        if (afterSale.UserId != userId)
            throw new BadRequestException(
                "Yêu cầu After-Sales này không phải của bạn.");

        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Pending)
            throw new BadRequestException(
                "Chỉ có thể hủy yêu cầu khi yêu cầu đang chờ admin xử lý.");

        afterSale.AfterSaleRequestStatus =
            AfterSaleRequestStatus.Cancelled;

        await SaveAndFinalizeOrderAsync(
            afterSale.OrderId,
            "Khách hủy yêu cầu after-sale");
    }

    // ============================================================
    // APPROVE RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    public async Task<AfterSaleDetailDto> ApproveAfterSalesRequestAsync(
      int afterSalesId,
      CancellationToken cancellationToken)
    {
        var afterSale = await _afterSalesRepository
            .GetByIdAsync(
                afterSalesId,
                cancellationToken);

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy yêu cầu After-Sales.");

        // Duyệt + snapshot hạn bàn giao hàng trả (AfterSales.ReturnHandoverDays tại lúc duyệt)
        AfterSaleDeadlineRules.Approve(
            afterSale,
            Now(),
            await _businessSettings.GetIntAsync(
                BusinessSettingKeys.AfterSalesReturnHandoverDays,
                cancellationToken));

        await _unitOfWork.SaveChangesAsync();

        return MapToAfterSaleDetailDto(afterSale);
    }

    // ============================================================
    // RETURN HANDOVER DEADLINE (Admin)
    // ============================================================

    public async Task<AfterSaleDetailDto> ExtendReturnHandoverAsync(
        int afterSalesId,
        int extraDays,
        string note,
        CancellationToken cancellationToken)
    {
        var afterSale = await GetAfterSaleOrThrowAsync(afterSalesId, cancellationToken);

        AfterSaleDeadlineRules.ExtendHandover(afterSale, Now(), extraDays, note);

        await _unitOfWork.SaveChangesAsync();

        return MapToAfterSaleDetailDto(afterSale);
    }

    // Tracking không cập nhật nhưng có bằng chứng khách đã bàn giao (biên nhận của carrier)
    public async Task<AfterSaleDetailDto> MarkReturnHandedOverAsync(
        int afterSalesId,
        DateTime handedOverAt,
        string note,
        CancellationToken cancellationToken)
    {
        var afterSale = await GetAfterSaleOrThrowAsync(afterSalesId, cancellationToken);

        if (!AfterSaleDeadlineRules.IsAwaitingReturn(afterSale))
            throw new BadRequestException("Yêu cầu không còn chờ hàng trả.");

        var at = handedOverAt.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(handedOverAt, DateTimeKind.Utc)
            : handedOverAt.ToUniversalTime();

        if (at > Now())
            throw new BadRequestException("Thời điểm bàn giao không được ở tương lai.");

        AfterSaleDeadlineRules.MarkHandedOver(afterSale, at);
        afterSale.ResolutionNote = note;

        await _unitOfWork.SaveChangesAsync();

        return MapToAfterSaleDetailDto(afterSale);
    }

    // Quá hạn bàn giao, admin đã xem xét: đóng request, item chốt theo hạn của nó (decision 8)
    public async Task<AfterSaleDetailDto> CloseNotReturnedAsync(
        int afterSalesId,
        string note,
        CancellationToken cancellationToken)
    {
        var afterSale = await GetAfterSaleOrThrowAsync(afterSalesId, cancellationToken);

        AfterSaleDeadlineRules.CloseNotReturned(afterSale, Now(), note);

        await SaveAndFinalizeOrderAsync(
            afterSale.OrderId,
            "Đóng yêu cầu after-sale do khách không gửi trả hàng");

        return MapToAfterSaleDetailDto(afterSale);
    }

    // Worker: đánh dấu request quá hạn bàn giao (không tự đóng)
    public async Task<int> FlagOverdueReturnHandoversAsync(CancellationToken cancellationToken)
    {
        var now = Now();
        var candidates = await _afterSalesRepository.GetAwaitingReturnPastHandoverAsync(now, 200, cancellationToken);

        var flagged = candidates.Count(x => AfterSaleDeadlineRules.FlagIfOverdue(x, now));

        if (flagged > 0)
            await _unitOfWork.SaveChangesAsync();

        return flagged;
    }

    private async Task<AfterSales> GetAfterSaleOrThrowAsync(int afterSalesId, CancellationToken cancellationToken) =>
        await _afterSalesRepository.GetByIdAsync(afterSalesId, cancellationToken)
        ?? throw new NotFoundException("Không tìm thấy yêu cầu After-Sales.");

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;

    // ============================================================
    // REJECT RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    public async Task<AfterSaleDetailDto> RejectAfterSalesRequestAsync(
    int afterSalesId,
    CancellationToken cancellationToken)
    {
        var afterSale = await _afterSalesRepository
            .GetByIdAsync(
                afterSalesId,
                cancellationToken);

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy yêu cầu After-Sales.");

        if (afterSale.AfterSaleRequestStatus !=
            AfterSaleRequestStatus.Pending)
        {
            throw new BadRequestException(
                "Yêu cầu hiện tại không ở trạng thái có thể bị từ chối.");
        }

        afterSale.AfterSaleRequestStatus =
            AfterSaleRequestStatus.Declined;

        await SaveAndFinalizeOrderAsync(
            afterSale.OrderId,
            "Admin từ chối yêu cầu after-sale");

        return MapToAfterSaleDetailDto(afterSale);
    }

    //api nút calculate pickup
    public async Task<LogisticReturnData> CalculatePickUpLogistics(int afterSalesId)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSalesId);
        if (afterSale == null) throw new NotFoundException("Không tìm thấy thông tin request");
        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved) throw new BadRequestException("request phải được approve trước khi tiến hành tính toán logistic.");
        //trả về model productSpecdto gì đó...
        //packagingService là packagingSpecService
        var productReturnSpec = await _packagingService.GetPackagingSpecByIdAndQuantityAsync(afterSale.Item.ProductVariantId, afterSale.Item.ReturnQuantity);

        var pickUpAddress = afterSale.AfterSalePickUpAddressSnapshot;
        var warehouseSelectionRequest = new WarehouseSelectionRequest
        {
            Lattitude = pickUpAddress.Latitude,
            Longtitude = pickUpAddress.Longitude
        };

        var warehouseDistances = await _warehouseService.FindNearestWarehousesAsync(warehouseSelectionRequest);

        var optedWarehouse = FindWarehouseSatisfiedForAfterSaleShipment(warehouseDistances, afterSale);
        afterSale.OptedWarehouseId = optedWarehouse.Id;
        //optedWarehouse sẽ có kiểu {int returnWarehouseId, List<int> exchangeWarehouseIds}
        var warehouse = await _warehouseRepository.GetByIdAsync(optedWarehouse.Id);
        var orderItemAvalable = new OrderItemAvailable
        {
            productVariantId = afterSale.Item.ProductVariantId,
            Quantity = afterSale.Item.ReturnQuantity,

        };
        var Estimatedparcels = await _parcelEstimationService.EstimateAsync([orderItemAvalable]);
        var parcels = Estimatedparcels.Select(x => new Parcel
        {
            ParcelWidth = x.ParcelWidth,
            ParcelLength = x.ParcelLength,
            ParcelWeight = x.ParcelWeight,
            ParcelHeight = x.ParcelHeight,

            ParcelEstimationStatus = x.EstimateStatus,
            Message = x.Message,

            // Chưa có thông tin thực tế khi mới estimate
            IsOverSized = x.Classification == ParcelClassification.Oversized,
            IsManuallyAdjusted = false,

            // Các thông tin cần được xác định ở bước tạo shipment
            OrderWarehouseShipmentId = 0,
            Status = ParcelStatus.PackingConfirmed,

            ParcelItems = x.EstimatedItems.Select(y => new ParcelItem
            {
                ProductVariantId = y.ProductVariantId,
                Quantity = y.Quantity
            }).ToList()
        }).ToList();

        var parcelSpecDtos = Estimatedparcels.Select(x => new ParcelSpecDto
        {
            TotalWeight = x.ParcelWeight,
            Length = x.ParcelLength,
            Width = x.ParcelWidth,
            Height = x.ParcelHeight
        }).ToList();
        var userAddress = await ToShippingAddressAsync(pickUpAddress);

        var optimizedRates = await _shippingAllocationService.GetAndRecalculateLatestShippingRates(userAddress, warehouse, parcelSpecDtos);
        var returnShipment = await CreateReturnShipment(afterSale, parcels);
        var afterSaleShipment = new AfterSaleShipment
        {
            AfterSale = afterSale,
            OrderWarehouseShipment = returnShipment
        };
        await _afterSaleShipmentRepository.AddAsync(afterSaleShipment);
        await _redisService.SetAsync(
         RedisKeys.logisticReturnShipmentData(afterSale.Id),
         optimizedRates,
         TimeSpan.FromMinutes(30));

        return new LogisticReturnData
        {
            Warehouse = warehouse,
            UserAddress = userAddress,
            AvailableRates = optimizedRates,
            Item = new ReturnItem
            {
                ProductVariantId = afterSale.Item.ProductVariantId,
                ReturnQuantity = afterSale.Item.ReturnQuantity
            }
        };
    }


    private async Task<OrderWarehouseShipment> CreateReturnShipment(
        AfterSales afterSale,
        List<Parcel> parcels)
    {
        if (afterSale.OptedWarehouseId == null)
            throw new NotFoundException("Chưa tìm thấy warehouse nhận hàng");

        // Sau khi kiểm tra null, lấy giá trị int thực tế
        int warehouseId = afterSale.OptedWarehouseId.Value;

        var orderWarehouse = await _orderWarehouseRepository
            .GetOrderWarehouseAsync(afterSale.OrderId, warehouseId);

        var returnShipment = new OrderWarehouseShipment
        {
            ShipmentNumber = (orderWarehouse?.Shipments.Count ?? 0) + 1,
            ShippingType = ShippingType.ReturnShipment,
            // Liên kết để tracking ghi nhận lúc khách bàn giao hàng trả (AfterSaleDeadlineRules)
            AftersaleId = afterSale.Id,
            Status = OrderWarehouseShipmentStatus.Returned,
            Parcels = parcels
        };

        if (orderWarehouse == null)
        {
            var newOrderWarehouse = new OrderWarehouse
            {
                OrderId = afterSale.OrderId,
                WarehouseId = warehouseId,
                ShipmentCount = 1,
                ParcelCount = parcels.Count,
                CreatedAt = DateTime.UtcNow,
                CompletedAt = null,
                Items = new List<OrderWarehouseItem>
            {
                new OrderWarehouseItem
                {
                    OrderItemId = afterSale.Item.OrderItemId,
                    ProductVariantId = afterSale.Item.ProductVariantId,
                    Quantity = afterSale.Item.ReturnQuantity
                }
            },
                Shipments = new List<OrderWarehouseShipment>
            {
                returnShipment
            }
            };

            await _orderWarehouseRepository.AddAsync(newOrderWarehouse);
        }
        else
        {
            orderWarehouse.Shipments.Add(returnShipment);
            orderWarehouse.ShipmentCount++;
            orderWarehouse.ParcelCount += parcels.Count;
        }

        await _unitOfWork.SaveChangesAsync();

        return returnShipment;
    }

    public async Task<AfterSaleManagementData> GetAfterSaleManagementDataAsync(int afterSaleId, CancellationToken token)
    {

        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (afterSale == null) throw new NotFoundException("Không tìm thấy aftersale.");
        var logisticReturnData = await GetLogisticReturnShipmentData(afterSaleId, token);
        var deliveryData = await GetDeliveryShipmentData(afterSaleId);

        return new AfterSaleManagementData
        {
            ReturnData = logisticReturnData,
            DeliveryData = deliveryData,
            Status = afterSale.InspectionStatus
        };

    }

    //approve/reject cho cả return và exchange, vì return/exchange đều có điều kiện cho phép return/exchange sau khi inspection
    //approve api
    public async Task<InspectionResultDto> ApproveInspection(
      int afterSaleId,
      string? note)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

        if (afterSale == null)
            throw new NotFoundException("Không tìm thấy afterSale");

        if (afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new BadRequestException("Inspection đã được xử lý trước đó.");

        afterSale.InspectionStatus = InspectionStatus.Approved;
        afterSale.InspectionReason = InspectionReason.None;
        afterSale.InspectedAt = DateTime.UtcNow;
        afterSale.InspectionNote = note;

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await _unitOfWork.SaveChangesAsync();

            // Return đạt kiểm định: item được tính là đã trả (giải phóng promotion khi trả hết);
            // đổi hàng: khách giữ quyền lợi promotion (decision 8)
            if (afterSale.AfterSaleType == AfterSaleType.Return)
            {
                await _orderItemLifecycleService.RecordReturnAsync(
                    afterSale.OrderId,
                    afterSale.Item.OrderItemId,
                    afterSale.Item.ReturnQuantity,
                    "Trả hàng đạt kiểm định");

                // Nghĩa vụ hoàn tiền theo giá thực trả (policy 6), cùng transaction với kiểm định
                await AddReturnRefundObligationAsync(afterSale);
            }
            else
            {
                await _orderItemLifecycleService.OnAfterSaleChangedAsync(
                    afterSale.OrderId,
                    "Đổi hàng đạt kiểm định");
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return new InspectionResultDto
        {
            Status = afterSale.InspectionStatus,
            Reason = afterSale.InspectionReason,
            Note = afterSale.InspectionNote,
            InspectedAt = afterSale.InspectedAt
        };
    }


    //reject api
    public async Task<InspectionResultDto> RejectInspection(
    int afterSaleId,
    string? note,
    InspectionReason reason)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

        if (afterSale == null)
            throw new NotFoundException("Không tìm thấy afterSale");

        if (afterSale.OptedWarehouseId == null)
            throw new BadRequestException("AfterSale chưa có warehouse nhận hàng.");

        var orderWarehouse = await _orderWarehouseRepository.GetOrderWarehouseAsync(afterSale.OrderId, afterSale.OptedWarehouseId.Value);
        if (orderWarehouse == null) throw new NotFoundException("Không tìm thấy orderWarehouse.");

        if (afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new BadRequestException("Inspection đã được xử lý trước đó.");

        if (!InspectionValidator.IsRejectedReason(reason))
            throw new BadRequestException(
                "Lý do từ chối inspection không hợp lệ.");

        afterSale.InspectionStatus = InspectionStatus.Rejected;
        afterSale.InspectionReason = reason;
        afterSale.InspectedAt = DateTime.UtcNow;
        afterSale.InspectionNote = note;


        var deliveryBackShipment = new OrderWarehouseShipment
        {
            OrderWarehouseId = orderWarehouse.Id,
            ShipmentNumber = orderWarehouse.Shipments.Count() + 1,
            ShippingType = ShippingType.DeliveryShipment,
            LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
            CreatedAt = DateTime.UtcNow,
        };
        await _orderWarehouseShipmentRepository.AddAsync(deliveryBackShipment);

        await SaveAndFinalizeOrderAsync(
            afterSale.OrderId,
            "After-sale không đạt kiểm định");

        return new InspectionResultDto
        {
            Status = afterSale.InspectionStatus,
            Reason = afterSale.InspectionReason,
            Note = afterSale.InspectionNote,
            InspectedAt = afterSale.InspectedAt
        };
    }

    //inspection reject: yêu cầu user thanh toán ship để nhận lại hàng
    // Inspection Reject:
    // User phải thanh toán phí vận chuyển để nhận hàng về
    public async Task<ShipmentPaymentData> ShipmentPaymentInfoForUser(
        int aftersaleId)
    {
        var aftersale =
            await _afterSalesRepository.GetByIdAsync(aftersaleId);

        if (aftersale == null)
            throw new NotFoundException(
                "Khong tim thay thong tin afterSale");

        if (aftersale.InspectionStatus != InspectionStatus.Rejected)
            throw new BadRequestException(
                "Inspection phải reject mới bắt user trả tiền ship");

        // Shipment chiều về: Warehouse -> Customer
        var shipment =
            await _afterSaleShipmentRepository
                .GetDeliveryShipmentsByAfterSaleIdAsync(aftersaleId);

        if (shipment == null)
            throw new NotFoundException(
                "Khong tim thay shipment de gui hang ve cho customer");

        var cacheKey =
            RedisKeys.logisticDeliveryShipmentDataForUser(aftersaleId);

        var shipmentPaymentCache =
            await _redisService.GetAsync<ShippingRateResponse>(cacheKey);

        // Có cache -> không cần Get Rates lại
        if (shipmentPaymentCache != null)
        {
            return new ShipmentPaymentData
            {
                ShipmentReturnRate = aftersale.ReturnShipmentRate,
                DeliveryRates = shipmentPaymentCache.Rates
            };
        }

        // ==========================================
        // BUILD PARCEL SPECS
        // ==========================================

       var parcelSpecDtos = shipment
    .SelectMany(x => x.OrderWarehouseShipment.Parcels)
    .Select(x => new ParcelSpecDto
    {
        TotalWeight = x.ParcelWeight,
        Height = x.ParcelHeight,
        Width = x.ParcelWidth,
        Length = x.ParcelLength
    })
    .ToList();

        // ==========================================
        // DELIVERY ADDRESS
        // Warehouse -> Customer
        // ==========================================

        var userAddress =
            await ToShippingAddressAsync(
                aftersale.AfterSaleDeliveryAddressSnapshot);

        // ==========================================
        // GET LATEST RATES
        // ==========================================

        var shippingRateResponse =
            await _shippingAllocationService
                .GetAndRecalculateLatestShippingRates(
                    userAddress,
                    aftersale.Warehouse,
                    parcelSpecDtos);

        if (shippingRateResponse == null ||
            shippingRateResponse.Rates == null ||
            shippingRateResponse.Rates.Count == 0)
        {
            throw new BadRequestException(
                "Khong tim thay phuong thuc van chuyen phu hop");
        }

        // ==========================================
        // CACHE RATES
        // ==========================================

        await _redisService.SetAsync(
            cacheKey,
            shippingRateResponse,
            TimeSpan.FromMinutes(30));

        // ==========================================
        // RESPONSE
        // ==========================================

        return new ShipmentPaymentData
        {
            // Chiều đi:
            // Customer -> Warehouse
            ShipmentReturnRate = aftersale.ReturnShipmentRate,

            // Chiều về:
            // Warehouse -> Customer
            DeliveryRates = shippingRateResponse.Rates
        };
    }

    //thanh toán phí ship 2 chiều để nhận lại hàng(inspection reject)
    public async Task PayForBothShipment(string rateId)
    {
        //user ấn nút pay thì sẽ pay toàn bộ tiền
        //user pay thành công -> cập nhật afterSale pay nhận lại hàng thàng công
        //-> admin kho thấy và kiểm tra lại hàng rồi đưa carrier trả về chủ cũ.
        // nếu ko pay thì afterSale status là unclaimed
    }

    //refund, sau khi inspection approve cho return request (api)
    public async Task RefundToUser(int afterSaleId)
    {
        var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (aftersale == null) throw new NotFoundException("Khong tim thay thong tin afterSale");
        if (aftersale.InspectionStatus != InspectionStatus.Approved) throw new BadRequestException("trạng thái inspect ko được chấp thuận nên ko đc refund");
        if (aftersale.AfterSaleType != AfterSaleType.Return) throw new BadRequestException("cần phải là return request để có thể refund. nếu là exchange request, thì phải process theo exchange");

        // Ghi nghĩa vụ hoàn (idempotent theo after-sale) cho return đã kiểm định trước khi có ledger;
        // tiền thực sự đi qua api/admin/payment-refunds (approve → complete)
        await AddReturnRefundObligationAsync(aftersale);
        await _unitOfWork.SaveChangesAsync();
    }

    private async Task AddReturnRefundObligationAsync(AfterSales afterSale)
    {
        var orderItem =
            await _orderItemRepository.GetByIdAsync(afterSale.Item.OrderItemId)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm của yêu cầu trả hàng.");

        await _paymentRefundService.AddAfterSaleReturnAsync(
            afterSale.Id,
            orderItem,
            afterSale.Item.ReturnQuantity);
    }

    // xử lý gap giữa các price
    public async Task ProcessPriceGap(int afterSaleId)
    {
        var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (aftersale == null) throw new NotFoundException("Khong tim thay thong tin afterSale");
        if (aftersale.InspectionStatus != InspectionStatus.Approved) throw new BadRequestException("trạng thái inspect ko được chấp thuận nên ko đc tiến hành exchange");
        if (aftersale.AfterSaleType != AfterSaleType.Exchange) throw new BadRequestException("cần phải là Exchange request để có thể tiến hành");
        var returnItem = aftersale.Item;
        var exchangeItem = aftersale.ExchangeItem;
        var priceGap = (returnItem.ProductVariants.Price * returnItem.ReturnQuantity) - (exchangeItem.ProductVariant.Price * exchangeItem.Quantity);
        // Các lệnh comment cũ làm "if (priceGap > 0) ;" thành thân của
        // "if (priceGap < 0)" nên nhánh bằng giá không bao giờ chạy
        if (priceGap < 0)
        {
            // TODO: requestMorePayment(aftersale) - chưa có luồng thu thêm tiền
        }
        else if (priceGap > 0)
        {
            // TODO: requestRefundGap(aftersale) - chưa có luồng hoàn chênh lệch
        }
        else
        {
            aftersale.IsPriceGapProcessed = true;
        }
    }

    //xử lý exchange, tạo shipment ở các warehouse, bên đó nhận và mở trang quản lý shipment ra và getrate/buy label/add 2 bảng provider 
   public async Task<LogisticDeliveryData> ProcessedExchange(
    int afterSaleId,
    CancellationToken token)
{
    token.ThrowIfCancellationRequested();

    // 1. Kiểm tra AfterSale
    var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

    if (aftersale == null)
        throw new NotFoundException("Không tìm thấy thông tin AfterSale.");

    if (aftersale.InspectionStatus != InspectionStatus.Approved)
        throw new BadRequestException(
            "Yêu cầu đổi hàng chưa được duyệt kiểm tra.");

    if (aftersale.AfterSaleType != AfterSaleType.Exchange)
        throw new BadRequestException(
            "Yêu cầu AfterSale không phải yêu cầu đổi hàng.");

    if (!aftersale.IsPriceGapProcessed)
        throw new BadRequestException(
            "Chưa xử lý chênh lệch giá cho yêu cầu đổi hàng.");

    if (aftersale.ExchangeItem == null)
        throw new BadRequestException(
            "Không tìm thấy sản phẩm đổi hàng.");

    if (aftersale.AfterSaleDeliveryAddressSnapshot == null)
        throw new BadRequestException(
            "Không tìm thấy địa chỉ giao hàng đổi hàng.");

    // 2. Chuẩn bị dữ liệu phân bổ kho
    var orderItem = new OrderItemDto
    {
        ProductVariantId = aftersale.ExchangeItem.ProductVariantId,
        Quantity = aftersale.ExchangeItem.Quantity
    };

    var deliveryAddress = await ToShippingAddressAsync(
        aftersale.AfterSaleDeliveryAddressSnapshot);

    // 3. Phân bổ kho
    var allocationResults =
        await _shippingAllocationService.AllocatingWarehouses(
            [orderItem],
            deliveryAddress);

    token.ThrowIfCancellationRequested();

    if (allocationResults == null || allocationResults.Count == 0)
        throw new NotFoundException(
            "Không tìm được phương án phân bổ kho cho sản phẩm đổi hàng.");

    var selectedSolution = allocationResults.FirstOrDefault();

    if (selectedSolution == null || selectedSolution.Count == 0)
        throw new NotFoundException(
            "Phương án phân bổ kho không có dữ liệu.");

    // 4. Lấy danh sách Warehouse ID
    var warehouseIds = selectedSolution
        .SelectMany(x => x.FulfillmentParcels)
        .Select(x => x.Warehouse.WarehouseID)
        .Distinct()
        .ToList();

    if (warehouseIds.Count == 0)
        throw new NotFoundException(
            "Không tìm thấy kho phù hợp cho sản phẩm đổi hàng.");

    // 5. Lấy OrderWarehouse hiện có
    var existingOrderWarehouses =
        await _orderWarehouseRepository.GetByOrderIdAndWarehouseIds(
            aftersale.OrderId,
            warehouseIds);

    var orderWarehouseMap = existingOrderWarehouses
        .ToDictionary(x => x.WarehouseId);

    var now = DateTime.UtcNow;

    // Lưu các shipment vừa tạo để dựng response sau khi SaveChanges.
    var createdShipments = new List<(
        int WarehouseId,
        string WarehouseName,
        OrderWarehouseShipment Shipment)>();

    // 6. Tạo shipment và parcel
    foreach (var fulfillmentShipment in selectedSolution)
    {
        token.ThrowIfCancellationRequested();

        var parcelsByWarehouse = fulfillmentShipment.FulfillmentParcels
            .GroupBy(x => x.Warehouse.WarehouseID);

        foreach (var warehouseGroup in parcelsByWarehouse)
        {
            var warehouseId = warehouseGroup.Key;
            var warehouseInfo = warehouseGroup.First().Warehouse;

            // 6.1. Lấy hoặc tạo OrderWarehouse
            if (!orderWarehouseMap.TryGetValue(
                    warehouseId,
                    out var orderWarehouse))
            {
                orderWarehouse = new OrderWarehouse
                {
                    OrderId = aftersale.OrderId,
                    WarehouseId = warehouseId,
                    Status = OrderWarehouseStatus.Exchange,
                    TotalQuantity = 0,
                    CheckoutShippingCost = 0,
                    ActualShippingCost = 0,
                    ShipmentCount = 0,
                    ParcelCount = 0,
                    CreatedAt = now,
                    Items = new List<OrderWarehouseItem>(),
                    Shipments = new List<OrderWarehouseShipment>()
                };

                await _orderWarehouseRepository.AddAsync(orderWarehouse);

                orderWarehouseMap.Add(warehouseId, orderWarehouse);
            }

            orderWarehouse.Shipments ??=
                new List<OrderWarehouseShipment>();

            // 6.2. Tạo shipment
            var shipment = new OrderWarehouseShipment
            {
                OrderWarehouse = orderWarehouse,
                ShipmentNumber = orderWarehouse.ShipmentCount + 1,
                ShippingType = ShippingType.DeliveryShipment,
                AftersaleId = aftersale.Id,
                CreatedAt = now,
                IsManuallyAdjusted = false,

                // Thay bằng trạng thái khởi tạo đúng trong enum của bạn.
                LabelPurchaseStatus = LabelPurchaseStatus.Failed,

                // Thay bằng trạng thái khởi tạo đúng trong enum của bạn.
                ShipmentPackingStatus = default,

                Parcels = new List<Parcel>()
            };

            // 6.3. Tạo parcel và parcel item
            foreach (var fulfillmentParcel in warehouseGroup)
            {
                foreach (var parcelFulfillment in fulfillmentParcel.Parcels)
                {
                    var parcelSpec = parcelFulfillment.ParcelSpecDto;

                    var parcel = new Parcel
                    {
                        OrderWarehouseShipment = shipment,
                        ParcelWidth = parcelSpec.Width,
                        ParcelLength = parcelSpec.Length,
                        ParcelHeight = parcelSpec.Height,
                        ParcelWeight = parcelSpec.TotalWeight,

                        IsOverSized =
                            parcelFulfillment.Classification ==
                            ParcelClassification.Oversized,

                        IsManuallyAdjusted = false,
                        ParcelItems = new List<ParcelItem>()
                    };

                    foreach (var fulfillmentItem in parcelFulfillment.Items)
                    {
                        parcel.ParcelItems.Add(new ParcelItem
                        {
                            ProductVariantId =
                                fulfillmentItem.ProductVariantId,
                            Quantity = fulfillmentItem.Quantity
                        });
                    }

                    shipment.Parcels.Add(parcel);
                }
            }

            // 6.4. Gắn shipment vào OrderWarehouse
            orderWarehouse.Shipments.Add(shipment);

            orderWarehouse.ShipmentCount++;
            orderWarehouse.ParcelCount += shipment.Parcels.Count;

            createdShipments.Add((
                warehouseId,
                warehouseInfo.WarehouseName,
                shipment));
        }
    }

    // 7. Lưu database để các entity có ID
    token.ThrowIfCancellationRequested();

    await _unitOfWork.SaveChangesAsync();

    // 8. Dựng response theo model LogisticDeliveryData mới
    var responseWarehouses = createdShipments
        .GroupBy(x => new
        {
            x.WarehouseId,
            x.WarehouseName
        })
        .Select(warehouseGroup => new DeliveryWarehouseDto
        {
            WarehouseId = warehouseGroup.Key.WarehouseId,
            WarehouseName = warehouseGroup.Key.WarehouseName,

            Shipments = warehouseGroup
                .Select(x => x.Shipment)
                .Select(shipment => new DeliveryShipmentDto
                {
                    ShipmentId = shipment.Id,
                    ShipmentNumber = shipment.ShipmentNumber,

                    LabelPurchaseStatus = shipment.LabelPurchaseStatus,
                    ShipmentPackingStatus = shipment.ShipmentPackingStatus,

                    LabelUrl = shipment.LabelUrl,
                    TrackingCode = shipment.TrackingCode,
                    Carrier = shipment.Carrier,
                    Service = shipment.Service,
                    LabelPurchasedAt = shipment.LabelPurchasedAt,

                    // Chưa gán AvailableRates/PurchasedRate vì
                    // chúng cần được lấy từ cache hoặc dữ liệu rate đã lưu.
                    AvailableRates = null,
                    PurchasedRate = null,

                    Parcels = shipment.Parcels
                        .Select(parcel => new DeliveryParcelInfo
                        {
                            ParcelId = parcel.Id,
                            Weight = parcel.ParcelWeight,
                            Width = parcel.ParcelWidth,
                            Length = parcel.ParcelLength,
                            Height = parcel.ParcelHeight,

                            Items = parcel.ParcelItems
                                .Select(item => new DeliveryParcelItemInfo
                                {
                                    ProductVariantId = item.ProductVariantId,
                                    Quantity = item.Quantity
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .ToList()
        })
        .ToList();

    return new LogisticDeliveryData
    {
        Warehouses = responseWarehouses,
        UserAddress = deliveryAddress
    };
}

    public async Task<LogisticReturnData> GetLogisticReturnShipmentData(int afterSaleId, CancellationToken token)
    {
        var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (aftersale == null) throw new NotFoundException("Khong tim thay thong tin afterSale");
        
        var availableRates = await _redisService
    .GetAsync<ShippingRateResponse>(
        RedisKeys.logisticReturnShipmentData(afterSaleId));

        // Hàng trả được lấy từ địa chỉ pickup khách khai (trước đây map nhầm từ entity User)
        var userAddress = await ToShippingAddressAsync(aftersale.AfterSalePickUpAddressSnapshot);
        var orderWarehouseShipment = await _afterSaleShipmentRepository.GetByAfterSaleIdAsync(afterSaleId);
        // tạo model chứa boughtRate và các thông tin của nó
        return new LogisticReturnData
        {
            Warehouse = aftersale.Warehouse,
            UserAddress = userAddress,
            AvailableRates = availableRates,
            //thêm thông tin boughtRate ...
            Item = _mapper.Map<ReturnItem>(aftersale.Item)
        };

    }

public async Task<LogisticDeliveryData> GetDeliveryShipmentData(
    int afterSaleId)
{
    var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

    if (aftersale == null)
        throw new NotFoundException("Không tìm thấy AfterSale.");

    var shipments = await _orderWarehouseShipmentRepository
        .GetDeliveryShipmentsByAfterSaleIdAsync(afterSaleId);

    var warehouses = shipments
        .GroupBy(x => new
        {
            x.OrderWarehouse.WarehouseId,
            x.OrderWarehouse.Warehouse.WarehouseName
        })
        .Select(group => new DeliveryWarehouseDto
        {
            WarehouseId = group.Key.WarehouseId,
            WarehouseName = group.Key.WarehouseName,

            Shipments = group.Select(shipment =>
                new DeliveryShipmentDto
                {
                    ShipmentId = shipment.Id,
                    ShipmentNumber = shipment.ShipmentNumber,

                    LabelPurchaseStatus = shipment.LabelPurchaseStatus,
                    ShipmentPackingStatus = shipment.ShipmentPackingStatus,

                    Carrier = shipment.Carrier,
                    Service = shipment.Service,
                    TrackingCode = shipment.TrackingCode,
                    LabelUrl = shipment.LabelUrl,
                    LabelPurchasedAt = shipment.LabelPurchasedAt,

                    // Bổ sung nếu bạn có lưu rate đã mua trong database.
                    // PurchasedRate = ...

                    Parcels = shipment.Parcels
                        .Select(parcel => new DeliveryParcelInfo
                        {
                            ParcelId = parcel.Id,
                            Weight = parcel.ParcelWeight,
                            Width = parcel.ParcelWidth,
                            Length = parcel.ParcelLength,
                            Height = parcel.ParcelHeight,

                            Items = parcel.ParcelItems
                                .Select(item => new DeliveryParcelItemInfo
                                {
                                    ProductVariantId = item.ProductVariantId,
                                    Quantity = item.Quantity
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .ToList()
        })
        .ToList();

    var deliveryUserAddress =
        await ToShippingAddressAsync(
            aftersale.AfterSaleDeliveryAddressSnapshot);

    return new LogisticDeliveryData
    {
        Warehouses = warehouses,

        UserAddress = deliveryUserAddress,

       
    };
}
    //buy label

    public async Task<LogisticReturnData> BuyLabelForReturnShipment(
        int afterSaleId,
        string rateId,
        CancellationToken token)
    {
        // =========================================================
        // 1. Get AfterSale
        // =========================================================

        var afterSale = await _afterSalesRepository
            .GetByIdAsync(afterSaleId, token);


        if (afterSale == null)
            throw new NotFoundException(
                $"AfterSale with id {afterSaleId} not found.");

        if (!afterSale.OptedWarehouseId.HasValue)
            throw new InvalidOperationException(
                "Return shipment does not have an opted warehouse.");

        // =========================================================
        // 2. Get Return Shipment
        // =========================================================

        var returnShipment = await _orderWarehouseShipmentRepository
            .GetReturnShipmentByAfterSaleAsync(
                afterSaleId,
                afterSale.OptedWarehouseId.Value);

        if (returnShipment == null)
            throw new NotFoundException(
                "Return shipment not found.");

        if (returnShipment.ShippingType != ShippingType.ReturnShipment)
            throw new InvalidOperationException(
                "The shipment is not a return shipment.");

        if (returnShipment.Parcels == null ||
            returnShipment.Parcels.Count == 0)
        {
            throw new InvalidOperationException(
                "Return shipment does not contain any parcels.");
        }

        // =========================================================
        // 3. Get cached rate response
        // =========================================================

        var rateResponse = await _redisService.GetAsync<ShippingRateResponse>(
            RedisKeys.logisticReturnShipmentData(afterSaleId));

        if (rateResponse == null)
            throw new InvalidOperationException(
                "Shipping rate data has expired or does not exist. " +
                "Please calculate shipping rates again.");

        // =========================================================
        // 4. Find selected aggregate rate
        // =========================================================

        var selectedRate = rateResponse.Rates
            .FirstOrDefault(x => x.RateId == rateId);

        if (selectedRate == null)
            throw new InvalidOperationException(
                $"Shipping rate '{rateId}' was not found.");
        afterSale.ReturnShipmentRate = selectedRate.Rate;
        // =========================================================
        // 5. Validate rate shipment mappings
        // =========================================================

        if (rateResponse.Shipments == null ||
            rateResponse.Shipments.Count == 0)
        {
            throw new InvalidOperationException(
                "Shipping rate response does not contain shipment mappings.");
        }

        if (rateResponse.Shipments.Count != returnShipment.Parcels.Count)
        {
            throw new InvalidOperationException(
                "The number of shipping provider shipments does not match " +
                "the number of return parcels.");
        }

        foreach (var rateShipment in rateResponse.Shipments)
        {
            var parcel = returnShipment.Parcels
                .FirstOrDefault(x => x.Id == rateShipment.ParcelId);

            if (parcel == null)
            {
                throw new InvalidOperationException(
                    $"Parcel '{rateShipment.ParcelId}' from rate response " +
                    "does not belong to this return shipment.");
            }

            if (string.IsNullOrWhiteSpace(rateShipment.ShipmentId))
            {
                throw new InvalidOperationException(
                    $"External shipment ID is missing for parcel " +
                    $"'{rateShipment.ParcelId}'.");
            }
        }

        // =========================================================
        // 6. Build BuyLabelRequest
        // =========================================================

        var buyLabelRequest = new BuyLabelRequest
        {
            OrderWarehouseShipmentId = returnShipment.Id,

            // Important:
            // This is the EasyPost Order ID when this is multiparcel.
            ExternalOrderId = rateResponse.ExternalOrderId,

            Parcels = rateResponse.Shipments
                .Select(rateShipment =>
                {
                    var parcel = returnShipment.Parcels
                        .First(x => x.Id == rateShipment.ParcelId);

                    return new ParcelBuyLabelRequest
                    {
                        ParcelId = parcel.Id,

                        // EasyPost Shipment ID
                        ExternalShipmentId = rateShipment.ShipmentId,

                        // For multiparcel this may represent the selected
                        // aggregate rate, but the provider should NOT use
                        // this as an individual Shipment.Buy rate.
                        ExternalRateId = rateId,

                        RequestBody = new LabelBuyRequestBody
                        {
                            Carrier = selectedRate.Carrier,
                            Service = selectedRate.Service
                        }
                    };
                })
                .ToList()
        };

        // =========================================================
        // 7. Buy Label ONCE
        // =========================================================

        var labelResult = await _shippingCalculation.BuyLabelAsync(
            buyLabelRequest,
            "Easypost",
            token);

        if (labelResult == null)
            throw new InvalidOperationException(
                "Shipping provider returned an empty Buy Label result.");

        if (labelResult.ExternalShipments == null ||
            labelResult.ExternalShipments.Count == 0)
        {
            throw new InvalidOperationException(
                "Shipping provider did not return any purchased shipments.");
        }

        // =========================================================
        // 8. Validate returned shipments
        // =========================================================

        if (labelResult.ExternalShipments.Count !=
            returnShipment.Parcels.Count)
        {
            throw new InvalidOperationException(
                "The number of purchased shipments returned by the provider " +
                "does not match the number of return parcels.");
        }

        foreach (var externalShipment in labelResult.ExternalShipments)
        {
            if (string.IsNullOrWhiteSpace(
                    externalShipment.ExternalShipmentId))
            {
                throw new InvalidOperationException(
                    "Provider returned a shipment without an external shipment ID.");
            }

            var rateShipment = rateResponse.Shipments
                .FirstOrDefault(x =>
                    x.ShipmentId ==
                    externalShipment.ExternalShipmentId);

            if (rateShipment == null)
            {
                throw new InvalidOperationException(
                    $"Purchased external shipment " +
                    $"'{externalShipment.ExternalShipmentId}' " +
                    "was not found in the original rate response.");
            }

            var parcel = returnShipment.Parcels
                .FirstOrDefault(x => x.Id == rateShipment.ParcelId);

            if (parcel == null)
            {
                throw new InvalidOperationException(
                    $"Could not map external shipment " +
                    $"'{externalShipment.ExternalShipmentId}' " +
                    "to a return parcel.");
            }
        }

        // =========================================================
        // 9. CREATE OrderWarehouseShipmentProvider
        // =========================================================
        // At this point Buy Label has succeeded.
        //
        // Therefore we create the provider record for the first time.
        // No need to search for an existing provider record.

        var shipmentProvider = new OrderWarehouseShipmentProvider
        {
            OrderWarehouseShipment = returnShipment,

            Provider = "EasyPost",

            ExternalOrderId =
                buyLabelRequest.ExternalOrderId
                ?? rateResponse.ExternalOrderId
        };

        await _orderWarehouseShipmentProviderRepository
            .AddAsync(shipmentProvider);

        // =========================================================
        // 10. CREATE OrderWarehouseShipmentParcelProvider
        // =========================================================

        foreach (var externalShipment in labelResult.ExternalShipments)
        {
            // Find the original mapping between
            // ExternalShipmentId -> ParcelId
            var rateShipment = rateResponse.Shipments
                .First(x =>
                    x.ShipmentId ==
                    externalShipment.ExternalShipmentId);

            var parcel = returnShipment.Parcels
                .First(x =>
                    x.Id == rateShipment.ParcelId);

            var parcelProvider = new OrderWarehouseShipmentParcelProvider
            {
                OrderWarehouseShipmentProvider = shipmentProvider,

                Parcel = parcel,

                ExternalShipmentId =
                    externalShipment.ExternalShipmentId,

                // This is the actual rate ID returned by provider
                // after buying the label, if available.
                ExternalRateId =
                    externalShipment.ExternalRateId,

                ActualRate =
                    externalShipment.Rate,

                Currency =
                    externalShipment.Currency,

                Carrier =
                    externalShipment.Carrier,

                Service =
                    externalShipment.Service,

                TrackingNumber =
                    externalShipment.TrackingCode,

                TrackingUrl =
                    externalShipment.TrackingUrl,

                LabelUrl =
                    externalShipment.LabelUrl
            };

            await _orderWarehouseShipmentParcelProviderRepository
                .AddAsync(parcelProvider);

            // This parcel has successfully purchased a label.
            parcel.Status = ParcelStatus.LabelPurchased;
        }

        // =========================================================
        // 11. Update aggregate Return Shipment
        // =========================================================

        returnShipment.SelectedShippingMethod =
            selectedRate.Method;

        returnShipment.SelectedCarrier =
            selectedRate.Carrier;

        returnShipment.FulfillmentShippingMethodName =
            selectedRate.Service;

        returnShipment.ActualShippingRate =
            labelResult.ExternalShipments
                .Sum(x => x.Rate);

        returnShipment.ActualDeliveryDays =
            selectedRate.DeliveryDays;

        returnShipment.ActualDeliveryDateGuaranteed =
            selectedRate.DeliveryDateGuaranteed;

        returnShipment.RateSelectedAt =
            DateTime.UtcNow;

        returnShipment.LabelPurchasedAt =
            DateTime.UtcNow;

        returnShipment.LabelPurchaseStatus =
            LabelPurchaseStatus.Purchased;

        returnShipment.Status =
            OrderWarehouseShipmentStatus.LabelPurchased;

        returnShipment.UpdatedAt =
            DateTime.UtcNow;

        // =========================================================
        // 12. Save DB
        // =========================================================

        await _unitOfWork.SaveChangesAsync();

        // =========================================================
        // 13. Delete temporary Redis rate data
        // =========================================================

        await _redisService.DeleteAsync(
            RedisKeys.logisticReturnShipmentData(afterSaleId));

        // =========================================================
        // 14. Return fresh logistic data
        // =========================================================

        return await GetLogisticReturnShipmentData(
            afterSaleId,
            token);
    }

    private async Task<WarehouseDistance> FindWarehouseSatisfiedForAfterSaleShipment(List<WarehouseDistance> warehouseDistances, AfterSales afterSale)
    {
        if (afterSale.AfterSaleType == AfterSaleType.Return)
        {
            return warehouseDistances[0];
        }

        foreach (var warehouseDistance in warehouseDistances)
        {
            var productExchange = new ProductExchangeTo
            {
                ProductVariantId = afterSale.ExchangeItem.ProductVariantId,
                Quantity = afterSale.ExchangeItem.Quantity,
            };

            var stock = await _stockRepository.GetStockAsync(productExchange.ProductVariantId, warehouseDistance.WarehouseId);
            if (stock.Available < productExchange.Quantity) continue;
            return warehouseDistance;
        }
        //warehouse allocation
        return warehouseDistances[0];
    }

    private AfterSaleDetailDto MapToAfterSaleDetailDto(
        AfterSales afterSale)
    {
        return new AfterSaleDetailDto
        {
            AfterSaleId = afterSale.Id,

            OrderId = afterSale.OrderId,

            AfterSaleType = afterSale.AfterSaleType,

            ReturnReason = afterSale.ReturnReason,

            ExchangeReason = afterSale.ExchangeReason,

            RequestedAt = afterSale.RequestedAt,

            InspectedAt = afterSale.InspectedAt,

            Note = afterSale.Note,

            AfterSaleItems =
                    new AfterSaleItemDto
                    {
                        OrderItemId =
                            afterSale.Item.OrderItemId,

                        ProductVariantId =
                            afterSale.Item.ProductVariantId,

                        ReturnQuantity =
                            afterSale.Item.ReturnQuantity
                    },



            AfterSaleExchangeItems =
                afterSale.ExchangeItem == null ? null! :
                        new AfterSaleExchangeItemDto
                        {
                            ProductVariantId =
                                afterSale.ExchangeItem.ProductVariantId,

                            ExchangeQuantity =
                                afterSale.ExchangeItem.Quantity
                        },



            PickUpAddress =
                new AfterSaleAddressSnapshotDto
                {
                    ReceiverName =
                            afterSale.AfterSalePickUpAddressSnapshot.ReceiverName,

                    PhoneNumber =
                            afterSale.AfterSalePickUpAddressSnapshot.PhoneNumber,

                    CountryName =
                            afterSale.AfterSalePickUpAddressSnapshot.CountryName,

                    StateProvince =
                            afterSale.AfterSalePickUpAddressSnapshot.StateProvince,

                    City =
                            afterSale.AfterSalePickUpAddressSnapshot.City,

                    PostalCode =
                            afterSale.AfterSalePickUpAddressSnapshot.PostalCode,

                    ProvinceName =
                            afterSale.AfterSalePickUpAddressSnapshot.ProvinceName,

                    WardName =
                            afterSale.AfterSalePickUpAddressSnapshot.WardName,

                    AddressDetail =
                            afterSale.AfterSalePickUpAddressSnapshot.AddressDetail,

                    Latitude =
                            afterSale.AfterSalePickUpAddressSnapshot.Latitude,

                    Longitude =
                            afterSale.AfterSalePickUpAddressSnapshot.Longitude
                },


            DeliveryAddress =
                afterSale.AfterSaleDeliveryAddressSnapshot == null ? null! :
                new AfterSaleAddressSnapshotDto
                {
                    ReceiverName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.ReceiverName,

                    PhoneNumber =
                            afterSale.AfterSaleDeliveryAddressSnapshot.PhoneNumber,

                    CountryName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.CountryName,

                    StateProvince =
                            afterSale.AfterSaleDeliveryAddressSnapshot.StateProvince,

                    City =
                            afterSale.AfterSaleDeliveryAddressSnapshot.City,

                    PostalCode =
                            afterSale.AfterSaleDeliveryAddressSnapshot.PostalCode,

                    ProvinceName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.ProvinceName,

                    WardName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.WardName,

                    AddressDetail =
                            afterSale.AfterSaleDeliveryAddressSnapshot.AddressDetail,

                    Latitude =
                            afterSale.AfterSaleDeliveryAddressSnapshot.Latitude,

                    Longitude =
                            afterSale.AfterSaleDeliveryAddressSnapshot.Longitude
                }

        };
    }

    // Lưu thay đổi after-sale rồi chốt vòng đời item/promotion của order trong cùng transaction
    // (phải lưu trước: việc chốt đọc trạng thái after-sale từ DB)
    private async Task SaveAndFinalizeOrderAsync(int orderId, string reason)
    {
        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await _unitOfWork.SaveChangesAsync();
            await _orderItemLifecycleService.OnAfterSaleChangedAsync(orderId, reason);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Snapshot địa chỉ after-sale -> UserAddress dùng để lấy rate (cần Country.CountryCode)
    private async Task<UserAddress> ToShippingAddressAsync(
        AfterSaleAddressSnapshot? snapshot)
    {
        if (snapshot == null)
            throw new BadRequestException("Thiếu địa chỉ cho yêu cầu after-sale.");

        var country =
            await _countriesRepository.GetByNameAsync(snapshot.CountryName)
            ?? throw new BadRequestException(
                $"Không tìm thấy quốc gia {snapshot.CountryName} của địa chỉ after-sale.");

        var address = _mapper.Map<UserAddress>(snapshot);
        address.Country = country;
        address.CountryId = country.Id;

        return address;
    }
}
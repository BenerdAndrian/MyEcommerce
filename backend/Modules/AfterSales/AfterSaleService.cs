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
    private readonly IOrderWarehouseShipmentProviderRepository
        _orderWarehouseShipmentProviderRepository;
    private readonly IOrderWarehouseShipmentParcelProviderRepository
        _orderWarehouseShipmentParcelProviderRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockRepository _stockRepository;

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWarehouseScope _warehouseScope;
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
    private readonly IAfterSaleLogisticsService _logistics;
    private readonly ILogger<AfterSalesService> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly IDomainEventOutbox _domainEvents;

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
        IOrderWarehouseShipmentProviderRepository
            orderWarehouseShipmentProviderRepository,
        IOrderWarehouseShipmentParcelProviderRepository
            orderWarehouseShipmentParcelProviderRepository,
        IProductVariantRepository productVariantRepository,
        IWarehouseRepository warehouseRepository,
        IStockRepository stockRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        IWarehouseScope warehouseScope,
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
        IAfterSaleLogisticsService logistics,
        ILogger<AfterSalesService> logger,
        TimeProvider timeProvider,
        IDomainEventOutbox domainEvents)
    {
        _domainEvents = domainEvents;
        _orderItemLifecycleService = orderItemLifecycleService;
        _businessSettings = businessSettings;
        _paymentRefundService = paymentRefundService;
        _logistics = logistics;
        _logger = logger;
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
        _orderWarehouseShipmentProviderRepository =
            orderWarehouseShipmentProviderRepository;
        _orderWarehouseShipmentParcelProviderRepository =
            orderWarehouseShipmentParcelProviderRepository;
        _productVariantRepository = productVariantRepository;
        _warehouseRepository = warehouseRepository;
        _stockRepository = stockRepository;

        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _warehouseScope = warehouseScope;
        _mapper = mapper;
        _imageService = imageService;
        _packagingService = packagingService;
        _warehouseService = warehouseService;
        _parcelEstimationService = parcelEstimationService;
        _shippingAllocationService = shippingAllocationService;
        _redisService = redisService;
        _shippingCalculation = shippingCalculation;
    }



    // Lưu request mới + sự kiện "có yêu cầu mới" trong cùng transaction (sự kiện cần Id của request)
    private async Task SaveNewRequestAsync(AfterSales afterSale, CancellationToken cancellationToken)
    {
        var ownsTransaction = !_unitOfWork.HasActiveTransaction;
        if (ownsTransaction)
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            await _afterSalesRepository.AddAsync(afterSale, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _domainEvents.Add(new AfterSaleRequested(afterSale.Id, afterSale.OrderId, afterSale.UserId, afterSale.AfterSaleType));
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (ownsTransaction)
                await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            if (ownsTransaction)
                await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // ============================================================
    // GET ALL AFTER-SALES
    // Admin / Warehouse
    // ============================================================

    public async Task<PagedResult<AfterSalesDto>> GetAllAfterSalesAsync(
      AfterSalesQueryDto request,
      CancellationToken cancellationToken)
    {
        // Admin xem mọi kho; nhân viên kho chỉ thấy yêu cầu của kho được phân công (D2)
        var warehouseIds = await _warehouseScope.ViewableWarehouseIdsAsync(cancellationToken);

        var afterSales =
            await _afterSalesRepository.QueryAfterSalesAsync(
                request,
                cancellationToken,
                warehouseIds?.ToList());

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

        // Chủ yêu cầu xem được; Admin xem mọi kho; nhân viên kho chỉ yêu cầu thuộc kho được phân công (D2).
        // Trước đây mọi role khác Customer (Seller, Warehouse) xem được yêu cầu bất kỳ bằng cách đổi id.
        // Không có quyền → 404 như không tồn tại (không lộ id hợp lệ).
        var afterSale =
            await _afterSalesRepository.GetByIdAsync(
                afterSalesId,
                cancellationToken);

        if (afterSale == null ||
            (afterSale.UserId != userId &&
             !await _warehouseScope.CanAccessAfterSaleAsync(afterSale, WarehouseAccess.View, cancellationToken)))
        {
            throw new NotFoundException(
                "Không tìm thấy yêu cầu after-sale.");
        }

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

        await SaveNewRequestAsync(returnRequest, cancellationToken);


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
                    request.ProductExchangeTo.Quantity,

                // Giá hàng đổi chốt lúc tạo yêu cầu (chênh lệch tính theo giá này, policy 22)
                UnitPriceSnapshot =
                    replacementProductVariant.Price
            },

            AfterSalePickUpAddressSnapshot =
                pickupAddressSnapshot,

            AfterSaleDeliveryAddressSnapshot =
                deliveryAddressSnapshot
        };


        // ============================================================
        // 18. SAVE
        // ============================================================

        await SaveNewRequestAsync(afterSales, cancellationToken);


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

    // Kiểm định chỉ khi yêu cầu đã duyệt và kho đã nhận hàng trả
    private static void EnsureReadyForInspection(AfterSales afterSale)
    {
        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved)
            throw new BadRequestException("Yêu cầu chưa được duyệt hoặc đã đóng, không thể kiểm định.");

        if (afterSale.ReturnReceivedAt == null)
            throw new BadRequestException("Kho chưa xác nhận đã nhận hàng trả.");
    }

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

    //approve/reject cho cả return và exchange, vì return/exchange đều có điều kiện cho phép return/exchange sau khi inspection
    //approve api
    public async Task<InspectionResultDto> ApproveInspection(
      int afterSaleId,
      string? note)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

        if (afterSale == null)
            throw new NotFoundException("Không tìm thấy afterSale");

        // Kiểm định = vận hành kho: role Warehouse + phân công kho nhận hàng trả (Admin đơn thuần không được, D2)
        await _warehouseScope.EnsureAfterSaleAsync(afterSale, WarehouseAccess.Operate);

        if (afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new BadRequestException("Inspection đã được xử lý trước đó.");

        EnsureReadyForInspection(afterSale);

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

            // Nhập lại tồn (policy 21), chênh lệch đổi hàng (policy 22), return → Completed
            await _logistics.OnInspectionApprovedAsync(afterSale, CancellationToken.None);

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

        // Kiểm định = vận hành kho: role Warehouse + phân công kho nhận hàng trả (Admin đơn thuần không được, D2)
        await _warehouseScope.EnsureAfterSaleAsync(afterSale, WarehouseAccess.Operate);

        if (afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new BadRequestException("Inspection đã được xử lý trước đó.");

        EnsureReadyForInspection(afterSale);

        if (!InspectionValidator.IsRejectedReason(reason))
            throw new BadRequestException(
                "Lý do từ chối inspection không hợp lệ.");

        afterSale.InspectionStatus = InspectionStatus.Rejected;
        afterSale.InspectionReason = reason;
        afterSale.InspectedAt = DateTime.UtcNow;
        afterSale.InspectionNote = note;


        await SaveAndFinalizeOrderAsync(
            afterSale.OrderId,
            "After-sale không đạt kiểm định");

        // Policy 23: báo phí ship nhận lại hàng để khách thanh toán; lỗi carrier không chặn kết quả kiểm định
        // (admin báo giá lại: POST api/after-sales/{id}/send-back/quote)
        try
        {
            await _logistics.QuoteSendBackAsync(afterSale.Id, CancellationToken.None);
        }
        catch (Exception ex) when (ex is BadRequestException or HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(
                "After-sale {AfterSaleId}: chưa báo được phí gửi trả hàng ({Error}).",
                afterSale.Id,
                ex.Message);
        }

        return new InspectionResultDto
        {
            Status = afterSale.InspectionStatus,
            Reason = afterSale.InspectionReason,
            Note = afterSale.InspectionNote,
            InspectedAt = afterSale.InspectedAt
        };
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
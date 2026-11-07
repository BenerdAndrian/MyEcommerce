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
    private readonly IReasonTemplateService _reasons;
    private readonly IAddOnSelectionResolver _addOns;
    private readonly IAfterSaleReturnMethods _returnMethods;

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
        IPackagingSpecService packagingService,
        IWarehouseService warehouseService,
        IParcelEstimationService parcelEstimationService,
        IShippingAllocationService shippingAllocationService,
        IRedisService redisService,
        IShippingCalculationService shippingCalculation,
        IAftersaleImageService aftersaleImageService,
        IOrderItemLifecycleService orderItemLifecycleService,
        IBusinessSettingsService businessSettings,
        IPaymentRefundService paymentRefundService,
        IAfterSaleLogisticsService logistics,
        ILogger<AfterSalesService> logger,
        TimeProvider timeProvider,
        IDomainEventOutbox domainEvents,
        IReasonTemplateService reasons,
        IAddOnSelectionResolver addOns,
        IAfterSaleReturnMethods returnMethods)
    {
        _returnMethods = returnMethods;
        _addOns = addOns;
        _reasons = reasons;
        _domainEvents = domainEvents;
        _orderItemLifecycleService = orderItemLifecycleService;
        _businessSettings = businessSettings;
        _paymentRefundService = paymentRefundService;
        _logistics = logistics;
        _logger = logger;
        _timeProvider = timeProvider;
        _aftersaleImageService = aftersaleImageService;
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

            _domainEvents.Add(new AfterSaleRequested(afterSale.Id, afterSale.OrderId, afterSale.UserId!.Value, afterSale.AfterSaleType));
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

        var dto = _mapper.Map<AfterSaleDetailDto>(afterSale);
        dto.ImageUrls = await _aftersaleImageService.GetImageUrlsAsync(afterSale.Id);
        return dto;
    }

    // ============================================================
    // CREATE RETURN REQUEST
    // Customer
    // ============================================================

    public async Task<AfterSaleDetailDto> CreateReturnRequestAsync(
     ReturnRequestModel request,
     CancellationToken cancellationToken)
    {
        // Ảnh minh chứng sai (loại / dung lượng / số lượng) → 400 trước khi tạo yêu cầu
        await _aftersaleImageService.EnsureValidAsync(request.ImageFiles, cancellationToken);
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
                "Đơn hàng không thuộc về bạn.");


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
        // 5. CÁCH GỬI TRẢ + NƠI BÀN GIAO (R3: mang tới cửa hàng → địa chỉ cửa hàng, khách không nhập địa chỉ lấy hàng)
        // ============================================================

        var returnMethod = _returnMethods.Get(request.ReturnMethod);
        await returnMethod.ValidateDropOffAsync(request.ReturnStoreId, cancellationToken);
        var pickupAddressSnapshot = await HandOverSnapshotAsync(returnMethod, request.PickUpAddressId, request.ReturnStoreId, userId, cancellationToken);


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
            OrderItemLifecycleRules.ReturnableQuantity(orderItem, totalAfterSalesQuantity);

        if (request.Quantity > remainingQuantity)
        {
            throw new BadRequestException(
                $"Chỉ còn {remainingQuantity} sản phẩm có thể yêu cầu trả hàng.");
        }


        // ============================================================
        // 9. LÝ DO PHÍA KHÁCH (đổi ý / không giống hình, 2026-11-01): hạn riêng, cờ sản phẩm, phí gửi trả do khách chịu
        // ============================================================

        var customerPaid = CustomerPaidReturnRules.IsCustomerPaid(request.Reason);
        decimal? returnShippingQuote = null;

        if (customerPaid)
        {
            var variant = await _productVariantRepository.GetByIdAsync(orderItem.ProductVariantID, q => q.Include(x => x.Product))
                ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
            CustomerPaidReturnRules.EnsureAllowed(orderItem, variant.Product.ChangeOfMindReturnable,
                await _businessSettings.GetIntAsync(BusinessSettingKeys.AfterSalesChangeOfMindWindowDays, cancellationToken), Now());

            // Hãng tới lấy: báo phí trước; phí ≥ tiền hoàn thì khách chọn cửa hàng / tự gửi / trả trước phần chênh (CM7)
            if (returnMethod.UsesCarrierShipment)
            {
                var refund = CustomerPaidReturnRules.ProductRefund(orderItem, request.Quantity, order.Currency);
                returnShippingQuote = await _logistics.QuoteCustomerReturnAsync(orderItem, request.Quantity, pickupAddressSnapshot, order.Currency, cancellationToken);
                if (!CustomerPaidReturnRules.CarrierDeductionCovers(returnShippingQuote.Value, refund) && !request.PayShippingDifference)
                    throw new BadRequestException(CustomerPaidReturnRules.CarrierNotCoveredMessage(returnShippingQuote.Value, refund, order.Currency));
            }
        }


        // ============================================================
        // 10. CREATE AFTER-SALES
        // ============================================================

        var returnRequest = new AfterSales
        {
            UserId = userId,

            OrderId = order.Id,

            AfterSaleType = AfterSaleType.Return,

            ReturnReason = request.Reason,

            ReturnMethod = request.ReturnMethod,
            ReturnStoreId = request.ReturnStoreId,
            CustomerPaysReturnShipping = customerPaid,
            ReturnShippingQuote = returnShippingQuote,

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
                cancellationToken);
        }


        // ============================================================
        // 13. RETURN DETAIL DTO (cùng profile với GET chi tiết)
        // ============================================================

        return MapToAfterSaleDetailDto(returnRequest);
    }

    // ============================================================
    // CREATE EXCHANGE REQUEST
    // Customer
    // ============================================================

    public async Task<AfterSaleDetailDto> CreateExchangeRequestAsync(
      ExchangeRequestModel request,
      CancellationToken cancellationToken)
    {
        // Ảnh minh chứng sai (loại / dung lượng / số lượng) → 400 trước khi tạo yêu cầu
        await _aftersaleImageService.EnsureValidAsync(request.ImageFiles, cancellationToken);
        // ============================================================
        // 1. GET CURRENT USER
        // ============================================================

        var userId = _currentUserService.UserId;


        // ============================================================
        // 2. VALIDATE REQUEST
        // ============================================================

        if (request.ProductExchangeFrom == null)
            throw new BadRequestException(
                "Cần chọn sản phẩm muốn đổi.");

        if (request.ProductExchangeTo == null)
            throw new BadRequestException(
                "Cần chọn sản phẩm muốn nhận thay thế.");

        if (request.ProductExchangeFrom.Quantity <= 0)
            throw new BadRequestException(
                "Số lượng đổi phải lớn hơn 0.");

        if (request.ProductExchangeTo.Quantity <= 0)
            throw new BadRequestException(
                "Số lượng hàng thay thế phải lớn hơn 0.");


        // ============================================================
        // 3. GET ORDER
        // ============================================================

        var order = await _orderRepository.GetByIdWithItemsAsync(
            request.ProductExchangeFrom.OrderId);

        if (order == null)
            throw new NotFoundException(
                "Không tìm thấy đơn hàng.");


        // ============================================================
        // 4. CHECK ORDER OWNERSHIP
        // ============================================================

        if (order.UserID != userId)
            throw new ForbiddenException(
                "Đơn hàng không thuộc về bạn.");


        // ============================================================
        // 5–8. CÁCH GỬI TRẢ + NƠI BÀN GIAO + ĐỊA CHỈ NHẬN HÀNG ĐỔI
        // R3: mang tới cửa hàng → nơi bàn giao = cửa hàng; địa chỉ nhận hàng đổi tùy chọn (chỉ cần khi phải gửi hàng đổi)
        // ============================================================

        var returnMethod = _returnMethods.Get(request.ReturnMethod);
        await returnMethod.ValidateDropOffAsync(request.ReturnStoreId, cancellationToken);
        var pickupAddressSnapshot = await HandOverSnapshotAsync(returnMethod, request.PickUpAddressId, request.ReturnStoreId, userId, cancellationToken);
        AfterSaleAddressSnapshot? deliveryAddressSnapshot = null;
        if (request.DeliveryAddressId is { } deliveryAddressId)
            deliveryAddressSnapshot = await CustomerAddressSnapshotAsync(deliveryAddressId, userId, LogisticAddressType.Delivery,
                "Không tìm thấy địa chỉ giao hàng.", "Bạn không có quyền sử dụng địa chỉ giao hàng này.");
        else if (returnMethod.UsesCarrierShipment)
            throw new BadRequestException("Chọn địa chỉ nhận hàng đổi.");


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

        // s15r (D8): hàng có add-on cá nhân hóa (khắc tên…) không đổi vì đổi ý; lỗi / giao nhầm vẫn nhận
        if (request.Reason == ExchangeReason.MindChange)
            OrderItemLifecycleRules.EnsureChangeOfMindAllowed(orderItem);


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

        // Cùng quy tắc với trả hàng (một nơi): trừ số đã hủy theo dòng và mọi yêu cầu đổi / trả còn hiệu lực
        var exchangedQuantity =
            await _afterSalesRepository
                .GetTotalAfterSalesQuantityByOrderItemIdAsync(
                    orderItem.Id,
                    cancellationToken);

        var remainingQuantity =
            OrderItemLifecycleRules.ReturnableQuantity(orderItem, exchangedQuantity);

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
                "Không tìm thấy sản phẩm muốn đổi.");


        // ============================================================
        // 14. GET REPLACEMENT PRODUCT VARIANT
        // ============================================================

        var replacementProductVariant =
            await _productVariantRepository.GetByIdAsync(
                request.ProductExchangeTo.ProductVariantId);

        if (replacementProductVariant == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm thay thế.");

        // Phạm vi đổi do shop chọn (AfterSales.ExchangeScope); "bất kỳ" không cần đọc danh mục
        var exchangeScope = ExchangeScopeRules.FromSetting(
            await _businessSettings.GetIntAsync(BusinessSettingKeys.AfterSalesExchangeScope, cancellationToken));
        if (exchangeScope != ExchangeScope.AnyProduct)
        {
            var from = await _productVariantRepository.GetForLookupAsync(originalProductVariant.Id, cancellationToken);
            var to = await _productVariantRepository.GetForLookupAsync(replacementProductVariant.Id, cancellationToken);
            if (!ExchangeScopeRules.Allows(exchangeScope, from!.ProductID, from.Product.CategoryID, to!.ProductID, to.Product.CategoryID))
                throw new BadRequestException(ExchangeScopeRules.RefusedMessage(exchangeScope));
        }

        // Phí ship khi đổi vì đổi ý do shop chọn (AfterSales.ChangeOfMindExchangeShipping), snapshot lên yêu cầu; khách trả trước khi mua nhãn
        var shippingPayer = ExchangeShippingRules.FromSetting(
            await _businessSettings.GetIntAsync(BusinessSettingKeys.AfterSalesChangeOfMindExchangeShipping, cancellationToken));
        var customerPaysReturn = ExchangeShippingRules.CustomerPaysReturn(request.Reason, shippingPayer);
        var customerPaysReplacement = ExchangeShippingRules.CustomerPaysReplacement(request.Reason, shippingPayer, returnMethod.UsesCarrierShipment);
        decimal? returnShippingQuote = customerPaysReturn && returnMethod.UsesCarrierShipment
            ? await _logistics.QuoteCustomerReturnAsync(orderItem, request.ProductExchangeFrom.Quantity, pickupAddressSnapshot, order.Currency, cancellationToken)
            : null;

        // s15t (business rule 37): add-on cũ không tự chuyển; add-on mới cho món thay thế kiểm + tính như lúc mua
        var replacementAddOns = await _addOns.ResolveAsync(
            replacementProductVariant.ProductID,
            request.ProductExchangeTo.Quantity,
            request.ProductExchangeTo.AddOns ?? [],
            cancellationToken);


        // ============================================================
        // 17. CREATE AFTER SALES
        // ============================================================

        var afterSales = new AfterSales
        {
            UserId = userId,

            OrderId = order.Id,

            AfterSaleType = AfterSaleType.Exchange,

            ExchangeReason = request.Reason,

            ReturnMethod = request.ReturnMethod,
            ReturnStoreId = request.ReturnStoreId,
            CustomerPaysReturnShipping = customerPaysReturn,
            CustomerPaysReplacementShipping = customerPaysReplacement,
            ReturnShippingQuote = returnShippingQuote,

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
                    replacementProductVariant.Price,

                AddOns =
                    replacementAddOns.Select(AfterSaleExchangeAddOn.From).ToList()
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
                cancellationToken);
        }


        // ============================================================
        // RETURN DETAIL DTO (cùng profile với GET chi tiết)
        // ============================================================

        return MapToAfterSaleDetailDto(afterSales);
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

        // s15l: yêu cầu của người khác trả cùng 404 như không tồn tại (trước 400 "không phải của bạn")
        if (afterSale == null || afterSale.UserId != _currentUserService.UserId)
            throw new NotFoundException(
                "Không tìm thấy thông tin yêu cầu.");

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

        // Khách tự gửi: gán kho nhận ngay khi duyệt để khách biết gửi về đâu
        await _logistics.AssignSelfShipWarehouseAsync(afterSale, cancellationToken);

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

        // Giữ mốc sớm nhất (idempotent); ghi chú chỉ đổi khi mốc đổi (s15l: trước lần gọi lặp ghi đè ghi chú cũ)
        if (AfterSaleDeadlineRules.MarkHandedOver(afterSale, at))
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
        try
        {
            return await CloseNotReturnedOnceAsync(afterSalesId, note, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // IPN vừa ghi nhận tiền của khoản đang chờ: đọc lại rồi đóng theo trạng thái mới (lần nữa vẫn đụng thì 409)
            _unitOfWork.ClearChangeTracker();
            return await CloseNotReturnedOnceAsync(afterSalesId, note, cancellationToken);
        }
    }

    private async Task<AfterSaleDetailDto> CloseNotReturnedOnceAsync(int afterSalesId, string note, CancellationToken cancellationToken)
    {
        var afterSale = await GetAfterSaleOrThrowAsync(afterSalesId, cancellationToken);

        AfterSaleDeadlineRules.CloseNotReturned(afterSale, Now(), note);
        // AS1 + khoản chưa trả: cùng lần lưu với việc đóng
        if (await _logistics.SettleChargesOnCloseAsync(afterSale, cancellationToken) is { } prepaymentNote)
            afterSale.ResolutionNote = $"{note} — {prepaymentNote}";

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

    // Lý do bắt buộc (user s14): lưu ở ResolutionNote, khách thấy trong chi tiết/danh sách và thông báo Declined
    public async Task<AfterSaleDetailDto> RejectAfterSalesRequestAsync(
    int afterSalesId,
    ReasonInput reason,
    CancellationToken cancellationToken)
    {
        // s15k: mẫu lý do (ReasonPurpose.AfterSaleReject) hoặc tự nhập; lưu chữ
        var reasonText = await _reasons.ResolveAsync(ReasonPurpose.AfterSaleReject, reason);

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
        afterSale.ResolutionNote = reasonText;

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
            await ApplyInspectionApprovedAsync(afterSale);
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


    // R3b: khách (hoặc nhân viên quầy thay khách) chọn địa chỉ đã lưu để nhận hàng đổi; chỉ khi hàng đổi chưa đi.
    // ownerUserId null = khách đang đăng nhập (kiểm chủ yêu cầu)
    public async Task<AfterSaleDetailDto> SetReplacementDeliveryAddressAsync(int afterSaleId, int addressId, int? ownerUserId = null, CancellationToken cancellationToken = default)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu đổi / trả.");
        var owner = ownerUserId ?? _currentUserService.UserId;
        if (afterSale.UserId != owner)
            throw new NotFoundException("Không tìm thấy yêu cầu đổi / trả.");
        var shipped = (await _orderWarehouseShipmentRepository.GetAllAsync(q => q.Where(x =>
            x.AftersaleId == afterSaleId && x.AfterSalePurpose == AfterSaleShipmentPurpose.Replacement))).Count > 0;
        AfterSaleReplacementRules.EnsureReplacementOpen(afterSale, shipped);
        var snapshot = await CustomerAddressSnapshotAsync(addressId, owner, LogisticAddressType.Delivery,
            "Không tìm thấy địa chỉ giao hàng.", "Bạn không có quyền sử dụng địa chỉ giao hàng này.");
        if (afterSale.AfterSaleDeliveryAddressSnapshot == null)
            afterSale.AfterSaleDeliveryAddressSnapshot = snapshot;
        else
            CopyAddress(snapshot, afterSale.AfterSaleDeliveryAddressSnapshot);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return MapToAfterSaleDetailDto(afterSale);
    }

    private static void CopyAddress(AfterSaleAddressSnapshot from, AfterSaleAddressSnapshot to)
    {
        (to.ReceiverName, to.PhoneNumber, to.CountryName, to.StateProvince, to.City, to.PostalCode) =
            (from.ReceiverName, from.PhoneNumber, from.CountryName, from.StateProvince, from.City, from.PostalCode);
        (to.ProvinceName, to.WardName, to.AddressDetail, to.Latitude, to.Longitude) =
            (from.ProvinceName, from.WardName, from.AddressDetail, from.Latitude, from.Longitude);
    }

    // Nơi khách bàn giao hàng trả: điểm nhận của cách gửi trả (R3: cửa hàng) hoặc địa chỉ lấy hàng của khách (vận đơn)
    private async Task<AfterSaleAddressSnapshot> HandOverSnapshotAsync(
        IAfterSaleReturnMethod returnMethod, int? pickUpAddressId, int? dropOffId, int userId, CancellationToken cancellationToken)
    {
        if (await returnMethod.HandOverAddressAsync(dropOffId, cancellationToken) is { } dropOff)
            return dropOff;
        if (pickUpAddressId is not { } addressId)
            throw new BadRequestException("Chọn địa chỉ lấy hàng.");
        return await CustomerAddressSnapshotAsync(addressId, userId, LogisticAddressType.Pickup,
            "Không tìm thấy địa chỉ lấy hàng.", "Bạn không có quyền sử dụng địa chỉ này.");
    }

    // Snapshot địa chỉ đã lưu của chính khách (lấy hàng / nhận hàng đổi); một chỗ cho mọi luồng after-sale
    public async Task<AfterSaleAddressSnapshot> CustomerAddressSnapshotAsync(
        int addressId, int userId, LogisticAddressType type, string notFound = "Không tìm thấy địa chỉ.", string forbidden = "Bạn không có quyền sử dụng địa chỉ này.")
    {
        var address = await _userAddressRepository.GetByIdAsync(addressId, q => q.Include(x => x.Country))
            ?? throw new NotFoundException(notFound);
        if (address.UserId != userId)
            throw new ForbiddenException(forbidden);
        return new AfterSaleAddressSnapshot
        {
            LogisticAddressType = type,
            ReceiverName = address.ReceiverName,
            PhoneNumber = address.ReceiverPhone,
            CountryName = address.Country.CountryName,
            StateProvince = address.StateProvince,
            City = address.City,
            PostalCode = address.PostalCode,
            ProvinceName = address.ProvinceName,
            WardName = address.WardName,
            AddressDetail = address.AddressDetail,
            Latitude = address.Latitude,
            Longitude = address.Longitude
        };
    }

    // Hệ quả của kiểm định đạt — một chỗ cho kho (ApproveInspection) và quầy cửa hàng (R3, IInPersonReturnService).
    // Chạy trong transaction của caller; afterSale đã gán InspectionStatus = Approved.
    public async Task ApplyInspectionApprovedAsync(AfterSales afterSale, CancellationToken cancellationToken = default)
    {
        await _unitOfWork.SaveChangesAsync();

        // Return đạt kiểm định: item được tính là đã trả (giải phóng promotion khi trả hết);
        // đổi hàng: khách giữ quyền lợi promotion (decision 8)
        if (afterSale.AfterSaleType == AfterSaleType.Return)
        {
            // Nghĩa vụ hoàn tiền theo giá thực trả (policy 6), cùng transaction với kiểm định. ✏️ 2026-11-01 (live P4, đơn 8113):
            // ghi TRƯỚC RecordReturnAsync — phần tiền hàng của khách đổi ý tính theo ReturnedQuantity của dòng hàng (tracked), ghi
            // nhận trả trước thì lần trả hết số lượng bị coi là vượt số đã mua (400)
            await AddReturnRefundObligationAsync(afterSale);

            await _orderItemLifecycleService.RecordReturnAsync(
                afterSale.OrderId,
                afterSale.Item.OrderItemId,
                afterSale.Item.ReturnQuantity,
                "Trả hàng đạt kiểm định");
        }
        else
        {
            await _orderItemLifecycleService.OnAfterSaleChangedAsync(
                afterSale.OrderId,
                "Đổi hàng đạt kiểm định");
        }

        // Nhập lại tồn (policy 21), chênh lệch đổi hàng (policy 22), return → Completed
        await _logistics.OnInspectionApprovedAsync(afterSale, cancellationToken);

        await _unitOfWork.SaveChangesAsync();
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
        // Rule 33: khách thấy lý do bị từ chối (live 2026-11-02: trước đây khách chỉ thấy ghi chú lúc kho nhận hàng)
        afterSale.ResolutionNote = InspectionRules.RejectedNote(reason, note);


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
        // Kiểm định đạt đã ghi nhận lần trả này vào ReturnedQuantity (ApplyInspectionApprovedAsync) → tính tiền hàng không đếm nó hai lần
        await AddReturnRefundObligationAsync(aftersale, returnAlreadyRecorded: true);
        await _unitOfWork.SaveChangesAsync();
    }

    private async Task AddReturnRefundObligationAsync(AfterSales afterSale, bool returnAlreadyRecorded = false)
    {
        var orderItem =
            await _orderItemRepository.GetByIdAsync(afterSale.Item.OrderItemId)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm của yêu cầu trả hàng.");

        if (!afterSale.CustomerPaysReturnShipping)
        {
            await _paymentRefundService.AddAfterSaleReturnAsync(
                afterSale.Id,
                orderItem,
                afterSale.Item.ReturnQuantity);
            return;
        }

        // Lý do phía khách: không hoàn phí ship lượt giao (CM3), trừ phí nhãn gửi trả chưa được khách trả riêng (CM1/CM7)
        var currency = (await _afterSalesRepository.GetOrderCurrencyAsync(afterSale.OrderId)) ?? "VND";
        var productRefund = CustomerPaidReturnRules.ProductRefund(orderItem, afterSale.Item.ReturnQuantity, currency, returnAlreadyRecorded);
        var deduction = await _logistics.CustomerReturnShippingDeductionAsync(afterSale, productRefund, CancellationToken.None);
        await _paymentRefundService.AddAfterSaleReturnAsync(
            afterSale.Id,
            orderItem,
            afterSale.Item.ReturnQuantity,
            includeShipping: false,
            deduction: deduction,
            deductionNote: deduction switch
            {
                > 0m => $"Trừ phí gửi trả {deduction:N0} {currency} (khách chịu: {ReasonCatalog.ReturnLabel(afterSale.ReturnReason!.Value)})",
                < 0m => $"Hoàn lại phí gửi trả khách đã trả dư {-deduction:N0} {currency} (phí nhãn thật thấp hơn giá báo)",
                _ => null
            });
    }

    // Cùng profile với GET chi tiết (AfterSalesProfile): bản map tay cũ bỏ sót trạng thái request/kiểm định,
    // nên approve/reject/handover/close trả AfterSaleRequestStatus mặc định thay vì trạng thái thật
    private AfterSaleDetailDto MapToAfterSaleDetailDto(AfterSales afterSale) =>
        _mapper.Map<AfterSaleDetailDto>(afterSale);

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
}

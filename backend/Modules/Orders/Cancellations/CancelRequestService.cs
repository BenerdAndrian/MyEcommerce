using AutoMapper;
using es;

//user request hủy -> nếu mọi shipment đều chưa buylabel -> hệ thống hủy cho user luôn, còn nếu có thì hiện nút void label -> admin bấm void -> hệ thống void các label -> nếu void đc hết -> hiện nút approve, admin bấm vô là xong -> ko void hết, admin bấm lại vài lần nếu vẫn ko đc-> có nút reject, admin bấm reject là xong-> nếu reject hệ thống sẽ kiểm tra các shipment bị void và báo cho admin kho để buy label lại. user chỉ đc gửi request hủy order đúng 1 lần
public class CancelRequestService : ICancelRequestService
{
    private readonly ICancelRequestRepository _cancelRequestRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOrderService _orderService;
     private readonly IPaymentRepository _paymentRepository;
     private readonly IPaymentService _paymentService;
    private readonly IOrderItemRepository _orderItemRepository;
    private readonly IShipmentRepository _shipmentRepository;
    private readonly IOrderRepository _orderRepository;
     private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    public CancelRequestService(
     IOrderItemRepository orderItemRepository,
     IOrderService orderService,
     IPaymentRepository paymentRepository,
     IPaymentService paymentService,
     IShipmentRepository shipmentRepository,
     IOrderRepository orderRepository,
     IUnitOfWork unitOfWork,
     ICurrentUserService currentUserService,
   ICancelRequestRepository cancelRequestRepository,
   IMapper mapper)
    {
        _orderService = orderService;
        _paymentRepository = paymentRepository;
        _paymentService = paymentService;
        _shipmentRepository = shipmentRepository;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _cancelRequestRepository = cancelRequestRepository;
        _orderItemRepository = orderItemRepository;
        _orderRepository = orderRepository;
        _mapper = mapper;
    }
    
    public async Task<List<CancelRequestResponseDto>> GetMyCancelRequests()
    {
        var userId = _currentUserService.UserId;
        var cancelRequests = await _cancelRequestRepository.GetByUserIdAsync(userId);
        return _mapper.Map<List<CancelRequestResponseDto>>(cancelRequests);
    }


    public async Task<List<CancelRequestResponseDto>> GetAllCancelRequestAsync()
    {
        var cancelRequests = await _cancelRequestRepository.GetAllAsync();
        return _mapper.Map<List<CancelRequestResponseDto>>(cancelRequests);
    }

    public async Task<List<CancelRequestResponseDto>> GetAllCancelRequestByUserIdAsync(int userId)
    {
        var cancelRequests = await _cancelRequestRepository.GetByUserIdAsync(userId);
        return _mapper.Map<List<CancelRequestResponseDto>>(cancelRequests);
    }

   public async Task CancelOrderRequestAsync(
    int orderId,
    CancelOrderRequestDto dto)
{
    var userId = _currentUserService.UserId;

    var order = await _orderRepository.GetByIDAsync(orderId);

    if (order == null)
        throw new NotFoundException("Không tìm thấy đơn hàng.");

    if (order.UserID != userId)
        throw new UnauthorizedException(
            "Bạn không có quyền hủy đơn hàng này.");

    if (dto.Reason == CancellationReasons.Other &&
        string.IsNullOrWhiteSpace(dto.Content))
    {
        throw new BadRequestException(
            "Cần điền lý do hủy.");
    }

    ValidateOrderCanRequestCancellation(order);

//nếu đã gửi request 1 lần rồi thì ko đc gửi lại nữa.
    var existingRequest =
        await _cancelRequestRepository
            .GetByOrderIdAsync(orderId);

    if (existingRequest != null)
    {
        throw new BadRequestException(
            "Đơn hàng này đã có yêu cầu hủy đang được xử lý.");
    }

    var orderWarehouses =
        await _orderWarehouseRepository.GetByOrderIdAsync(orderId);

    if (orderWarehouses == null || !orderWarehouses.Any())
    {
        throw new BadRequestException(
            "Không tìm thấy thông tin fulfillment của đơn hàng.");
    }
  
    var hasPurchasedShipping =
        orderWarehouses
            .SelectMany(x => x.Shipments)
            .Any(x =>
                x.LabelPurchaseStatus ==
                LabelPurchaseStatus.Purchased);

    var cancelRequest = _mapper.Map<CancellationRequest>(dto);

    cancelRequest.OrderId = orderId;
    cancelRequest.UserID = userId;
    cancelRequest.RequestedAt = DateTime.UtcNow;

    if (hasPurchasedShipping)
    {
        // Đã mua label → phải admin review
        cancelRequest.CancellationRequestState =
            CancellationRequestStates.PendingAdminReview;

        await _cancelRequestRepository.AddAsync(cancelRequest);
        await _unitOfWork.SaveChangesAsync();

        return;
    }

    // Chưa mua label → không cần admin review.
    // Có thể tự động approve và cancel.
    cancelRequest.CancellationRequestState =
        CancellationRequestStates.Processing;

    await _cancelRequestRepository.AddAsync(cancelRequest);

    await _unitOfWork.SaveChangesAsync();

    await ProcessCancellationAsync(cancelRequest.Id);
}

private void ValidateOrderCanRequestCancellation(Order order)
{
    if (order.OrderState == OrderStatus.Delivered)
    {
        throw new BadRequestException(
            "Đơn hàng đã được giao. " +
            "Vui lòng tạo yêu cầu trả hàng nếu sản phẩm có vấn đề.");
    }

    if (order.OrderState == OrderStatus.Cancelled)
    {
        throw new BadRequestException(
            "Đơn hàng đã được hủy.");
    }

    if (order.OrderState == OrderStatus.Completed)
    {
        throw new BadRequestException(
            "Đơn hàng đã hoàn tất.");
    }
}
    
    //admin approve cancel request
 public async Task ApproveCancelRequest(
    int cancelRequestId)
{
    var cancelRequest =
        await _cancelRequestRepository
            .GetByIDAsync(cancelRequestId);

    if (cancelRequest == null)
        throw new NotFoundException(
            "Không tìm thấy cancel request.");

    if (cancelRequest.CancellationRequestState !=
        CancellationRequestStates.PendingAdminReview)
    {
        throw new BadRequestException(
            "Cancel request không ở trạng thái chờ xử lý.");
    }

    var order =
        await _orderRepository
            .GetByIDAsync(cancelRequest.OrderId);

    if (order == null)
        throw new NotFoundException(
            "Không tìm thấy order.");

    var orderWarehouses =
        await _orderWarehouseRepository
            .GetByOrderIdAsync(order.OrderID);

    var shipments = orderWarehouses
        .SelectMany(x => x.Shipments)
        .ToList();

    var hasPurchasedShipping =
        shipments.Any(x =>
            x.LabelPurchaseStatus ==
            LabelPurchaseStatus.Purchased);

    if (hasPurchasedShipping)
    {
        throw new BadRequestException(
            "Không thể hủy đơn vì vẫn còn shipping purchase chưa được void.");
    }

    var payment =
        await _paymentRepository
            .GetPaymentByOrderId(order.OrderID);

    if (payment == null)
        throw new NotFoundException(
            "Không tìm thấy thông tin thanh toán.");

    order.OrderState = OrderStatus.Cancelled;

    foreach (var shipment in shipments)
    {
        shipment.ShipmentStatus =
            ShipmentStatus.Cancelled;
    }

    cancelRequest.CancellationRequestState =
        CancellationRequestStates.Completed;

    cancelRequest.ProcessedAt =
        DateTime.UtcNow;

    if (payment.PaymentStatus == PaymentStatus.Paid)
    {
        await _paymentService.Refund(order.OrderID);
    }

    await _unitOfWork.SaveChangesAsync();
}

private async Task ProcessCancellationAsync(
    int cancelRequestId)
{
    var cancelRequest =
        await _cancelRequestRepository.GetByIDAsync(
            cancelRequestId);

    if (cancelRequest == null)
        throw new NotFoundException(
            "Không tìm thấy cancellation request.");

    var order =
        await _orderRepository.GetByIDAsync(
            cancelRequest.OrderId);

    if (order == null)
        throw new NotFoundException(
            "Không tìm thấy order.");

    var orderWarehouses =
        await _orderWarehouseRepository
            .GetByOrderIdAsync(order.OrderID);

    if (orderWarehouses == null)
        throw new NotFoundException(
            "Không tìm thấy OrderWarehouse.");

    var shipments = orderWarehouses
        .SelectMany(x => x.Shipments)
        .ToList();

    var purchasedShipments = shipments
        .Where(x =>
            x.LabelPurchaseStatus ==
            LabelPurchaseStatus.Purchased)
        .ToList();

    var failedShipments =
        new List<OrderWarehouseShipment>();

    foreach (var shipment in purchasedShipments)
    {
        var result =
            await VoidShippingPurchaseAsync(shipment);

        if (!result.Success)
        {
            shipment.LabelPurchaseStatus =
                LabelPurchaseStatus.Failed;

            failedShipments.Add(shipment);

            continue;
        }

        shipment.LabelPurchaseStatus =
            LabelPurchaseStatus.Voided;
    }

    // Có external operation thất bại.
    if (failedShipments.Any())
    {
        //can retry
        cancelRequest.CancellationRequestState =
            CancellationRequestStates.NeedsResolution;

        await _unitOfWork.SaveChangesAsync();

        return;
    }

    // Tất cả shipping purchase đều void thành công.
    await CompleteCancellationAsync(
        cancelRequest,
        order);

    await _unitOfWork.SaveChangesAsync();
}

//bam approve roi, chay void label roi, nhung lai doi y, muon reject cancellation request thi bam ham nay
public async Task ResumeFulfillmentAsync(
    int cancelRequestId)
{
    var cancelRequest =
        await _cancelRequestRepository
            .GetByIDAsync(cancelRequestId);

    if (cancelRequest == null)
        throw new NotFoundException(
            "Không tìm thấy cancellation request.");

    if (cancelRequest.CancellationRequestState !=
        CancellationRequestStates.NeedsResolution)
    {
        throw new BadRequestException(
            "Cancellation request không ở trạng thái cần xử lý.");
    }

    var order =
        await _orderRepository
            .GetByIDAsync(cancelRequest.OrderId);

    if (order == null)
        throw new NotFoundException(
            "Không tìm thấy order.");
    
    var orderWarehouses =
        await _orderWarehouseRepository
            .GetByOrderIdAsync(order.OrderID);

    var shipments = orderWarehouses
        .SelectMany(x => x.Shipments)
        .ToList();

    foreach (var shipment in shipments)
    {
        if (shipment.LabelPurchaseStatus ==
            LabelPurchaseStatus.Voided)
        {
            shipment.LabelPurchaseStatus =
                LabelPurchaseStatus.NeedsReplacement;
        }

        if (shipment.LabelPurchaseStatus ==
            LabelPurchaseStatus.Failed)
        {
            shipment.LabelPurchaseStatus =
                LabelPurchaseStatus.NeedsReplacement;
        }
    }

    // Cancellation request không còn được xem là đang hủy.
    cancelRequest.CancellationRequestState =
        CancellationRequestStates.Rejected;

    await _unitOfWork.SaveChangesAsync();
}


private async Task CompleteCancellationAsync(
    CancellationRequest cancelRequest,
    Order order)
{
    var payment =
        await _paymentRepository
            .GetPaymentByOrderId(order.OrderID);

    if (payment == null)
    {
        throw new NotFoundException(
            "Không tìm thấy thông tin thanh toán.");
    }

    // Cancel order
    order.OrderState = OrderStatus.Cancelled;

    cancelRequest.CancellationRequestState =
        CancellationRequestStates.Completed;

    cancelRequest.ProcessedAt = DateTime.UtcNow;

    // Refund nếu customer đã thanh toán
    if (payment.PaymentStatus == PaymentStatus.Paid)
    {
        await _paymentService.Refund(order.OrderID);
    }
}

    //admin reject cancel request
public async Task RejectCancelRequest(
    int cancelRequestId)
{
    var cancelRequest =
        await _cancelRequestRepository
            .GetByIDAsync(cancelRequestId);

    if (cancelRequest == null)
        throw new NotFoundException(
            "Không tìm thấy cancel request.");

    if (cancelRequest.CancellationRequestState ==
        CancellationRequestStates.Completed)
    {
        throw new BadRequestException(
            "Cancel request đã hoàn tất.");
    }

    if (cancelRequest.CancellationRequestState ==
        CancellationRequestStates.Rejected)
    {
        throw new BadRequestException(
            "Cancel request đã bị từ chối.");
    }

    var order =
        await _orderRepository
            .GetByIDAsync(cancelRequest.OrderId);

    if (order == null)
        throw new NotFoundException(
            "Không tìm thấy order.");

    var orderWarehouses =
        await _orderWarehouseRepository
            .GetByOrderIdAsync(order.OrderID);

    var shipments = orderWarehouses
        .SelectMany(x => x.Shipments)
        .ToList();

    foreach (var shipment in shipments)
    {
        if (shipment.LabelPurchaseStatus ==
            LabelPurchaseStatus.Voided)
        {
            shipment.LabelPurchaseStatus =
                LabelPurchaseStatus.NeedsReplacement;
        }
    }

    cancelRequest.CancellationRequestState =
        CancellationRequestStates.Rejected;

    cancelRequest.ProcessedAt =
        DateTime.UtcNow;

    await _unitOfWork.SaveChangesAsync();
}
public async Task<VoidShippingPurchaseResult>
    VoidShippingPurchaseAsync(
        OrderWarehouseShipment shipment,
        CancellationToken cancellationToken)
{
    if (shipment.LabelPurchaseStatus !=
        LabelPurchaseStatus.Purchased)
    {
        return new VoidShippingPurchaseResult
        {
            Success = true
        };
    }

    if (string.IsNullOrWhiteSpace(
        shipment.ShippingProvider))
    {
        return new VoidShippingPurchaseResult
        {
            Success = false,
            ErrorMessage =
                "Shipment không có shipping provider."
        };
    }

    var provider =
        _shippingProviderFactory.Get(
            shipment.ShippingProvider);

    return await provider.VoidShippingPurchaseAsync(
        shipment,
        cancellationToken);
}

public async Task<VoidShippingPurchaseResult>
    VoidShipmentAsync(
        OrderWarehouseShipment shipment,
        CancellationToken cancellationToken)
{
    // ============================================
    // GET PROVIDER PURCHASE
    // ============================================

    var provider =
        await _orderWarehouseShipmentProviderRepository
            .GetByShipmentIdAsync(
                shipment.Id,
                cancellationToken);

    if (provider == null)
    {
        return new VoidShippingPurchaseResult
        {
            Success = false,
            ErrorMessage =
                "Không tìm thấy thông tin shipping purchase."
        };
    }

    // ============================================
    // 1. VOID LABEL Ở SHIPPING PROVIDER
    // ============================================

    var voidResult =
        await
            VoidShippingPurchaseAsync(
                shipment,
                cancellationToken);

    if (!voidResult.Success)
        return voidResult;

    // ============================================
    // 2. CLEAR PROVIDER PARCEL DATA
    // ============================================

    foreach (var parcelProvider in provider.Parcels)
    {
        parcelProvider.ExternalRateId = null;
        parcelProvider.ActualRate = null;
        parcelProvider.Currency = null;
        parcelProvider.Carrier = null;
        parcelProvider.Service = null;
        parcelProvider.TrackingNumber = null;
        parcelProvider.TrackingUrl = null;
        parcelProvider.LabelUrl = null;

        // ExternalShipmentId hiện tại KHÔNG set null
        // vì entity đang khai báo:
        //
        // public string ExternalShipmentId { get; set; }
        //
        // Nếu muốn null thì đổi thành string?.
    }

    // ============================================
    // 3. CLEAR PROVIDER DATA
    // ============================================

    provider.ExternalOrderId = null;

    // Provider và OrderWarehouseShipmentId
    // được giữ nguyên vì đây là thông tin cấu trúc.

    // ============================================
    // 4. RESET PURCHASE STATUS
    // ============================================

    shipment.LabelPurchaseStatus =
        LabelPurchaseStatus.NeedsReplacement;

    // Không reset:
    // shipment.ActualShippingRate
    // shipment.ActualShippingCurrency
    // shipment.TrackingCode
    // shipment.LabelUrl
    // shipment.LabelPurchasedAt

    // ============================================
    // 5. RESET PARCEL STATUS
    // ============================================

    foreach (var parcel in shipment.Parcels)
    {
        parcel.Status =
            ParcelStatus.PackingConfirmed;
    }

    // ============================================
    // 6. SAVE
    // ============================================

    await _unitOfWork.SaveChangesAsync(
        cancellationToken);

    return new VoidShippingPurchaseResult
    {
        Success = true
    };
}

//admin bấm nút void (API)
public async Task<VoidShippingPurchasesResult>
    VoidShippingPurchasesAsync(
        int cancelRequestId,
        CancellationToken cancellationToken)
{
    var cancelRequest =
        await _cancelRequestRepository
            .GetByIDAsync(cancelRequestId);

    if (cancelRequest == null)
        throw new NotFoundException(
            "Không tìm thấy cancel request.");

    if (cancelRequest.CancellationRequestState !=
        CancellationRequestStates.PendingAdminReview)
    {
        throw new BadRequestException(
            "Cancel request không ở trạng thái chờ xử lý.");
    }

    var order =
        await _orderRepository
            .GetByIDAsync(cancelRequest.OrderId);

    if (order == null)
        throw new NotFoundException(
            "Không tìm thấy order.");

    var orderWarehouses =
        await _orderWarehouseRepository
            .GetByOrderIdAsync(order.OrderID);

    if (orderWarehouses == null ||
        !orderWarehouses.Any())
    {
        throw new NotFoundException(
            "Không tìm thấy thông tin fulfillment.");
    }

    var shipments =
        orderWarehouses
            .SelectMany(x => x.Shipments)
            .ToList();

    var purchasedShipments =
        shipments
            .Where(x =>
                x.LabelPurchaseStatus ==
                LabelPurchaseStatus.Purchased)
            .ToList();

    var results =
        new List<VoidShippingPurchaseItemResult>();

    foreach (var shipment in purchasedShipments)
    {
        var result =
            await VoidShipmentAsync(
                shipment,
                cancellationToken);

        results.Add(
            new VoidShippingPurchaseItemResult
            {
                ShipmentId = shipment.Id,
                Success = result.Success,
                ErrorMessage = result.ErrorMessage
            });
    }

    await _unitOfWork.SaveChangesAsync(
        cancellationToken);

    return new VoidShippingPurchasesResult
    {
        Success = results.All(x => x.Success),
        Results = results
    };
}


}
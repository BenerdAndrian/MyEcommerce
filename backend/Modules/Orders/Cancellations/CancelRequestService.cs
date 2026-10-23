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
    private readonly IOrderRepository _orderRepository;
    private readonly IShipmentLabelVoidService _labelVoider;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IPaymentRefundService _paymentRefundService;
    private readonly IDomainEventOutbox _domainEvents;
    private readonly IReasonTemplateService _reasons;

    public CancelRequestService(
        IOrderService orderService,
        IPaymentRepository paymentRepository,
        IPaymentService paymentService,
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        ICancelRequestRepository cancelRequestRepository,
        IMapper mapper,
        IPaymentRefundService paymentRefundService,
        IShipmentLabelVoidService labelVoider,
        IDomainEventOutbox domainEvents,
        IReasonTemplateService reasons)
    {
        _reasons = reasons;
        _domainEvents = domainEvents;
        _labelVoider = labelVoider;
        _paymentRefundService = paymentRefundService;
        _orderService = orderService;
        _paymentRepository = paymentRepository;
        _paymentService = paymentService;
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _cancelRequestRepository = cancelRequestRepository;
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

    // =========================================================
    // CUSTOMER REQUEST
    // =========================================================

    public async Task CancelOrderRequestAsync(
        int orderId,
        CancelOrderRequestDto dto)
    {
        var userId = _currentUserService.UserId;

        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != userId)
        {
            throw new UnauthorizedException(
                "Bạn không có quyền hủy đơn hàng này.");
        }

        if (dto.Reason == CancellationReasons.Other &&
            string.IsNullOrWhiteSpace(dto.Content))
        {
            throw new BadRequestException("Cần điền lý do hủy.");
        }

        ValidateOrderCanRequestCancellation(order);

        //nếu đã gửi request 1 lần rồi thì ko đc gửi lại nữa.
        var existingRequest =
            await _cancelRequestRepository.GetByOrderIdAsync(orderId);

        if (existingRequest != null)
        {
            throw new BadRequestException(
                "Đơn hàng này đã có yêu cầu hủy đang được xử lý.");
        }

        var cancelRequest = _mapper.Map<CancellationRequest>(dto);

        cancelRequest.OrderId = orderId;
        cancelRequest.UserID = userId;
        cancelRequest.RequestedAt = DateTime.UtcNow;

        var hasPurchasedShipping = GetShipments(order)
            .Any(x => x.LabelPurchaseStatus.HoldsCarrierLabel());

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            if (hasPurchasedShipping)
            {
                // Đã mua label -> admin phải void label rồi mới duyệt
                cancelRequest.CancellationRequestState =
                    CancellationRequestStates.PendingAdminReview;
            }
            else
            {
                // Chưa mua label -> hủy luôn, không cần admin
                await CompleteCancellationAsync(cancelRequest, order);
            }

            await _cancelRequestRepository.AddAsync(cancelRequest);

            await _unitOfWork.SaveChangesAsync();

            // Cần admin xử lý: báo admin (cùng transaction, sau khi request có Id)
            if (cancelRequest.CancellationRequestState == CancellationRequestStates.PendingAdminReview)
            {
                _domainEvents.Add(new CancelRequestSubmitted(cancelRequest.Id, orderId, userId));
                await _unitOfWork.SaveChangesAsync();
            }

            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Hàng đã rời kho (đang giao/đã giao) thì không hủy được, phải trả hàng
    private static void ValidateOrderCanRequestCancellation(Order order)
    {
        switch (order.OrderFulfillmentStatus)
        {
            case OrderFulfillmentStatus.Cancelled:
                throw new BadRequestException("Đơn hàng đã được hủy.");

            case OrderFulfillmentStatus.Completed:
                throw new BadRequestException("Đơn hàng đã hoàn tất.");

            case OrderFulfillmentStatus.CustomerReceived:
            case OrderFulfillmentStatus.Delivered:
            case OrderFulfillmentStatus.PartiallyDelivered:
            case OrderFulfillmentStatus.PartiallyReturned:
            case OrderFulfillmentStatus.Returned:
                throw new BadRequestException(
                    "Đơn hàng đã được giao. Vui lòng tạo yêu cầu trả hàng nếu sản phẩm có vấn đề.");

            case OrderFulfillmentStatus.InTransit:
            case OrderFulfillmentStatus.OutForDelivery:
                throw new BadRequestException(
                    "Đơn hàng đang được vận chuyển, không thể hủy.");
        }

        if (order.OrderWarehouses
            .SelectMany(x => x.Shipments)
            .SelectMany(x => x.Parcels)
            .Any(x => x.Status is ParcelStatus.InTransit
                or ParcelStatus.OutForDelivery
                or ParcelStatus.Delivered))
        {
            throw new BadRequestException(
                "Đơn hàng có kiện đã được vận chuyển, không thể hủy.");
        }
    }

    // =========================================================
    // ADMIN
    // =========================================================

    // Admin bấm void: hủy các label đã mua ở hãng vận chuyển
    public async Task<VoidShippingPurchasesResult> VoidShippingPurchasesAsync(
        int cancelRequestId,
        CancellationToken cancellationToken)
    {
        var (cancelRequest, order) = await GetRequestWithOrderAsync(cancelRequestId);

        if (cancelRequest.CancellationRequestState is not
            (CancellationRequestStates.PendingAdminReview or
             CancellationRequestStates.NeedsResolution))
        {
            throw new BadRequestException(
                "Cancel request không ở trạng thái chờ xử lý.");
        }

        var results = new List<VoidShippingPurchaseItemResult>();

        foreach (var shipment in GetShipments(order)
                     .Where(x => x.LabelPurchaseStatus == LabelPurchaseStatus.Purchased))
        {
            var result = await _labelVoider.VoidAsync(shipment, cancellationToken);

            results.Add(new VoidShippingPurchaseItemResult
            {
                ShipmentId = shipment.Id,
                Success = result.Success,
                ErrorMessage = result.ErrorMessage
            });
        }

        // Void lỗi: label vẫn còn hiệu lực, admin thử lại hoặc reject
        cancelRequest.CancellationRequestState =
            results.All(x => x.Success)
                ? CancellationRequestStates.PendingAdminReview
                : CancellationRequestStates.NeedsResolution;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new VoidShippingPurchasesResult
        {
            Success = results.All(x => x.Success),
            Results = results
        };
    }

    // Admin duyệt: chỉ được khi mọi label đã void
    public async Task ApproveCancelRequest(
        int cancelRequestId)
    {
        var (cancelRequest, order) = await GetRequestWithOrderAsync(cancelRequestId);

        if (cancelRequest.CancellationRequestState !=
            CancellationRequestStates.PendingAdminReview)
        {
            throw new BadRequestException(
                "Cancel request không ở trạng thái chờ xử lý.");
        }

        if (GetShipments(order)
            .Any(x => x.LabelPurchaseStatus.HoldsCarrierLabel()))
        {
            throw new BadRequestException(
                "Không thể hủy đơn vì vẫn còn shipping purchase chưa được void.");
        }

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await CompleteCancellationAsync(cancelRequest, order);

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Admin từ chối: order tiếp tục; shipment đã void/lỗi void cần mua label lại
    public async Task RejectCancelRequest(
        int cancelRequestId,
        ReasonInput reason)
    {
        var reasonText = await _reasons.ResolveAsync(ReasonPurpose.CancelRequestReject, reason);
        var (cancelRequest, order) = await GetRequestWithOrderAsync(cancelRequestId);

        if (cancelRequest.CancellationRequestState ==
            CancellationRequestStates.Completed)
        {
            throw new BadRequestException("Cancel request đã hoàn tất.");
        }

        if (cancelRequest.CancellationRequestState ==
            CancellationRequestStates.Rejected)
        {
            throw new BadRequestException("Cancel request đã bị từ chối.");
        }

        foreach (var shipment in GetShipments(order))
        {
            if (shipment.LabelPurchaseStatus is LabelPurchaseStatus.Voided
                or LabelPurchaseStatus.Failed)
            {
                shipment.LabelPurchaseStatus = LabelPurchaseStatus.NeedsReplacement;
            }
        }

        cancelRequest.CancellationRequestState =
            CancellationRequestStates.Rejected;
        cancelRequest.RejectReason = reasonText;
        cancelRequest.RejectedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();
    }

    // =========================================================
    // HELPERS
    // =========================================================

    // Hủy order (trả tồn kho, voucher, status mọi cấp) + hoàn tiền nếu đã thanh toán
    private async Task CompleteCancellationAsync(
        CancellationRequest cancelRequest,
        Order order)
    {
        var payment =
            await _paymentRepository.GetPaymentByOrderId(order.Id)
            ?? throw new NotFoundException("Không tìm thấy thông tin thanh toán.");

        await _orderService.DeleteOrderByOrderEntityAsync(order);

        cancelRequest.CancellationRequestState =
            CancellationRequestStates.Completed;

        // Chưa tự gọi API hoàn tiền của provider: ghi nghĩa vụ hoàn tiền (admin hoàn ở cổng merchant
        // rồi chốt qua api/admin/payment-refunds). Lưu cùng transaction hủy đơn của caller.
        if (payment.PaymentStatus == PaymentStatus.Paid)
        {
            // Tách tiền hàng / phí ship theo snapshot item (đơn cũ không có snapshot → OtherAmount)
            await _paymentRefundService.AddObligationAsync(
                payment,
                transaction: null,
                payment.Amount,
                order.Currency,
                PaymentRefundReason.OrderCancelled,
                $"cancel:payment:{payment.Id}",
                productAmount: order.OrderItems.Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x)),
                shippingAmount: order.OrderItems.Sum(OrderItemPricing.PaidShippingAmount));
        }
    }

    private async Task<(CancellationRequest, Order)> GetRequestWithOrderAsync(
        int cancelRequestId)
    {
        var cancelRequest =
            await _cancelRequestRepository.GetByIdAsync(cancelRequestId)
            ?? throw new NotFoundException("Không tìm thấy cancel request.");

        var order =
            await _orderRepository.GetWithFulfillmentAsync(cancelRequest.OrderId)
            ?? throw new NotFoundException("Không tìm thấy order.");

        return (cancelRequest, order);
    }

    private static List<OrderWarehouseShipment> GetShipments(Order order)
    {
        return order.OrderWarehouses
            .SelectMany(x => x.Shipments)
            .ToList();
    }


}

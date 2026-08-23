using AutoMapper;
using es;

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

    public async Task CancelOrderRequestAsync(int orderId, CancelOrderRequestDto dto)
    {
        int userId = _currentUserService.UserId;
        var order = await _orderRepository.GetByIDAsync(orderId);
        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);
        if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
        if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
        var orderItems = await _orderItemRepository.GetOrderItemsByOrderIdAsync(orderId);
        if (!orderItems.Any()) throw new NotFoundException("không tìm thấy sản phẩm trong order của khách hàng.");
        if (order.OrderState == OrderStatus.Delivered) throw new BadRequestException("Hàng đã được giao đến bạn, không thể hủy đơn. Nếu hàng có vấn đề, vui lòng yêu cầu trả hàng. Xin cảm ơn khách yêu ạ.");
        if (order.OrderState == OrderStatus.Pending && payment.PaymentStatus != PaymentStatus.Paid) await _orderService.DeleteOrderByOrderEntityAsync(order);
        else
        {
            if (dto.Reason == CancellationReasons.Other && String.IsNullOrEmpty(dto.Content)) throw new BadRequestException("Cần điền lý do hủy.");
            var cancelRequest = _mapper.Map<CancellationRequest>(dto);
            cancelRequest.OrderId = orderId;
            cancelRequest.UserID = userId;
            cancelRequest.RequestedAt = DateTime.UtcNow;
            cancelRequest.CancellationRequestState = CancellationRequestStates.Pending;
            await _cancelRequestRepository.AddAsync(cancelRequest);
            await _unitOfWork.SaveChangesAsync();
        }


    }

    //admin approve cancel request
    public async Task ApproveCancelRequest(int cancelRequestId)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var cancelRequest = await _cancelRequestRepository.GetByIDAsync(cancelRequestId);
            if (cancelRequest == null) throw new NotFoundException("Không tìm thấy cancel request này.");
            var order = await _orderRepository.GetByIDAsync(cancelRequest.OrderId);
            if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng yêu cầu hủy.");
            cancelRequest.CancellationRequestState = CancellationRequestStates.Approved;
            var payment = await _paymentRepository.GetPaymentByOrderId(order.OrderID);
            if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
            await _orderService.DeleteOrderByOrderEntityAsync(order);
            var shipments = await _shipmentRepository.GetByOrderId(cancelRequest.OrderId);
            if (shipments == null) throw new NotFoundException("không tìm thấy shipment.");
            if (!shipments.Any()) throw new NotFoundException("Không tìm thấy thông tin vận chuyển của đơn hàng.");
            shipments.ForEach(x =>
            {
                if (x.OrderId != cancelRequest.OrderId) throw new BadRequestException("thông tin vận chuyển của đơn hàng không đúng.");
                x.ShipmentStatus = ShipmentStatus.Cancelled;
            });

            if (payment.PaymentStatus == PaymentStatus.Paid) await _paymentService.Refund(order.UserID);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    //admin reject cancel request
    public async Task RejectCancelRequest(int cancelRequestId)
    {
        var cancelRequest = await _cancelRequestRepository.GetByIDAsync(cancelRequestId);
        if (cancelRequest == null) throw new NotFoundException("Không tìm thấy cancel request này.");
        if (cancelRequest.CancellationRequestState == CancellationRequestStates.Approved) throw new BadRequestException("Trạng thái yêu cầu hủy đã được đồng ý, không thể từ chối.");
        if (cancelRequest.CancellationRequestState == CancellationRequestStates.Rejected) throw new BadRequestException("Trạng thái yêu cầu hủy đã bị từ chối.");
        cancelRequest.CancellationRequestState = CancellationRequestStates.Rejected;
        await _unitOfWork.SaveChangesAsync();
    }


}
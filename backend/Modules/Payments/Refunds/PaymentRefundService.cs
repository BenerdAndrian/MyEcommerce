using es;

public class PaymentRefundDto
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public int OrderId { get; set; }
    public int? PaymentTransactionId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public PaymentRefundReason Reason { get; set; }
    public PaymentRefundStatus Status { get; set; }
    public string? ProviderReference { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int? CompletedByUserId { get; set; }
}

public class CompletePaymentRefundDto
{
    // Mã giao dịch hoàn tiền ở cổng merchant/provider (bắt buộc để đối chiếu)
    public string ProviderReference { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public interface IPaymentRefundService
{
    // Thêm nghĩa vụ hoàn tiền vào unit of work hiện tại (caller SaveChanges). false = đã có (idempotent).
    Task<bool> AddObligationAsync(
        Payment payment,
        PaymentTransaction? transaction,
        decimal amount,
        string currency,
        PaymentRefundReason reason,
        string idempotencyKey);

    Task<List<PaymentRefundDto>> GetAsync(PaymentRefundStatus? status, int take);

    Task<PaymentRefundDto> CompleteAsync(int refundId, CompletePaymentRefundDto dto, CancellationToken cancellationToken = default);
}

public class PaymentRefundService : IPaymentRefundService
{
    private const int MaxTake = 200;

    private readonly IBaseRepository<PaymentRefund> _refundRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public PaymentRefundService(
        IBaseRepository<PaymentRefund> refundRepository,
        IPaymentRepository paymentRepository,
        IPaymentTransactionRepository paymentTransactionRepository,
        IOrderRepository orderRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _refundRepository = refundRepository;
        _paymentRepository = paymentRepository;
        _paymentTransactionRepository = paymentTransactionRepository;
        _orderRepository = orderRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    public async Task<bool> AddObligationAsync(
        Payment payment,
        PaymentTransaction? transaction,
        decimal amount,
        string currency,
        PaymentRefundReason reason,
        string idempotencyKey)
    {
        if (amount <= 0)
            return false;

        var existing = await _refundRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == idempotencyKey));
        if (existing.Count > 0)
            return false;

        await _refundRepository.AddAsync(new PaymentRefund
        {
            Payment = payment,
            OrderId = payment.OrderId,
            PaymentTransaction = transaction,
            Amount = amount,
            Currency = currency,
            Reason = reason,
            Status = PaymentRefundStatus.Pending,
            IdempotencyKey = idempotencyKey,
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
        });

        return true;
    }

    public async Task<List<PaymentRefundDto>> GetAsync(PaymentRefundStatus? status, int take)
    {
        var refunds = await _refundRepository.GetAllAsync(q => q
            .Where(x => status == null || x.Status == status)
            .OrderBy(x => x.Status)
            .ThenBy(x => x.CreatedAt)
            .Take(Math.Clamp(take, 1, MaxTake)));

        return refunds.Select(ToDto).ToList();
    }

    // Admin đã hoàn tiền ở cổng merchant: chốt nghĩa vụ + trạng thái Refunded tương ứng
    public async Task<PaymentRefundDto> CompleteAsync(
        int refundId,
        CompletePaymentRefundDto dto,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.ProviderReference))
            throw new BadRequestException("Phải nhập mã giao dịch hoàn tiền.");

        var refund = await _refundRepository.GetByIdAsync(refundId)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu hoàn tiền.");

        if (refund.Status != PaymentRefundStatus.Pending)
            throw new ConflictException("Yêu cầu hoàn tiền đã được xử lý.");

        refund.Status = PaymentRefundStatus.Completed;
        refund.ProviderReference = dto.ProviderReference.Trim();
        refund.Note = dto.Note;
        refund.CompletedAt = _timeProvider.GetUtcNow().UtcDateTime;
        refund.CompletedByUserId = _currentUserService.UserId;

        if (refund.Reason is PaymentRefundReason.OrderCancelled or PaymentRefundReason.PaymentAfterCancellation)
        {
            // Hoàn toàn bộ tiền của đơn đã hủy
            var payment = await _paymentRepository.GetByIdAsync(refund.PaymentId);
            if (payment != null)
                payment.PaymentStatus = PaymentStatus.Refunded;

            var order = await _orderRepository.GetByIdAsync(refund.OrderId);
            if (order != null)
                order.PaymentStatus = PaymentStatus.Refunded;
        }

        if (refund.PaymentTransactionId != null)
        {
            var transaction = await _paymentTransactionRepository.GetByIdAsync(refund.PaymentTransactionId.Value);
            if (transaction != null)
                transaction.PaymentStatus = PaymentStatus.Refunded;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(refund);
    }

    private static PaymentRefundDto ToDto(PaymentRefund x) => new()
    {
        Id = x.Id,
        PaymentId = x.PaymentId,
        OrderId = x.OrderId,
        PaymentTransactionId = x.PaymentTransactionId,
        Amount = x.Amount,
        Currency = x.Currency,
        Reason = x.Reason,
        Status = x.Status,
        ProviderReference = x.ProviderReference,
        Note = x.Note,
        CreatedAt = x.CreatedAt,
        CompletedAt = x.CompletedAt,
        CompletedByUserId = x.CompletedByUserId
    };
}

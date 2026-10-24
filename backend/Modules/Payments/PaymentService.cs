using AutoMapper;
using es;

public class PaymentService : IPaymentService
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    public PaymentService(
        IPaymentRepository paymentRepository,IPaymentMethodRepository paymentMethodRepository,IPaymentTransactionRepository paymentTransactionRepository, IUnitOfWork unitOfWork,IMapper mapper)
    {
        _paymentRepository = paymentRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _paymentTransactionRepository =paymentTransactionRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<Payment> CreateAsync(CreatePaymentRequest request)
    {
        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(request.PaymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("Phương thức thanh toán ko tồn tại");

        var payment = new Payment
        {
            OrderId = request.OrderId,
            PaymentMethodId = request.PaymentMethodId,
            Amount = request.Amount,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _paymentRepository.AddAsync(payment);

        return payment;
    }

    // s15m: kèm phương thức thanh toán (trước đây không Include → paymentMethodName luôn null)
    // s15t: lọc + phân trang (PaymentQueryDto)
    public async Task<PagedResult<PaymentResultDto>> GetPaymentsAsync(PaymentQueryDto request)
    {
        var payments = await _paymentRepository.QueryAsync(request ?? new PaymentQueryDto());
        return _mapper.Map<PagedResult<PaymentResultDto>>(payments);
    }

    // s15t: Admin xem mọi phương thức (kể cả đang tắt) để bật / tắt
    public async Task<List<PaymentMethodAdminDto>> GetPaymentMethodsAsync() =>
        (await _paymentMethodRepository.GetAllAsync())
            .OrderBy(x => x.Id)
            .Select(x => new PaymentMethodAdminDto
            {
                PaymentMethodId = x.Id,
                Name = x.PaymentName,
                Code = x.PaymentCode,
                Type = x.PaymentMethodType,
                IsActive = x.isActive
            })
            .ToList();

    // s15m: lưu thật (trước đây chỉ đổi cờ trên entity, không SaveChanges → endpoint không có tác dụng)
    public async Task SwitchPaymentMethodStatusActive(int paymentMethodId)
    {
        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(paymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("Phương thức thanh toán không tồn tại.");
        if (paymentMethod.isActive) throw new BadRequestException("phương thức thanh toán hiện tại đang active.");

        paymentMethod.isActive = true;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task SwitchPaymentMethodStatusDeActive(int paymentMethodId)
    {
        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(paymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("Phương thức thanh toán không tồn tại.");

        paymentMethod.isActive = false;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<List<PaymentTransactionResultDto>> GetAllPaymentTransactionByPaymentId(int paymentId)
    {
        var payment = await _paymentRepository.GetByIdAsync(paymentId);
        if (payment == null) throw new NotFoundException("không tìm thấy thông tin thanh toán đơn.");
        var paymentTransactions = await _paymentTransactionRepository.GetByPaymentIdWithDetailsAsync(paymentId);
        return _mapper.Map<List<PaymentTransactionResultDto>>(paymentTransactions);
    }

    public async Task<PaymentMethods> ValidatePaymentMethodAsync(
        int paymentMethodId)
    {
        var paymentMethod =
            await _paymentMethodRepository.GetByIdAsync(paymentMethodId);

        if (paymentMethod == null)
            throw new NotFoundException("Phương thức thanh toán không tồn tại.");

        if (!paymentMethod.isActive)
            throw new BadRequestException("Phương thức thanh toán hiện không khả dụng.");

        return paymentMethod;
    }
}

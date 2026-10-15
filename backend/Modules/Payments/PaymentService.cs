using System.Text.Json;
using AutoMapper;
using es;

public class PaymentService : IPaymentService
{
    // private readonly ICollection<IPaymentProvider> _paymentProviders;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly ICurrentUserService _currentUserService;
    public PaymentService(
        // ICollection<IPaymentProvider> paymentProviders,
        IPaymentRepository paymentRepository,IPaymentMethodRepository paymentMethodRepository,IPaymentTransactionRepository paymentTransactionRepository, IUnitOfWork unitOfWork,IMapper mapper, ICurrentUserService currentUserService)
    {
      
        _paymentRepository = paymentRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _paymentTransactionRepository =paymentTransactionRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _currentUserService = currentUserService;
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
    //Tạo một instance provider phù hợp với phương thức người dùng lựa chọn và gọi 
    // public async Task<PaymentCreationResult> InitiatePaymentAsync(int paymentId)
    // {
    //     var payment = await _paymentRepository.GetByIdAsync(paymentId);
    //     if (payment == null) throw new NotFoundException("trạng thái thanh toán đơn hàng ko tồn tại.");
    //     var paymentMethod = await _paymentMethodRepository.GetByIdAsync(payment?.PaymentMethodId);
    //     if (paymentMethod == null) throw new NotFoundException("không tìm thấy phương thức thanh toán.");
    //     if (paymentMethod.PaymentCode == "COD") return new PaymentCreationResult
    //     {
    //         Success = true
    //     };

    //     // var paymentProvider = _paymentProviders.FirstOrDefault(x => x.PaymentCode == paymentMethod.PaymentCode);
    //     // if (paymentProvider == null) throw new NotFoundException("Không tìm thấy phương thức thanh toán hợp lệ.");
    //     //tạo url tương ứng với thông tin thanh toán và phương thức thanh toán.
    //     return await paymentProvider.CreatePaymentAsync(payment);
    // }

    // public async Task HandleCallbackAsync(MockPaymentCallbackRequest request)
    // {
    //     var payment = await _paymentRepository.GetPaymentByTransactionId(request.transactionId);
    //     if (payment == null) throw new NotFoundException("không tìm thấy payment.");
    //     // verify transaction
    //     // verify amount
    //     // verify signature
    //     // verify status
    //     if (request.Status == "SUCCESS")
    //     {
    //         payment.PaymentStatus = PaymentStatus.Paid;
    //         payment.PaidAt = DateTime.UtcNow;
    //     }

    //     await _unitOfWork.SaveChangesAsync();
    // }

    public async Task ExecutePayment()
    {

    }

    public async Task Refund(int userId)
    {
        //
    }

    public async Task<List<PaymentResultDto>> GetPaymentsAsync()
    {
        var payments = await _paymentRepository.GetAllAsync();
        return _mapper.Map<List<PaymentResultDto>>(payments);
    }

    public async Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId)
    {
        var payment = await _paymentRepository.GetByIdAsync(paymentId);
        // Payment của khách khác trả cùng 404 như không tồn tại (không lộ id/phương thức thanh toán)
        if (payment == null || !await _paymentRepository.IsOwnedByUserAsync(paymentId, _currentUserService.UserId))
            throw new NotFoundException("không tìm thấy thông tin thanh toán đơn.");
        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(paymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("Không tìm thấy thông tin phương thức thanh toán.");
        if (payment.PaymentMethodId != paymentMethod.Id) throw new BadRequestException("thông tin phương thức thanh toán không giống trong thông tin payment.");
        await _paymentRepository.UpdateOrderPaymentMethod(paymentId, paymentMethodId);

    }

    public async Task SwitchPaymentMethodStatusActive(int paymentMethodId)
    {
        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(paymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("không tìm thấy thông tin thanh toán đơn.");
        if (paymentMethod?.isActive == true) throw new BadRequestException("phương thức thanh toán hiện tại đang active.");

        await _paymentMethodRepository.ActivatePaymentMethodByPaymentMethodId(paymentMethodId);
    }

    public async Task SwitchPaymentMethodStatusDeActive(int paymentMethodId)
    {
        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(paymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("không tìm thấy thông tin thanh toán đơn.");
        await _paymentMethodRepository.DeActivatePaymentMethodByPaymentMethodId(paymentMethodId);
    }

    public async Task<List<PaymentTransactionResultDto>> GetAllPaymentTransactionByPaymentId(int paymentId)
    {
        var paymentMethod = await _paymentRepository.GetByIdAsync(paymentId);
        if (paymentMethod == null) throw new NotFoundException("không tìm thấy thông tin thanh toán đơn.");
        var paymentTransactions = await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(paymentId);
        return _mapper.Map<List<PaymentTransactionResultDto>>(paymentTransactions);
    }
  public async Task<List<PaymentChange>>
    CheckoutReconcile(
        PaymentReconcileInput input)
{
    var paymentMethod =
        await _paymentMethodRepository
            .GetForCheckoutReconcileAsync(
                input.PaymentMethodId);

    if (paymentMethod is null)
    {
        return
        [
            new PaymentChange
            {
                Type =
                    PaymentChangeType.NotFound,

                PaymentMethodId =
                    input.PaymentMethodId,

                OldValue =
                    JsonSerializer.Serialize(input),

                Message =
                    "Payment method no longer exists."
            }
        ];
    }

    if (!paymentMethod.isActive)
    {
        return
        [
            new PaymentChange
            {
                Type =
                    PaymentChangeType.Inactive,

                PaymentMethodId =
                    paymentMethod.Id,

                OldValue =
                    JsonSerializer.Serialize(input),

                NewValue =
                    "Inactive",

                Message =
                    "Payment method is no longer active."
            }
        ];
    }

    var changes =
        new List<PaymentChange>();

    if (!string.Equals(
            input.PaymentName,
            paymentMethod.PaymentName,
            StringComparison.Ordinal))
    {
        changes.Add(new PaymentChange
        {
            Type =
                PaymentChangeType.DataChanged,

            PaymentMethodId =
                paymentMethod.Id,

            OldValue =
                input.PaymentName,

            NewValue =
                paymentMethod.PaymentName,

            Message =
                "Payment method name has changed."
        });
    }

    if (!string.Equals(
            input.PaymentCode,
            paymentMethod.PaymentCode,
            StringComparison.Ordinal))
    {
        changes.Add(new PaymentChange
        {
            Type =
                PaymentChangeType.DataChanged,

            PaymentMethodId =
                paymentMethod.Id,

            OldValue =
                input.PaymentCode,

            NewValue =
                paymentMethod.PaymentCode,

            Message =
                "Payment method code has changed."
        });
    }

    if (input.IsOnline != (paymentMethod.PaymentMethodType == PaymentMethodType.Online))
    {
        changes.Add(new PaymentChange
        {
            Type =
                PaymentChangeType.DataChanged,

            PaymentMethodId =
                paymentMethod.Id,

            OldValue =
                input.IsOnline.ToString(),

            NewValue =
                (paymentMethod.PaymentMethodType == PaymentMethodType.Online).ToString(),

            Message =
                "Payment method type has changed."
        });
    }

    return changes;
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

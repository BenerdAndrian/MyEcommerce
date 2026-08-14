using es;

public class PaymentService : IPaymentService
{
    private readonly ICollection<IPaymentProvider> _paymentProviders;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IUnitOfWork _unitOfWork;
    public PaymentService(ICollection<IPaymentProvider> paymentProviders)
    {
        _paymentProviders = paymentProviders;
    }

    public async Task<Payment> CreateAsync(CreatePaymentRequest request)
    {
        var paymentMethod = await _paymentMethodRepository.GetByIDAsync(request.PaymentMethodId);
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
    public async Task<PaymentCreationResult> InitiatePaymentAsync(int paymentId)
    {
        var payment = await _paymentRepository.GetByIDAsync(paymentId);
        if (payment == null) throw new NotFoundException("trạng thái thanh toán đơn hàng ko tồn tại.");
        var paymentMethod = await _paymentMethodRepository.GetByIDAsync(payment?.PaymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("không tìm thấy phương thức thanh toán.");
        if (paymentMethod.PaymentCode == "COD") return new PaymentCreationResult
        {
            Success = true
        };

        var paymentProvider = _paymentProviders.FirstOrDefault(x => x.PaymentCode == paymentMethod.PaymentCode);
        if (paymentProvider == null) throw new NotFoundException("Không tìm thấy phương thức thanh toán hợp lệ.");
        //tạo url tương ứng với thông tin thanh toán và phương thức thanh toán.
        return await paymentProvider.CreatePaymentAsync(payment);
    }

    public async Task HandleCallbackAsync(MockPaymentCallbackRequest request)
    {
        var payment = await _paymentRepository.GetPaymentByTransactionId(request.transactionId);
        if (payment == null) throw new NotFoundException("không tìm thấy payment.");
        // verify transaction
        // verify amount
        // verify signature
        // verify status
        if (request.Status == "SUCCESS")
        {
            payment.PaymentStatus = PaymentStatus.Paid;
            payment.PaidAt = DateTime.UtcNow;
        }

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ExecutePayment()
    {

    }

    public async Task Refund(int userId)
    {
        //
    }
}
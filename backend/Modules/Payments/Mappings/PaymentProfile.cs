using AutoMapper;
using es;

public class PaymentProfile : Profile
{
    public PaymentProfile()
    {
        CreateMap<Payment, PaymentResultDto>()
            .ForMember(x => x.PaymentId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.PaymentMethodName, opt => opt.MapFrom(x => x.PaymentMethods.PaymentName));

        CreateMap<PaymentTransaction, PaymentTransactionResultDto>()
            .ForMember(x => x.PaymentTransactionId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.OrderId, opt => opt.MapFrom(x => x.Payment.OrderId))
            .ForMember(x => x.PaymentMethodId, opt => opt.MapFrom(x => x.Payment.PaymentMethodId))
            .ForMember(x => x.PaymentMethodName, opt => opt.MapFrom(x => x.Payment.PaymentMethods.PaymentName));
    }
}

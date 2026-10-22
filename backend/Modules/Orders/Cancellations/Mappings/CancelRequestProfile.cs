using AutoMapper;
using es;

public class CancelRequestProfile : Profile
{
    public CancelRequestProfile()
    {
        CreateMap<CancelOrderRequestDto, CancellationRequest>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.UserID, opt => opt.Ignore())
            .ForMember(x => x.User, opt => opt.Ignore())
            .ForMember(x => x.OrderId, opt => opt.Ignore())
            .ForMember(x => x.Order, opt => opt.Ignore())
            .ForMember(x => x.CancellationRequestState, opt => opt.Ignore())
            .ForMember(x => x.RequestedAt, opt => opt.Ignore())
            // s15k: chỉ Admin ghi khi từ chối
            .ForMember(x => x.RejectReason, opt => opt.Ignore())
            .ForMember(x => x.RejectedAt, opt => opt.Ignore());

        CreateMap<CancellationRequest, CancelRequestResponseDto>()
            .ForMember(x => x.CancellationRequestId, opt => opt.MapFrom(x => x.Id));
    }
}

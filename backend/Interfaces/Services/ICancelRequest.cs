public interface ICancelRequestService
{
    Task<List<CancelRequestResponseDto>> GetAllCancelRequestAsync();
    Task<List<CancelRequestResponseDto>> GetMyCancelRequests();
    Task<List<CancelRequestResponseDto>> GetAllCancelRequestByUserIdAsync(int userId);
    Task ApproveCancelRequest(int cancelRequestId);
    Task RejectCancelRequest(int cancelRequestId);
    Task CancelOrderRequestAsync(int orderId, CancelOrderRequestDto dto);

}
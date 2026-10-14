public interface ICancelRequestService
{
    Task<List<CancelRequestResponseDto>> GetAllCancelRequestAsync();
    Task<List<CancelRequestResponseDto>> GetMyCancelRequests();
    Task<List<CancelRequestResponseDto>> GetAllCancelRequestByUserIdAsync(int userId);
    // Admin void các label đã mua (bắt buộc trước khi duyệt nếu đã mua label)
    Task<VoidShippingPurchasesResult> VoidShippingPurchasesAsync(
        int cancelRequestId,
        CancellationToken cancellationToken);
    Task ApproveCancelRequest(int cancelRequestId);
    Task RejectCancelRequest(int cancelRequestId);
    Task CancelOrderRequestAsync(int orderId, CancelOrderRequestDto dto);

}
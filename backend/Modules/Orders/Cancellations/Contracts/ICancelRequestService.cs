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
    // Lý do bắt buộc: chọn mẫu (ReasonPurpose.CancelRequestReject) và/hoặc tự nhập
    Task RejectCancelRequest(int cancelRequestId, ReasonInput reason);
    Task CancelOrderRequestAsync(int orderId, CancelOrderRequestDto dto);

}
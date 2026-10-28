public interface IAfterSalesService
{
    // ============================================================
    // GET ALL AFTER-SALES
    // ============================================================

    Task<PagedResult<AfterSalesDto>> GetAllAfterSalesAsync(
        AfterSalesQueryDto request,
        CancellationToken cancellationToken);


    // ============================================================
    // GET MY AFTER-SALES
    // ============================================================

    Task<PagedResult<AfterSalesDto>> GetMyAfterSalesAsync(
        AfterSalesQueryDto request,
        CancellationToken cancellationToken);


    // ============================================================
    // GET AFTER-SALES DETAIL
    // ============================================================

    Task<AfterSaleDetailDto> GetAfterSalesByIdAsync(
        int afterSalesId,
        CancellationToken cancellationToken);


    // ============================================================
    // CREATE RETURN REQUEST
    // ============================================================

    Task<AfterSaleDetailDto> CreateReturnRequestAsync(
        ReturnRequestModel request,
        CancellationToken cancellationToken);


    // ============================================================
    // CREATE EXCHANGE REQUEST
    // ============================================================

    Task<AfterSaleDetailDto> CreateExchangeRequestAsync(
      ExchangeRequestModel request,
      CancellationToken cancellationToken);


    // ============================================================
    // CANCEL RETURN / EXCHANGE REQUEST
    // ============================================================

    Task CancelAfterSalesRequestAsync(
        int afterSalesId,
        CancellationToken cancellationToken);


    // ============================================================
    // APPROVE RETURN / EXCHANGE REQUEST
    // ============================================================

    Task<AfterSaleDetailDto> ApproveAfterSalesRequestAsync(
      int afterSalesId,
      CancellationToken cancellationToken);


    // ============================================================
    // REJECT RETURN / EXCHANGE REQUEST
    // ============================================================

    Task<AfterSaleDetailDto> RejectAfterSalesRequestAsync(
    int afterSalesId,
    ReasonInput reason,
    CancellationToken cancellationToken);

    // Kiểm định hàng trả về kho. Return đạt → ghi số lượng đã trả + nghĩa vụ hoàn tiền (refund ledger)
    Task<InspectionResultDto> ApproveInspection(int afterSaleId, string? note);
    // Hệ quả kiểm định đạt (kho + quầy R3), trong transaction của caller
    Task ApplyInspectionApprovedAsync(AfterSales afterSale, CancellationToken cancellationToken = default);
    // R3b: địa chỉ đã lưu của khách để nhận hàng đổi (khách tự chọn hoặc nhân viên quầy chọn thay, ownerUserId = chủ yêu cầu)
    Task<AfterSaleDetailDto> SetReplacementDeliveryAddressAsync(int afterSaleId, int addressId, int? ownerUserId = null, CancellationToken cancellationToken = default);
    Task<InspectionResultDto> RejectInspection(int afterSaleId, string? note, InspectionReason reason);

    // Ghi bù nghĩa vụ hoàn cho return đã kiểm định đạt (idempotent)
    Task RefundToUser(int afterSaleId);

    // Hạn bàn giao hàng trả (policy 7.2): admin xử lý ngoại lệ
    Task<AfterSaleDetailDto> ExtendReturnHandoverAsync(int afterSalesId, int extraDays, string note, CancellationToken cancellationToken);
    Task<AfterSaleDetailDto> MarkReturnHandedOverAsync(int afterSalesId, DateTime handedOverAt, string note, CancellationToken cancellationToken);
    Task<AfterSaleDetailDto> CloseNotReturnedAsync(int afterSalesId, string note, CancellationToken cancellationToken);
    Task<int> FlagOverdueReturnHandoversAsync(CancellationToken cancellationToken);
}
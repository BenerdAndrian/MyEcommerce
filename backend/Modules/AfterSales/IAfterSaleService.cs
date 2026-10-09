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
    CancellationToken cancellationToken);
}
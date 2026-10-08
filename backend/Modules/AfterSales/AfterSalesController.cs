using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InteractHub.Api.Controllers;

[ApiController]
[Route("api/after-sales")]
[Authorize]
public class AfterSalesController : ControllerBase
{
    private readonly IAfterSalesService _afterSalesService;

    public AfterSalesController(
        IAfterSalesService afterSalesService)
    {
        _afterSalesService = afterSalesService;
    }

    // ============================================================
    // GET ALL AFTER-SALES
    // Admin / Warehouse
    // ============================================================

    [HttpGet]
    [Authorize(Roles = "Admin,Warehouse")]
    public async Task<IActionResult> GetAllAfterSales(
        [FromQuery] AfterSalesQueryDto request,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.GetAllAfterSalesAsync(
                request,
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // GET MY AFTER-SALES
    // Customer
    // ============================================================

    [HttpGet("my")]
    public async Task<IActionResult> GetMyAfterSales(
        [FromQuery] AfterSalesQueryDto request,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.GetMyAfterSalesAsync(
                request,
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // GET AFTER-SALES DETAIL
    // Customer / Admin / Warehouse
    // ============================================================

    [HttpGet("{afterSalesId:int}")]
    public async Task<IActionResult> GetAfterSalesById(
        int afterSalesId,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.GetAfterSalesByIdAsync(
                afterSalesId,
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // CREATE RETURN REQUEST
    // Customer
    // ============================================================

    [HttpPost("returns")]
    public async Task<IActionResult> CreateReturnRequest(
        [FromBody] ReturnRequestModel request,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.CreateReturnRequestAsync(
                request,
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // CREATE EXCHANGE REQUEST
    // Customer
    // ============================================================

    [HttpPost("exchanges")]
    public async Task<IActionResult> CreateExchangeRequest(
        [FromBody] ExchangeRequestModel request,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.CreateExchangeRequestAsync(
                request,
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // CANCEL RETURN / EXCHANGE REQUEST
    // Customer
    // ============================================================

    [HttpPut("{afterSalesId:int}/cancel")]
    public async Task<IActionResult> CancelAfterSalesRequest(
        int afterSalesId,
        CancellationToken cancellationToken)
    {

        await _afterSalesService.CancelAfterSalesRequestAsync(
            afterSalesId,
            cancellationToken);

        return Ok();
    }

    // ============================================================
    // APPROVE RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    [HttpPut("{afterSalesId:int}/approve")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ApproveAfterSalesRequest(
        int afterSalesId,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.ApproveAfterSalesRequestAsync(
                afterSalesId,
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // REJECT RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    [HttpPut("{afterSalesId:int}/reject")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RejectAfterSalesRequest(
        int afterSalesId,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.RejectAfterSalesRequestAsync(
                afterSalesId,

                cancellationToken);

        return Ok(result);
    }
}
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

    // ============================================================
    // INSPECTION (hàng trả đã về kho)
    // Admin / Warehouse
    // ============================================================

    [HttpPost("{afterSalesId:int}/inspection/approve")]
    [Authorize(Roles = "Admin,Warehouse")]
    public async Task<IActionResult> ApproveInspection(
        int afterSalesId,
        [FromBody] InspectionNoteDto? dto)
    {
        return Ok(await _afterSalesService.ApproveInspection(afterSalesId, dto?.Note));
    }

    [HttpPost("{afterSalesId:int}/inspection/reject")]
    [Authorize(Roles = "Admin,Warehouse")]
    public async Task<IActionResult> RejectInspection(
        int afterSalesId,
        [FromBody] RejectInspectionDto dto)
    {
        return Ok(await _afterSalesService.RejectInspection(afterSalesId, dto.Note, dto.Reason));
    }

    // Ghi bù nghĩa vụ hoàn tiền (idempotent); tiền đi qua api/admin/payment-refunds
    [HttpPost("{afterSalesId:int}/refund-obligation")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateRefundObligation(int afterSalesId)
    {
        await _afterSalesService.RefundToUser(afterSalesId);
        return NoContent();
    }

    // ============================================================
    // RETURN HANDOVER DEADLINE EXCEPTIONS
    // Admin
    // ============================================================

    [HttpPost("{afterSalesId:int}/handover/extend")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ExtendReturnHandover(
        int afterSalesId,
        [FromBody] ExtendReturnHandoverDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _afterSalesService.ExtendReturnHandoverAsync(afterSalesId, dto.ExtraDays, dto.Note, cancellationToken));
    }

    [HttpPost("{afterSalesId:int}/handover/confirm")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> MarkReturnHandedOver(
        int afterSalesId,
        [FromBody] MarkReturnHandedOverDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _afterSalesService.MarkReturnHandedOverAsync(afterSalesId, dto.HandedOverAt, dto.Note, cancellationToken));
    }

    [HttpPost("{afterSalesId:int}/close-not-returned")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CloseNotReturned(
        int afterSalesId,
        [FromBody] AfterSaleResolutionNoteDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _afterSalesService.CloseNotReturnedAsync(afterSalesId, dto.Note, cancellationToken));
    }
}

public class ExtendReturnHandoverDto
{
    [System.ComponentModel.DataAnnotations.Range(1, 30)]
    public int ExtraDays { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(500, MinimumLength = 3)]
    public string Note { get; set; } = null!;
}

public class MarkReturnHandedOverDto
{
    public DateTime HandedOverAt { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(500, MinimumLength = 3)]
    public string Note { get; set; } = null!;
}

public class AfterSaleResolutionNoteDto
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(500, MinimumLength = 3)]
    public string Note { get; set; } = null!;
}
public class InspectionNoteDto
{
    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Note { get; set; }
}

public class RejectInspectionDto
{
    public InspectionReason Reason { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Note { get; set; }
}

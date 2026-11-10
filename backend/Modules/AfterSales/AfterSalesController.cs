using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InteractHub.Api.Controllers;

[ApiController]
[Route("api/after-sales")]
[Authorize]
public class AfterSalesController : ControllerBase
{
    private readonly IAfterSalesService _afterSalesService;
    private readonly IAfterSaleLogisticsService _logistics;
    private readonly IOnlinePaymentService _onlinePayments;

    public AfterSalesController(
        IAfterSalesService afterSalesService,
        IAfterSaleLogisticsService logistics,
        IOnlinePaymentService onlinePayments)
    {
        _afterSalesService = afterSalesService;
        _logistics = logistics;
        _onlinePayments = onlinePayments;
    }

    // ============================================================
    // GET ALL AFTER-SALES
    // Admin / Warehouse
    // ============================================================

    [HttpGet]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<PagedResult<AfterSalesDto>>(StatusCodes.Status200OK)]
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
    [ProducesResponseType<PagedResult<AfterSalesDto>>(StatusCodes.Status200OK)]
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
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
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
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateReturnRequest(
        // multipart/form-data: trường của request + ImageFiles (ảnh minh chứng); JSON không mang được file (user, s13)
        [FromForm] ReturnRequestModel request,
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
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateExchangeRequest(
        [FromForm] ExchangeRequestModel request,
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
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> CancelAfterSalesRequest(
        int afterSalesId,
        CancellationToken cancellationToken)
    {

        await _afterSalesService.CancelAfterSalesRequestAsync(
            afterSalesId,
            cancellationToken);

        return Ok();
    }

    // R3b: khách chọn địa chỉ đã lưu để nhận hàng đổi (mang tới cửa hàng không cần nhập lúc tạo); chỉ khi hàng đổi chưa đi
    [HttpPut("{afterSalesId:int}/delivery-address")]
    [Authorize(Roles = "Customer")]
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetDeliveryAddress(int afterSalesId, [FromBody] AfterSaleDeliveryAddressDto dto, CancellationToken cancellationToken) =>
        Ok(await _afterSalesService.SetReplacementDeliveryAddressAsync(afterSalesId, dto.AddressId, null, cancellationToken));

    // 2026-11-01 (CM7): khách tự gửi hàng trả (ReturnMethod.SelfShip) — khai hãng + mã vận đơn sau khi được duyệt (ghi đã bàn giao)
    [HttpPut("{afterSalesId:int}/self-ship")]
    [Authorize(Roles = "Customer")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SubmitSelfShip(int afterSalesId, [FromBody] SelfShipSubmitDto dto, CancellationToken cancellationToken) =>
        Ok(await _logistics.SubmitSelfShipAsync(afterSalesId, dto, cancellationToken));

    // ============================================================
    // APPROVE RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    [HttpPut("{afterSalesId:int}/approve")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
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
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectAfterSalesRequest(
        int afterSalesId,
        [FromBody] AfterSaleRejectDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _afterSalesService.RejectAfterSalesRequestAsync(
                afterSalesId,
                new ReasonInput(dto.ReasonTemplateId, dto.Note),
                cancellationToken);

        return Ok(result);
    }

    // ============================================================
    // INSPECTION (hàng trả đã về kho)
    // Admin / Warehouse
    // ============================================================

    [HttpPost("{afterSalesId:int}/inspection/approve")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<InspectionResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveInspection(
        int afterSalesId,
        [FromBody] InspectionNoteDto? dto)
    {
        return Ok(await _afterSalesService.ApproveInspection(afterSalesId, dto?.Note));
    }

    [HttpPost("{afterSalesId:int}/inspection/reject")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<InspectionResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectInspection(
        int afterSalesId,
        [FromBody] RejectInspectionDto dto)
    {
        return Ok(await _afterSalesService.RejectInspection(afterSalesId, dto.Note, dto.Reason));
    }

    // Ghi bù nghĩa vụ hoàn tiền (idempotent); tiền đi qua api/admin/payment-refunds
    [HttpPost("{afterSalesId:int}/refund-obligation")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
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
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExtendReturnHandover(
        int afterSalesId,
        [FromBody] ExtendReturnHandoverDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _afterSalesService.ExtendReturnHandoverAsync(afterSalesId, dto.ExtraDays, dto.Note, cancellationToken));
    }

    [HttpPost("{afterSalesId:int}/handover/confirm")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkReturnHandedOver(
        int afterSalesId,
        [FromBody] MarkReturnHandedOverDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _afterSalesService.MarkReturnHandedOverAsync(afterSalesId, dto.HandedOverAt, dto.Note, cancellationToken));
    }

    [HttpPost("{afterSalesId:int}/close-not-returned")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<AfterSaleDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CloseNotReturned(
        int afterSalesId,
        [FromBody] AfterSaleResolutionNoteDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _afterSalesService.CloseNotReturnedAsync(afterSalesId, dto.Note, cancellationToken));
    }

    // ============================================================
    // LOGISTICS (return / exchange / send back)
    // Rate, chọn rate, mua label, đối soát: endpoint packing của shipment
    // (api/warehouse/orders/{orderId}/warehouses/{warehouseId}/packing/shipments/{shipmentId}/...)
    // ============================================================

    // Khách xem yêu cầu của mình; admin/kho xem tất cả
    [HttpGet("{afterSalesId:int}/logistics")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLogistics(int afterSalesId, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.GetAsync(afterSalesId, cancellationToken));
    }

    // Tạo vận đơn trả hàng (chọn kho nhận, ước tính kiện); idempotent
    [HttpPost("{afterSalesId:int}/return-shipment")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PrepareReturnShipment(int afterSalesId, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.PrepareReturnShipmentAsync(afterSalesId, cancellationToken));
    }

    // Kho xác nhận đã nhận hàng trả (điều kiện kiểm định); idempotent
    [HttpPost("{afterSalesId:int}/return/receive")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReceiveReturn(
        int afterSalesId,
        [FromBody] InspectionNoteDto? dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _logistics.ReceiveReturnAsync(afterSalesId, dto?.Note, cancellationToken));
    }

    // Giá chốt: nhãn hàng đổi vượt ngưỡng an toàn → Admin duyệt mua tới MaxLabelCost (shop chịu phần vượt, có lý do)
    [HttpPost("{afterSalesId:int}/shipments/{shipmentId:int}/shipping-variance/approve")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveShippingVariance(int afterSalesId, int shipmentId, [FromBody] ApproveShippingVarianceDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _logistics.ApproveShippingVarianceAsync(afterSalesId, shipmentId, dto, cancellationToken));
    }

    // Sổ chênh lệch phí ship đổi hàng: tổng + từng dòng trong khoảng thời gian (báo cáo cho shop)
    [HttpGet("shipping-variances")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<ShippingVarianceReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShippingVariances([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.GetShippingVarianceReportAsync(from, to, cancellationToken));
    }

    // Hàng đổi: giữ tồn + tạo vận đơn (sau khi chênh lệch giá đã xử lý); idempotent
    [HttpPost("{afterSalesId:int}/replacement-shipments")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateReplacementShipments(int afterSalesId, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.CreateReplacementShipmentsAsync(afterSalesId, cancellationToken));
    }

    // Kiểm định không đạt: báo lại phí ship nhận lại hàng (khi lần báo tự động thất bại)
    [HttpPost("{afterSalesId:int}/send-back/quote")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> QuoteSendBack(int afterSalesId, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.QuoteSendBackAsync(afterSalesId, cancellationToken));
    }

    // Khách đã trả phí ship: tạo vận đơn gửi trả hàng; idempotent
    [HttpPost("{afterSalesId:int}/send-back-shipment")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateSendBackShipment(int afterSalesId, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.CreateSendBackShipmentAsync(afterSalesId, cancellationToken));
    }

    [HttpPost("{afterSalesId:int}/shipments/{shipmentId:int}/void-label")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<AfterSaleLogisticsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VoidShipmentLabel(int afterSalesId, int shipmentId, CancellationToken cancellationToken)
    {
        return Ok(await _logistics.VoidShipmentLabelAsync(afterSalesId, shipmentId, cancellationToken));
    }

    // Khách thanh toán khoản thu after-sale (chênh lệch đổi hàng / phí ship nhận lại hàng) qua cổng thanh toán online
    [HttpPost("{afterSalesId:int}/payment-url")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.PaymentLink)]
    [Authorize(Roles = "Customer")]
    [ProducesResponseType<PaymentUrlDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreatePaymentUrl(int afterSalesId)
    {
        var url = await _onlinePayments.CreateAfterSalePaymentUrlAsync(
            afterSalesId,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty);

        return Ok(new PaymentUrlDto(url));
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

// s15k: từ chối đổi/trả — chọn mẫu lý do (ReasonPurpose.AfterSaleReject) và/hoặc tự nhập Note
public class AfterSaleRejectDto
{
    public int? ReasonTemplateId { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Note { get; set; }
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

public class AfterSaleDeliveryAddressDto
{
    public int AddressId { get; set; }
}

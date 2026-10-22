using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Đối tác (nhà cung cấp / xưởng) — Admin
[ApiController]
[Route("api/admin/partners")]
[Authorize(Roles = "Admin")]
public class PartnersController(IPartnerService partners) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Query([FromQuery] PartnerQueryDto query, CancellationToken ct) => Ok(await partners.QueryAsync(query, ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await partners.GetAsync(id, ct));

    [HttpPost]
    public async Task<IActionResult> Create(PartnerUpsertDto dto, CancellationToken ct) => Ok(await partners.CreateAsync(dto, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, PartnerUpsertDto dto, CancellationToken ct) => Ok(await partners.UpdateAsync(id, dto, ct));

    [HttpPatch("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, CancellationToken ct)
    {
        await partners.SetActiveAsync(id, true, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        await partners.SetActiveAsync(id, false, ct);
        return NoContent();
    }
}

// PO — Admin (có giá)
[ApiController]
[Route("api/admin/purchase-orders")]
[Authorize(Roles = "Admin")]
public class PurchaseOrdersController(IPurchaseOrderService orders) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Query([FromQuery] PurchaseOrderQueryDto query, CancellationToken ct) => Ok(await orders.QueryAsync(query, ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await orders.GetAsync(id, ct));

    [HttpPost]
    public async Task<IActionResult> Create(PurchaseOrderUpsertDto dto, CancellationToken ct) => Ok(await orders.CreateAsync(dto, ct));

    // Chỉ PO nháp
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, PurchaseOrderUpsertDto dto, CancellationToken ct) => Ok(await orders.UpdateDraftAsync(id, dto, ct));

    [HttpPost("{id:int}/issue")]
    public async Task<IActionResult> Issue(int id, CancellationToken ct) => Ok(await orders.IssueAsync(id, ct));

    [HttpPut("{id:int}/lines/{lineId:int}/ordered-quantity")]
    public async Task<IActionResult> ChangeOrderedQty(int id, int lineId, ChangeOrderedQtyDto dto, CancellationToken ct) =>
        Ok(await orders.ChangeOrderedQtyAsync(id, lineId, dto.OrderedQty, ct));

    [HttpPost("{id:int}/close")]
    public async Task<IActionResult> Close(int id, ReasonDto dto, CancellationToken ct) => Ok(await orders.CloseShortAsync(id, dto.Reason, ct));

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, ReasonDto dto, CancellationToken ct) => Ok(await orders.CancelAsync(id, dto.Reason, ct));

    // Thanh toán đối tác (P3a): ghi nhận, hủy khoản ghi nhầm, công nợ theo đối tác
    [HttpPost("{id:int}/payments")]
    public async Task<IActionResult> RecordPayment(int id, PartnerPaymentInputDto dto, CancellationToken ct) => Ok(await orders.RecordPaymentAsync(id, dto, ct));

    [HttpPost("payments/{paymentId:int}/void")]
    public async Task<IActionResult> VoidPayment(int paymentId, ReasonDto dto, CancellationToken ct) => Ok(await orders.VoidPaymentAsync(paymentId, dto.Reason, ct));

    // P5: PO dạng trang in (HTML; trình duyệt "In → PDF") và gửi email cho đối tác
    [HttpGet("{id:int}/document")]
    public async Task<IActionResult> Document(int id, CancellationToken ct) =>
        Content(await orders.RenderDocumentAsync(id, ct), "text/html; charset=utf-8");

    [HttpGet("{id:int}/document.pdf")]
    public async Task<IActionResult> DocumentPdf(int id, CancellationToken ct)
    {
        var (fileName, content) = await orders.RenderPdfAsync(id, ct);
        return File(content, "application/pdf", fileName);
    }

    [HttpPost("{id:int}/send")]
    public async Task<IActionResult> Send(int id, SendPurchaseOrderDto dto, CancellationToken ct) => Ok(await orders.SendToPartnerAsync(id, dto, ct));

    [HttpGet("{id:int}/dispatches")]
    public async Task<IActionResult> Dispatches(int id, CancellationToken ct) => Ok(await orders.ListDispatchesAsync(id, ct));

    [HttpGet("payables")]
    public async Task<IActionResult> Payables([FromQuery] int partnerId, CancellationToken ct) => Ok(await orders.GetPartnerPayablesAsync(partnerId, ct));

    // Phần giao dư của 1 dòng phiếu nhập
    [HttpPost("receipt-lines/{receiptLineId:int}/excess/approve")]
    public async Task<IActionResult> ApproveExcess(int receiptLineId, ReasonDto dto, CancellationToken ct) =>
        Ok(await orders.DecideExcessAsync(receiptLineId, true, dto.Reason, ct));

    [HttpPost("receipt-lines/{receiptLineId:int}/excess/reject")]
    public async Task<IActionResult> RejectExcess(int receiptLineId, ReasonDto dto, CancellationToken ct) =>
        Ok(await orders.DecideExcessAsync(receiptLineId, false, dto.Reason, ct));
}

// Nhận hàng — Admin hoặc Warehouse của kho nhận (Warehouse không thấy giá)
[ApiController]
[Route("api/warehouse/purchase-orders")]
[Authorize(Roles = "Admin,Warehouse")]
public class ReceivingController(IPurchaseOrderService orders) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Query([FromQuery] PurchaseOrderQueryDto query, CancellationToken ct) => Ok(await orders.QueryForReceivingAsync(query, ct));

    [HttpGet("incoming")]
    public async Task<IActionResult> Incoming([FromQuery] int? productVariantId, CancellationToken ct) => Ok(await orders.GetIncomingAsync(productVariantId, ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await orders.GetForReceivingAsync(id, ct));

    // P4: quét mã khi nhận hàng → dòng PO
    [HttpGet("{id:int}/lines/lookup")]
    public async Task<IActionResult> LookupLine(int id, [FromQuery] string? code, CancellationToken ct) => Ok(await orders.FindLineByCodeAsync(id, code, ct));

    [HttpPost("{id:int}/receipts")]
    public async Task<IActionResult> Receive(int id, CreateGoodsReceiptDto dto, CancellationToken ct) => Ok(await orders.CreateReceiptAsync(id, dto, ct));
}

// Chứng từ mua hàng (P3b) — chỉ Admin; file riêng tư, xem qua link tải có hạn
[ApiController]
[Route("api/admin/purchase-documents")]
[Authorize(Roles = "Admin")]
public class PurchaseDocumentsController(IPurchaseDocumentService documents) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Query([FromQuery] PurchaseDocumentQueryDto query, CancellationToken ct) => Ok(await documents.QueryAsync(query, ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await documents.GetAsync(id, ct));

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload([FromForm] PurchaseDocumentUploadDto dto, CancellationToken ct) => Ok(await documents.UploadAsync(dto, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, PurchaseDocumentInfoDto dto, CancellationToken ct) => Ok(await documents.UpdateAsync(id, dto, ct));

    [HttpGet("{id:int}/download-link")]
    public async Task<IActionResult> DownloadLink(int id, CancellationToken ct) => Ok(await documents.CreateDownloadLinkAsync(id, ct));

    [HttpPost("{id:int}/void")]
    public async Task<IActionResult> Void(int id, ReasonDto dto, CancellationToken ct) => Ok(await documents.VoidAsync(id, dto.Reason, ct));

    // Chỉ sau khi đã hủy
    [HttpDelete("{id:int}/file")]
    public async Task<IActionResult> DeleteFile(int id, CancellationToken ct) => Ok(await documents.DeleteFileAsync(id, ct));
}

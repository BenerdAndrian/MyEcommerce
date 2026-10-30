using System.ComponentModel.DataAnnotations;

// ---------- Đối tác ----------
public class PartnerUpsertDto
{
    [Required, StringLength(30)]
    public string Code { get; set; } = null!;

    [Required, StringLength(200)]
    public string Name { get; set; } = null!;

    // Supplier = 1, Manufacturer = 2, cả hai = 3
    public PartnerType PartnerType { get; set; } = PartnerType.Supplier;

    [StringLength(20)] public string? TaxCode { get; set; }
    [StringLength(100)] public string? ContactName { get; set; }
    [StringLength(20)] public string? Phone { get; set; }
    [StringLength(200), EmailAddress] public string? Email { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [Range(0, 365)] public int? PaymentTermsDays { get; set; }
    [StringLength(200)] public string? BankAccount { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

public class PartnerDto : PartnerUpsertDto
{
    public int PartnerId { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PartnerQueryDto
{
    public string? Search { get; set; }
    public PartnerType? Type { get; set; }
    public bool? IsActive { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

// ---------- PO (Admin, có giá) ----------
public class PurchaseOrderLineInputDto
{
    [Range(1, int.MaxValue)] public int ProductVariantId { get; set; }
    [StringLength(100)] public string? SupplierSku { get; set; }
    [StringLength(300)] public string? Description { get; set; }
    // Theo đơn vị gốc; bỏ trống khi đặt theo đơn vị mua (PurchaseUnitId + PurchaseQty, UnitPrice = giá 1 đơn vị mua)
    [Range(0, int.MaxValue)] public int OrderedQty { get; set; }
    // s15v F&B 1e-1 (FB4): đơn vị mua (api/variants/{id}/purchase-units)
    public int? PurchaseUnitId { get; set; }
    [Range(1, int.MaxValue)] public int? PurchaseQty { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal UnitPrice { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal DiscountAmount { get; set; }
    [Range(typeof(decimal), "0", "100")] public decimal TaxRate { get; set; }
}

public class PurchaseOrderUpsertDto
{
    [Range(1, int.MaxValue)] public int PartnerId { get; set; }
    public PurchaseKind Kind { get; set; } = PurchaseKind.Purchase;
    [Range(1, int.MaxValue)] public int WarehouseId { get; set; }
    // s15v (T7): đáp ứng yêu cầu bổ sung hàng đã duyệt của đúng kho nhận
    public int? ReplenishmentRequestId { get; set; }
    public DateTime? ExpectedAt { get; set; }
    [StringLength(500)] public string? PaymentTerms { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal OtherCosts { get; set; }
    public List<PurchaseOrderLineInputDto> Lines { get; set; } = [];
}

public class PurchaseOrderLineDto
{
    public int LineId { get; set; }
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string? Barcode { get; set; }
    public string ProductName { get; set; } = "";
    public string? SupplierSku { get; set; }
    public string? Description { get; set; }
    public int OrderedQty { get; set; }
    public int ReceivedQty { get; set; }
    public int RejectedQty { get; set; }
    public int RemainingQty { get; set; }
    // s15v F&B 1e-1: đặt theo đơn vị mua (null = đơn vị gốc); giá 1 đơn vị mua ẩn với kho như UnitPrice
    public int? PurchaseUnitId { get; set; }
    public string? PurchaseUnitName { get; set; }
    public int? PurchaseUnitFactor { get; set; }
    public int? PurchaseQty { get; set; }
    public decimal? PurchaseUnitPrice { get; set; }
    // null trong DTO cho Warehouse (quyết định 4: kho nhận không thấy giá)
    public decimal? UnitPrice { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal? TaxRate { get; set; }
    public decimal? LineTotal { get; set; }
}

public class GoodsReceiptLineDto
{
    public int ReceiptLineId { get; set; }
    public int PurchaseOrderLineId { get; set; }
    public int ProductVariantId { get; set; }
    public int DeliveredQty { get; set; }
    public int AcceptedQty { get; set; }
    public int RejectedQty { get; set; }
    public string? RejectReason { get; set; }
    public int ExcessQty { get; set; }
    public ExcessStatus ExcessStatus { get; set; }
    public string? ExcessDecisionReason { get; set; }
}

public class GoodsReceiptDto
{
    public int ReceiptId { get; set; }
    public int Number { get; set; }
    public string? DeliveryNoteNo { get; set; }
    public string? Note { get; set; }
    public int ReceivedByUserId { get; set; }
    public DateTime ReceivedAt { get; set; }
    public List<GoodsReceiptLineDto> Lines { get; set; } = [];
}

public class PurchaseOrderDto
{
    public int PurchaseOrderId { get; set; }
    public string Code { get; set; } = "";
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public PurchaseKind Kind { get; set; }
    public int WarehouseId { get; set; }
    public int? ReplenishmentRequestId { get; set; }
    public PurchaseOrderStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime? ExpectedAt { get; set; }
    public string Currency { get; set; } = "";
    public string? PaymentTerms { get; set; }
    public string? Note { get; set; }
    public string? CloseReason { get; set; }
    public DateTime? ClosedAt { get; set; }
    // null cho Warehouse
    public decimal? SubTotal { get; set; }
    public decimal? DiscountTotal { get; set; }
    public decimal? TaxTotal { get; set; }
    public decimal? OtherCosts { get; set; }
    public decimal? GrandTotal { get; set; }
    public bool HasPendingExcess { get; set; }
    public List<PurchaseOrderLineDto> Lines { get; set; } = [];
    public List<GoodsReceiptDto> Receipts { get; set; } = [];

    // P3a thanh toán đối tác — null / rỗng cho Warehouse (không thấy tiền)
    public decimal? AmountPaid { get; set; }
    public decimal? ReceivedValue { get; set; }
    public decimal? AmountDue { get; set; }
    // Công nợ phải trả (âm = đã ứng trước)
    public decimal? PayableBalance { get; set; }
    public PartnerPaymentState? PaymentState { get; set; }
    public List<PartnerPaymentDto> Payments { get; set; } = [];
}

public class PurchaseOrderQueryDto
{
    public PurchaseOrderStatus? Status { get; set; }
    public int? PartnerId { get; set; }
    public int? WarehouseId { get; set; }
    // Mã PO / tên đối tác
    public string? Search { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class ReasonDto
{
    [Required(ErrorMessage = "Cần nhập lý do."), StringLength(500)]
    public string Reason { get; set; } = null!;
}

public class ChangeOrderedQtyDto
{
    [Range(1, int.MaxValue)] public int OrderedQty { get; set; }
}

// ---------- Nhận hàng (Admin hoặc Warehouse của kho nhận) ----------
public class GoodsReceiptLineInputDto
{
    // Gửi id dòng PO, hoặc để 0 và gửi Code (mã quét: mã vạch / SKU của variant / mã hàng của đối tác) — P4
    [Range(0, int.MaxValue)] public int PurchaseOrderLineId { get; set; }
    [StringLength(100)] public string? Code { get; set; }
    [Range(0, int.MaxValue)] public int DeliveredQty { get; set; }
    [Range(0, int.MaxValue)] public int RejectedQty { get; set; }
    [StringLength(300)] public string? RejectReason { get; set; }
    // s15k: hoặc chọn mẫu lý do (ReasonPurpose.ReceiptLineReject)
    public int? RejectReasonTemplateId { get; set; }
    // F&B 3a: hạn sử dụng của lô (bắt buộc với sản phẩm theo hạn khi bật lô; không dùng lô thì bỏ qua)
    public DateTime? ExpiresAt { get; set; }
}

public class CreateGoodsReceiptDto
{
    // Khuyến nghị: client tạo 1 khóa / lần bấm "Xác nhận nhận hàng" để gửi lại không nhập 2 lần
    [StringLength(64)] public string? IdempotencyKey { get; set; }
    [StringLength(100)] public string? DeliveryNoteNo { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
    public List<GoodsReceiptLineInputDto> Lines { get; set; } = [];
}

// "Đang về": đặt − đã nhận của PO đang mở, theo variant × kho
public class IncomingStockDto
{
    public int ProductVariantId { get; set; }
    public int WarehouseId { get; set; }
    public int IncomingQty { get; set; }
    public DateTime? EarliestExpectedAt { get; set; }
}

// ---------- P3a: thanh toán đối tác (Admin) ----------
public class PartnerPaymentInputDto
{
    public PartnerPaymentKind Kind { get; set; } = PartnerPaymentKind.Partial;
    [Range(typeof(decimal), "0.01", "9999999999999999.99", ErrorMessage = "Số tiền phải lớn hơn 0.")]
    public decimal Amount { get; set; }
    // Bỏ trống = bây giờ
    public DateTime? PaidAt { get; set; }
    [StringLength(50)] public string? Method { get; set; }
    [StringLength(100)] public string? Reference { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

public class PartnerPaymentDto
{
    public int PaymentId { get; set; }
    public PartnerPaymentKind Kind { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidAt { get; set; }
    public string? Method { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
}

public class PartnerPayableLineDto
{
    public int PurchaseOrderId { get; set; }
    public string Code { get; set; } = "";
    public PurchaseOrderStatus Status { get; set; }
    public decimal AmountDue { get; set; }
    public decimal ReceivedValue { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal PayableBalance { get; set; }
    public PartnerPaymentState PaymentState { get; set; }
}

public class PartnerPayablesDto
{
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string Currency { get; set; } = "";
    // Σ công nợ các PO chưa hủy (âm = shop đang ứng trước cho đối tác)
    public decimal TotalPayable { get; set; }
    public List<PartnerPayableLineDto> PurchaseOrders { get; set; } = [];
}


// ---------- P3b: chứng từ mua hàng ----------
// Thông tin chứng từ (dùng cho tải lên và sửa)
public class PurchaseDocumentInfoDto
{
    // Bắt buộc khi không gắn PO; có PO thì lấy đối tác của PO (gửi kèm phải khớp)
    public int? PartnerId { get; set; }
    public int? PurchaseOrderId { get; set; }
    public PurchaseDocumentKind Kind { get; set; }
    [StringLength(20)] public string? Series { get; set; }
    [StringLength(50)] public string? Number { get; set; }
    public DateTime? IssuedAt { get; set; }
    public decimal? AmountBeforeTax { get; set; }
    public decimal? TaxAmount { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

// multipart/form-data
public class PurchaseDocumentUploadDto : PurchaseDocumentInfoDto
{
    public IFormFile? File { get; set; }
}

public class PurchaseDocumentQueryDto
{
    public int? PartnerId { get; set; }
    public int? PurchaseOrderId { get; set; }
    public PurchaseDocumentKind? Kind { get; set; }
    // Mặc định ẩn chứng từ đã hủy
    public bool IncludeVoided { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class PurchaseDocumentDto
{
    public int DocumentId { get; set; }
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public int? PurchaseOrderId { get; set; }
    public string? PurchaseOrderCode { get; set; }
    public PurchaseDocumentKind Kind { get; set; }
    public string Series { get; set; } = "";
    public string? Number { get; set; }
    public DateTime? IssuedAt { get; set; }
    public string? Currency { get; set; }
    public decimal? AmountBeforeTax { get; set; }
    public decimal? TaxAmount { get; set; }
    public string? Note { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public int UploadedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    // false sau khi file đã xóa khỏi kho (bản ghi vẫn giữ)
    public bool FileAvailable { get; set; }
}

public class DocumentDownloadLinkDto
{
    public string Url { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}

// ---------- P5: gửi PO ----------
public class SendPurchaseOrderDto
{
    // Bỏ trống = email của đối tác
    [StringLength(200)] public string? To { get; set; }
    // Lời nhắn đầu email (tùy chọn)
    [StringLength(2000)] public string? Message { get; set; }
    [StringLength(64)] public string? IdempotencyKey { get; set; }
}

public class PurchaseOrderDispatchDto
{
    public int DispatchId { get; set; }
    public int PurchaseOrderId { get; set; }
    public string To { get; set; } = "";
    public string Subject { get; set; } = "";
    public int PurchaseOrderVersion { get; set; }
    public PurchaseOrderDispatchStatus Status { get; set; }
    public string? Error { get; set; }
    public int SentByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

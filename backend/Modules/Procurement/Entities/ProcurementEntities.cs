using System.ComponentModel.DataAnnotations;

// Mua hàng / gia công (P1, user duyệt 2026-10-21, design/procurement.md). Một module chung cho nhà cung cấp và xưởng.

[Flags]
public enum PartnerType
{
    Supplier = 1,
    Manufacturer = 2
}

public enum PurchaseKind
{
    Purchase = 0,
    Manufacturing = 1
}

public enum PurchaseOrderStatus
{
    Draft = 0,
    Issued = 1,
    PartiallyReceived = 2,
    Received = 3,
    ClosedShort = 4,
    Cancelled = 5
}

// Phần giao vượt số đặt (quyết định 3): chưa ghi nhận cho tới khi Admin duyệt ngoại lệ / điều chỉnh PO
public enum ExcessStatus
{
    None = 0,
    Pending = 1,
    Approved = 2,
    Rejected = 3
}

public class Partner : BaseEntity
{
    [Required, StringLength(30)]
    public string Code { get; set; } = null!;

    [Required, StringLength(200)]
    public string Name { get; set; } = null!;

    public PartnerType PartnerType { get; set; }

    [StringLength(20)]
    public string? TaxCode { get; set; }

    [StringLength(100)]
    public string? ContactName { get; set; }

    [StringLength(20)]
    public string? Phone { get; set; }

    [StringLength(200)]
    public string? Email { get; set; }

    [StringLength(300)]
    public string? Address { get; set; }

    public int? PaymentTermsDays { get; set; }

    [StringLength(200)]
    public string? BankAccount { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    public bool IsActive { get; set; } = true;
}

public class PurchaseOrder : BaseEntity
{
    [Required, StringLength(30)]
    public string Code { get; set; } = null!;

    public int PartnerId { get; set; }
    public Partner Partner { get; set; } = null!;

    public PurchaseKind Kind { get; set; }

    // Kho nhận hàng
    public int WarehouseId { get; set; }

    // s15v (T7): yêu cầu bổ sung hàng mà PO này đáp ứng (kho nhận = kho xin)
    public int? ReplenishmentRequestId { get; set; }

    public PurchaseOrderStatus Status { get; set; }

    public DateTime? IssuedAt { get; set; }
    public DateTime? ExpectedAt { get; set; }

    [Required, StringLength(3)]
    public string Currency { get; set; } = null!;

    [StringLength(500)]
    public string? PaymentTerms { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    // Tổng tính bởi PurchaseOrderRules (một nơi), lưu để liệt kê / báo cáo không phải tính lại
    public decimal SubTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal OtherCosts { get; set; }
    public decimal GrandTotal { get; set; }

    [StringLength(500)]
    public string? CloseReason { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int? ClosedByUserId { get; set; }

    public int CreatedByUserId { get; set; }

    // Mọi thay đổi PO (sửa, nhận hàng, đóng) tăng Version: 2 thao tác đồng thời → 1 bên 409, không mất cập nhật
    [ConcurrencyCheck]
    public int Version { get; set; }

    public List<PurchaseOrderLine> Lines { get; set; } = [];
    public List<GoodsReceipt> Receipts { get; set; } = [];
    public List<PartnerPayment> Payments { get; set; } = [];
}

public class PurchaseOrderLine : Entity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public int ProductVariantId { get; set; }
    public ProductVariants ProductVariant { get; set; } = null!;

    [StringLength(100)]
    public string? SupplierSku { get; set; }

    [StringLength(300)]
    public string? Description { get; set; }

    public int OrderedQty { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    // % VAT, vd 8 hoặc 10
    public decimal TaxRate { get; set; }
    public decimal LineTotal { get; set; }

    // Đã ghi nhận vào kho (gồm phần vượt đã duyệt) / bị loại khi nhận
    public int ReceivedQty { get; set; }
    public int RejectedQty { get; set; }

    // s15v F&B 1e-1 (FB4): đặt theo đơn vị mua (bản chụp). Có giá trị → tiền dòng = PurchaseQty × PurchaseUnitPrice (chính xác),
    // OrderedQty = PurchaseQty × hệ số (nhận hàng / giá vốn theo đơn vị gốc), UnitPrice = giá gốc làm tròn (hiển thị). null = theo đơn vị gốc.
    public int? PurchaseUnitId { get; set; }
    [StringLength(PurchaseUnitRules.MaxNameLength)]
    public string? PurchaseUnitName { get; set; }
    public int? PurchaseUnitFactor { get; set; }
    public int? PurchaseQty { get; set; }
    public decimal? PurchaseUnitPrice { get; set; }
}

// Phiếu nhập (một đợt giao). Bất biến sau khi tạo, trừ quyết định về phần vượt.
public class GoodsReceipt : BaseEntity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    // Đợt 1, 2, 3… trong PO
    public int Number { get; set; }

    // Client gửi lại cùng khóa (mạng chập chờn, bấm 2 lần) → trả phiếu đã có, không nhập kho lần 2
    [StringLength(64)]
    public string? IdempotencyKey { get; set; }

    [StringLength(100)]
    public string? DeliveryNoteNo { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    public int ReceivedByUserId { get; set; }
    public DateTime ReceivedAt { get; set; }

    public List<GoodsReceiptLine> Lines { get; set; } = [];
}

public class GoodsReceiptLine : Entity
{
    public int GoodsReceiptId { get; set; }
    public GoodsReceipt GoodsReceipt { get; set; } = null!;

    public int PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine PurchaseOrderLine { get; set; } = null!;
    // F&B 3a: hạn sử dụng lô của đợt nhận (giữ tới lúc ghi tồn — kể cả phần vượt được duyệt sau)
    public DateTime? ExpiresAt { get; set; }

    public int DeliveredQty { get; set; }
    // Đạt, trong số còn được nhận → đã vào kho
    public int AcceptedQty { get; set; }
    public int RejectedQty { get; set; }

    [StringLength(300)]
    public string? RejectReason { get; set; }

    // Đạt nhưng vượt số đặt → chờ Admin quyết định
    public int ExcessQty { get; set; }
    public ExcessStatus ExcessStatus { get; set; }
    public int? ExcessDecidedByUserId { get; set; }
    public DateTime? ExcessDecidedAt { get; set; }

    [StringLength(500)]
    public string? ExcessDecisionReason { get; set; }
}

// ---------- P3a: thanh toán cho đối tác (chỉ ghi nhận; tiền chuyển ngoài hệ thống — quyết định user) ----------
public enum PartnerPaymentKind
{
    Deposit = 0,
    Partial = 1,
    Final = 2,
    // Đối tác hoàn lại tiền cho shop (trả dư, hàng thiếu…) — trừ vào số đã trả
    Refund = 3
}

public enum PartnerPaymentState
{
    Unpaid = 0,
    DepositPaid = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Overpaid = 4
}

public class PartnerPayment : Entity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public PartnerPaymentKind Kind { get; set; }

    // Luôn > 0; Refund trừ khi cộng dồn
    public decimal Amount { get; set; }

    public DateTime PaidAt { get; set; }

    [StringLength(50)]
    public string? Method { get; set; }

    // Mã giao dịch ngân hàng / số phiếu chi
    [StringLength(100)]
    public string? Reference { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }

    // Ghi nhầm → hủy (giữ dấu vết), không xóa / sửa số tiền
    public DateTime? VoidedAt { get; set; }
    public int? VoidedByUserId { get; set; }

    [StringLength(500)]
    public string? VoidReason { get; set; }
}


// ---------- P3b: chứng từ mua hàng (file riêng tư, chỉ Admin — quyết định user §12.6) ----------
public enum PurchaseDocumentKind
{
    Contract = 0,
    SupplierInvoice = 1,
    DeliveryNote = 2,
    QcReport = 3,
    Other = 4
}

public class PurchaseDocument : Entity
{
    // Luôn gắn đối tác; PO tùy chọn (hợp đồng khung không thuộc PO nào)
    public int PartnerId { get; set; }
    public Partner Partner { get; set; } = null!;

    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }

    public PurchaseDocumentKind Kind { get; set; }

    // Ký hiệu hóa đơn ("" nếu không có) + số chứng từ: không ghi trùng cùng đối tác / loại (index lọc chứng từ chưa hủy)
    [StringLength(20)]
    public string Series { get; set; } = "";

    [StringLength(50)]
    public string? Number { get; set; }

    public DateTime? IssuedAt { get; set; }

    [StringLength(3)]
    public string? Currency { get; set; }
    public decimal? AmountBeforeTax { get; set; }
    public decimal? TaxAmount { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    // File trên kho riêng tư (không lưu URL: link tải ký có hạn tạo lúc cần)
    [Required, StringLength(255)]
    public string FileName { get; set; } = null!;
    [Required, StringLength(100)]
    public string ContentType { get; set; } = null!;
    public long SizeBytes { get; set; }
    [Required, StringLength(255)]
    public string StoragePublicId { get; set; } = null!;
    [Required, StringLength(20)]
    public string StorageResourceType { get; set; } = null!;
    [Required, StringLength(20)]
    public string StorageDeliveryType { get; set; } = null!;

    public int UploadedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }

    // Ghi nhầm → hủy có lý do (giữ dấu vết); file chỉ xóa khỏi kho sau khi đã hủy (vd. tải nhầm file nhạy cảm)
    public DateTime? VoidedAt { get; set; }
    public int? VoidedByUserId { get; set; }
    [StringLength(500)]
    public string? VoidReason { get; set; }

    public DateTime? FileDeletedAt { get; set; }
    public int? FileDeletedByUserId { get; set; }
}

// ---------- P5: gửi PO cho đối tác (email HTML; phương án B design §3) ----------
public enum PurchaseOrderDispatchStatus
{
    // Đã giữ chỗ (claim) trước khi gọi nhà cung cấp email
    Sending = 0,
    Sent = 1,
    Failed = 2
}

public class PurchaseOrderDispatch : Entity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    [Required, StringLength(200)]
    public string To { get; set; } = null!;

    [Required, StringLength(300)]
    public string Subject { get; set; } = null!;

    // PO.Version lúc gửi: đối tác nhận bản nào (PO sửa số lượng sau đó → biết cần gửi lại)
    public int PurchaseOrderVersion { get; set; }

    public PurchaseOrderDispatchStatus Status { get; set; }

    [StringLength(500)]
    public string? Error { get; set; }

    // Bấm "Gửi" 2 lần / client gửi lại cùng khóa → 1 email
    [StringLength(64)]
    public string? IdempotencyKey { get; set; }

    public int SentByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

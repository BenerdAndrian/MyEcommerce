using System.ComponentModel.DataAnnotations;

// s15v F&B 1e-2: hợp đồng API phiếu mua nhanh
public class QuickPurchaseLineInputDto
{
    [Range(1, int.MaxValue)] public int ProductVariantId { get; set; }
    // Số lượng gốc; bỏ trống (0) khi nhập theo đơn vị mua (PurchaseUnitId + PurchaseQty)
    [Range(0, int.MaxValue)] public int Quantity { get; set; }
    public int? PurchaseUnitId { get; set; }
    [Range(1, int.MaxValue)] public int? PurchaseQty { get; set; }
    // Tiền đã trả cho cả dòng
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal Amount { get; set; }
    // F&B 3a: hạn sử dụng của lô (bắt buộc với sản phẩm theo hạn khi bật lô; không dùng lô thì bỏ qua)
    public DateTime? ExpiresAt { get; set; }
}

public class QuickPurchasePaymentInputDto
{
    public QuickPurchasePaymentSource Source { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal Amount { get; set; }
    // Drawer: ca đang mở của cửa hàng bán từ kho nhận
    public int? ShiftId { get; set; }
    // Transfer: mã giao dịch
    [StringLength(QuickPurchaseRules.MaxReferenceLength)] public string? Reference { get; set; }
    // Advance: tài khoản nhân viên, hoặc tên tự do (chỉ Admin)
    public int? AdvancerUserId { get; set; }
    [StringLength(QuickPurchaseRules.MaxAdvancerNameLength)] public string? AdvancerName { get; set; }
}

public class CreateQuickPurchaseDto
{
    [Required, StringLength(QuickPurchaseRules.MaxKeyLength)] public string IdempotencyKey { get; set; } = "";
    [StringLength(QuickPurchaseRules.MaxPlaceLength)] public string? Place { get; set; }
    [StringLength(QuickPurchaseRules.MaxNoteLength)] public string? Note { get; set; }
    public List<QuickPurchaseLineInputDto> Lines { get; set; } = [];
    public List<QuickPurchasePaymentInputDto> Payments { get; set; } = [];
}

public class ReviewQuickPurchaseDto
{
    public bool Approve { get; set; }
    // Bắt buộc khi không duyệt
    [StringLength(QuickPurchaseRules.MaxNoteLength)] public string? Note { get; set; }
}

public class QuickPurchaseQueryDto
{
    public int? WarehouseId { get; set; }
    public QuickPurchaseStatus? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}

public class QuickPurchaseLineDto
{
    public int LineId { get; set; }
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public int? PurchaseUnitId { get; set; }
    public string? PurchaseUnitName { get; set; }
    public int? PurchaseUnitFactor { get; set; }
    public int? PurchaseQty { get; set; }
    public decimal Amount { get; set; }
    public decimal UnitCost { get; set; }
}

public class QuickPurchasePaymentDto
{
    public int PaymentId { get; set; }
    public QuickPurchasePaymentSource Source { get; set; }
    public decimal Amount { get; set; }
    public int? ShiftId { get; set; }
    public int? CashMovementId { get; set; }
    public string? Reference { get; set; }
    public int? AdvancerUserId { get; set; }
    public string? AdvancerName { get; set; }
    public int? ExpenseAdvanceId { get; set; }
}

public class QuickPurchaseDto
{
    public int QuickPurchaseId { get; set; }
    public string Code { get; set; } = "";
    public int WarehouseId { get; set; }
    public string? Place { get; set; }
    public string? Note { get; set; }
    public string Currency { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public QuickPurchaseStatus Status { get; set; }
    public decimal ReviewThreshold { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public List<QuickPurchaseLineDto> Lines { get; set; } = [];
    public List<QuickPurchasePaymentDto> Payments { get; set; } = [];
}

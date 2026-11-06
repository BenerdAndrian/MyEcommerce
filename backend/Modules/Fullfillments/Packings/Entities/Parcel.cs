using System.ComponentModel.DataAnnotations.Schema;

[Table("Parcel")]
public class Parcel : Entity
{
    public int OrderWarehouseShipmentId { get; set; }

    public virtual OrderWarehouseShipment OrderWarehouseShipment
        { get; set; } = null!;

    public ParcelEstimateStatus ParcelEstimationStatus { get; set; }

    public string? Message { get; set; }

    public decimal ParcelWidth { get; set; }

    public decimal ParcelLength { get; set; }

    public decimal ParcelWeight { get; set; }

    public decimal ParcelHeight { get; set; }

    public bool IsOverSized { get; set; }

    public bool IsManuallyAdjusted { get; set; }
    public ParcelStatus Status{set;get;}
    // COD (design/cod.md): số tiền hãng thu hộ ở kiện này (mỗi kiện = một đơn của hãng), chốt ở lần mua vận đơn đầu
    // (mua lại sau void dùng lại số này); null = không thu hộ / chưa chốt
    public decimal? CodAmount { get; set; }
    // Đối soát tiền thu hộ (CodReconcile): hãng đã thu / đã chuyển về (số tiền) / cần kiểm tra (lệch tiền) / lần hỏi kế tiếp;
    // Admin xác nhận tay → ai + lý do
    public DateTime? CodCollectedAt { get; set; }
    public DateTime? CodTransferredAt { get; set; }
    public decimal? CodTransferredAmount { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(300)]
    public string? CodReviewReason { get; set; }
    public DateTime? CodNextCheckAt { get; set; }
    public int? CodConfirmedByUserId { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(500)]
    public string? CodConfirmNote { get; set; }
    public ICollection<ParcelItem> ParcelItems { get; set; }
        = new List<ParcelItem>();
}
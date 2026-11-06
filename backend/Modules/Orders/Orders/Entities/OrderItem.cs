using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("OrderItem")]
    public class OrderItem : Entity
    {

        public int OrderID{set;get;}
        [ForeignKey("OrderID")]
        public virtual Order Order{set;get;} = null!;

        public int ProductVariantID{set;get;}
        [ForeignKey("ProductVariantID")]
        public virtual ProductVariants ProductVariants{set;get;} = null!;
        public int Quantity{set;get;}
        public int WarehouseId{set;get;}
        public virtual Warehouse Warehouse{set;get;} = null!;
        public decimal UnitPrice{set;get;}

        public decimal TotalPrice => UnitPrice * Quantity;

        // Snapshot tiền thực trả lúc đặt (OrderItemPricing; policy 5.2/6, cơ sở hoàn tiền):
        // tổng giảm giá hàng của dòng (cấp item + phần cấp đơn) và riêng phần cấp đơn
        public decimal ProductDiscountAmount{set;get;}
        public decimal OrderProductDiscountAmount{set;get;}
        // s15q: phần giảm bằng điểm thưởng phân bổ cho dòng (sau khuyến mại); tiền hàng thực trả đã trừ phần này
        public decimal LoyaltyDiscountAmount{set;get;}
        // Phí ship gốc của dòng (đã chia theo shipment), giảm của reward cấp item, freeship cấp đơn phân bổ
        public decimal ShippingFeeAmount{set;get;}
        // s15v phụ phí tại cửa hàng (OrderItemPricing.ApplySurcharges): phần phí phục vụ thêm / phụ phí ngày lễ của dòng — hóa đơn điện tử;
        // hủy dòng chỉ hoàn phần phụ phí ngày lễ
        public decimal ServiceChargeAmount{set;get;}
        public decimal HolidaySurchargeAmount{set;get;}
        // COD: phần phí thu hộ của dòng (OrderItemPricing.ApplyCodFee); hãng thu cùng tiền dòng, không hoàn khi trả hàng
        public decimal CodFeeAmount{set;get;}
        public decimal ShippingDiscountAmount{set;get;}
        public decimal OrderShippingDiscountAmount{set;get;}

        // Quà tặng của promotion (decision 10): UnitPrice = 0, không có giá trị hoàn tiền
        public bool IsGift{set;get;}
        public int? GiftPromotionId{set;get;}

        // s15r: vật tư add-on (giấy gói, ruy băng…) — dòng giá 0 lấy từ tồn kho thật của kho giao dòng cha,
        // giữ/xuất/hủy như quà tặng; không hoàn tiền, không đổi trả riêng
        public bool IsAddOnMaterial{set;get;}
        public int? AddOnParentOrderItemId{set;get;}
        public virtual OrderItem? AddOnParent{set;get;}

        // Dòng không tự có giá trị (quà tặng, vật tư add-on): không giảm giá, không phí ship, không hoàn tiền,
        // không đổi trả, không vào thống kê doanh thu. Một chỗ cho luật "dòng hàng khách trả tiền".
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public bool IsFreeLine => IsGift || IsAddOnMaterial;

        // s15r: add-on của dòng (bản chụp lúc đặt)
        public virtual ICollection<OrderItemAddOn> AddOns{set;get;} = new List<OrderItemAddOn>();

        // Vòng đời nhận hàng / after-sale của item (decision 8)
        public OrderItemReceiptStatus ReceiptStatus{set;get;} = OrderItemReceiptStatus.AwaitingDelivery;
        public DateTime? DeliveredAt{set;get;}
        public DateTime? AfterSalesDeadline{set;get;}
        public DateTime? ReceiptConfirmedAt{set;get;}
        // Số lượng đã trả (return được kiểm định đạt). s15v: gồm cả phần hủy tại quầy (CancelledQuantity ⊆ ReturnedQuantity)
        public int ReturnedQuantity{set;get;}
        // s15v (design/pos-line-cancel.md): phần hủy riêng dòng tại quầy trong ca — không còn đổi / trả được (OrderItemLifecycleRules.ReturnableQuantity)
        public int CancelledQuantity{set;get;}

        // Snapshot lúc đặt (s15e, OrderItemSnapshot): null = đơn trước s15e (đọc dữ liệu sống)
        [System.ComponentModel.DataAnnotations.StringLength(200)]
        public string? ProductNameSnapshot{set;get;}
        [System.ComponentModel.DataAnnotations.StringLength(100)]
        public string? SkuSnapshot{set;get;}
        public string? OptionsSnapshotJson{set;get;}

        // s15r: ghi chú của khách cho dòng hàng (OrderNoteRules); quà tặng không có
        [System.ComponentModel.DataAnnotations.StringLength(OrderNoteRules.ItemNoteMaxLength)]
        public string? CustomerNote{set;get;}

        // s15v F&B: snapshot cách theo dõi tồn lúc bán. Recipe → kho trừ Ingredients (lượng đã trừ, FB10), không trừ chính variant;
        // None → không đụng kho. Mọi luồng kho của dòng đơn đọc trường này (OrderLineStock).
        public ProductStockTracking StockTracking{set;get;} = ProductStockTracking.Stocked;
        public virtual ICollection<OrderItemIngredient> Ingredients{set;get;} = new List<OrderItemIngredient>();
        // s15v F&B 1d (FB8): tùy chọn chế biến của dòng — mọi phần của dòng như nhau (cấu hình khác = dòng khác, ModifierRules);
        // đã chụp tên, không đổi theo cấu hình sau này
        public virtual ICollection<OrderItemModifier> Modifiers{set;get;} = new List<OrderItemModifier>();

    }

    [Table("OrderItemModifiers")]
    [Microsoft.EntityFrameworkCore.Index(nameof(OrderItemId), nameof(ModifierOptionId), IsUnique = true)]
    public class OrderItemModifier : Entity
    {
        public int OrderItemId{set;get;}
        [ForeignKey(nameof(OrderItemId))]
        public virtual OrderItem OrderItem{set;get;} = null!;
        // Thống kê (bao nhiêu ly "không đá"); lựa chọn không xóa được khi đã bán (chỉ tắt)
        public int ModifierOptionId{set;get;}
        [ForeignKey(nameof(ModifierOptionId))]
        public virtual ModifierOption Option{set;get;} = null!;
        [StringLength(ModifierRules.MaxNameLength)]
        public string GroupName{set;get;} = null!;
        [StringLength(ModifierRules.MaxNameLength)]
        public string OptionName{set;get;} = null!;
    }

    // s15v F&B (FB10): nguyên liệu đã trừ cho cả dòng (định lượng × số lượng + vật tư tùy chọn sau này). Đổi công thức không ảnh hưởng đơn cũ:
    // hủy / báo cáo đọc đúng lượng này.
    [Table("OrderItemIngredients")]
    [Microsoft.EntityFrameworkCore.Index(nameof(OrderItemId), nameof(IngredientVariantId), IsUnique = true)]
    public class OrderItemIngredient : Entity
    {
        public int OrderItemId{set;get;}
        [ForeignKey(nameof(OrderItemId))]
        public virtual OrderItem OrderItem{set;get;} = null!;
        public int IngredientVariantId{set;get;}
        [ForeignKey(nameof(IngredientVariantId))]
        public virtual ProductVariants IngredientVariant{set;get;} = null!;
        public int Quantity{set;get;}
    }
}

using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("AfterSales")]
public class AfterSales : Entity
{
    // s15v: null = đơn khách vãng lai trả tại quầy (Order.UserID null)
    public int? UserId{set;get;}

    public virtual User? User{set;get;}
    public int OrderId { get; set; }
    public virtual Order Order{set;get;}=null!;
    
    public AfterSaleType AfterSaleType { get; set; }

    public ReturnReason? ReturnReason { get; set; }

    public ExchangeReason? ExchangeReason { get; set; }

    public string? Note { get; set; }

    public DateTime? InspectedAt { get; set; }

    // Concurrency token: 2 lần duyệt/từ chối kiểm định chạy đồng thời → bên sau 409 (không nhập kho / ghi
    // nghĩa vụ hoàn 2 lần, không vừa duyệt vừa từ chối). Chỉ là điều kiện WHERE, không đổi schema.
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public InspectionStatus InspectionStatus{set;get;}

    public InspectionReason InspectionReason{set;get;}
    public string? InspectionNote{set;get;}


    public AfterSalesItem Item { get; set; } =null!;
    public AfterSaleRequestStatus AfterSaleRequestStatus{set;get;}
    
    public AfterSalesExchangeItem? ExchangeItem { get; set; }

    public AfterSaleAddressSnapshot AfterSalePickUpAddressSnapshot{set;get;} =null!;
    
    public AfterSaleAddressSnapshot? AfterSaleDeliveryAddressSnapshot{set;get;}
    public int? OptedWarehouseId{set;get;}
    public virtual Warehouse? Warehouse{set;get;}
    public bool IsPriceGapProcessed{set;get;} = false;
    [Microsoft.EntityFrameworkCore.Precision(18, 2)]
    public decimal ReturnShipmentRate{set;get;}
    public DateTime RequestedAt{set;get;}

    // Deadline (policy 7.2, snapshot để đổi cấu hình sau này không đổi quyền lợi của request đã tạo):
    // - RequestDeadlineSnapshot: hạn mở yêu cầu của item lúc tạo request (giao + RequestWindowDays)
    // - ReturnHandoverDeadline: hạn khách bàn giao hàng cho carrier = ApprovedAt + ReturnHandoverDays.
    //   Chỉ là hạn bàn giao, KHÔNG phải cam kết hàng về kho hay carrier chắc chắn tới lấy.
    public DateTime? RequestDeadlineSnapshot { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ReturnHandoverDaysSnapshot { get; set; }
    public DateTime? ReturnHandoverDeadline { get; set; }
    // Thời điểm carrier nhận hàng trả (giờ sự kiện của carrier, không phải lúc webhook tới) hoặc
    // admin xác nhận thủ công khi tracking không cập nhật
    public DateTime? ReturnHandedOverAt { get; set; }
    // Worker đánh dấu quá hạn bàn giao mà chưa thấy hàng: chờ admin xử lý (gia hạn / xác nhận đã
    // bàn giao / đóng request). Không tự hủy vì carrier có thể tới lấy trễ hoặc webhook chậm.
    public DateTime? HandoverOverdueAt { get; set; }
    public string? ResolutionNote { get; set; }

    // Kho nhận hàng trả xác nhận đã nhận (điều kiện để kiểm định)
    public DateTime? ReturnReceivedAt { get; set; }
    public int? ReturnReceivedByUserId { get; set; }
    // Hàng trả đạt kiểm định đã nhập lại tồn bán được (policy 21), chống nhập 2 lần
    public DateTime? RestockedAt { get; set; }
    // Chênh lệch đổi hàng chốt lúc xử lý (policy 22): > 0 khách trả thêm, < 0 hoàn khách
    [Microsoft.EntityFrameworkCore.Precision(18, 2)]
    public decimal? PriceGapAmount { get; set; }
    public DateTime? PriceGapProcessedAt { get; set; }
    // Kiểm định không đạt: phí ship khách phải trả để nhận lại hàng (policy 23), chốt lúc báo giá
    [Microsoft.EntityFrameworkCore.Precision(18, 2)]
    public decimal? SendBackShippingAmount { get; set; }
    public DateTime? CompletedAt { get; set; }
    // R3 (s15v): khách gửi trả qua hãng vận chuyển (mặc định) hoặc mang tới cửa hàng; ReturnStoreId = cửa hàng dự kiến
    // (mọi cửa hàng đều nhận được). Không FK tới module cửa hàng (tùy chọn): IAfterSaleReturnMethod kiểm.
    public ReturnMethod ReturnMethod { get; set; }
    public int? ReturnStoreId { get; set; }
    // 2026-11-01 (design/change-of-mind-returns.md): snapshot lúc tạo — khách chịu phí ship trả (đổi ý / không giống hình);
    // phí ship ước tính lúc gửi yêu cầu; phần khách phải trả thêm trước khi mua nhãn (giá nhãn > tiền hoàn trừ được)
    public bool CustomerPaysReturnShipping { get; set; }
    public decimal? ReturnShippingQuote { get; set; }
    public decimal? ReturnShippingDifferenceAmount { get; set; }
    // 2026-11-01 (ExchangeShippingRules): đổi vì đổi ý — khách trả phí gửi hàng đổi. ExchangeChargeAmount = tổng khoản thu gộp
    // (chênh lệch + phí gửi mọi kho, AfterSaleCharges); ReplacementShippingAmount = phần bù vừa yêu cầu (giá nhãn thật > số đã thu)
    public bool CustomerPaysReplacementShipping { get; set; }
    public decimal? ExchangeChargeAmount { get; set; }
    // Snapshot chế độ lúc báo phí khoản gộp: true = giá đã báo là giá chốt (ExchangeShippingPricing.QuotedPriceFinal)
    public bool ShippingQuoteIsFinal { get; set; }
    public decimal? ReplacementShippingAmount { get; set; }
    // Khách tự gửi (ReturnMethod.SelfShip): hãng + mã vận đơn khách khai
    public string? SelfShipCarrier { get; set; }
    public string? SelfShipTrackingCode { get; set; }
    // R3b: hàng đổi được hẹn nhận tại cửa hàng này (cửa hàng hết hàng lúc nhận hàng trả) → kho không gửi hàng đổi;
    // null = gửi tới địa chỉ nhận hàng đổi. Module cửa hàng giữ phiếu hẹn, lõi chỉ biết sự thật này.
    public int? ReplacementPickupStoreId { get; set; }
}
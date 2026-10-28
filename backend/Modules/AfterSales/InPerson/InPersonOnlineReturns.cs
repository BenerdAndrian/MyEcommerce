using ef;
using es;
using Microsoft.EntityFrameworkCore;

// R3 (s15v, design/pos.md §13): yêu cầu đổi / trả của ĐƠN ONLINE mà khách chọn "mang tới cửa hàng" (ReturnMethod.InStore),
// đã được Admin duyệt. Nhân viên nhận + kiểm tại quầy: đạt → cùng hệ quả với kiểm định ở kho (IAfterSalesService.
// ApplyInspectionApprovedAsync: trả hàng = nghĩa vụ hoàn về phương thức gốc; đổi = chênh lệch giá); không đạt → khách nhận
// lại hàng ngay, yêu cầu kết thúc (không phí gửi trả). Đổi hàng: hàng mới lấy luôn từ tồn của điểm nhận (khi đủ hàng, không
// add-on), phần chênh khách trả tại quầy; còn lại hàng đổi gửi từ kho theo luồng online. Module POS gọi qua interface này.
public interface IInPersonOnlineReturnService
{
    // Đọc (không khóa) yêu cầu mang tới cửa hàng đã duyệt, chưa nhận, của một đơn / một mã yêu cầu
    Task<List<AfterSales>> FindAwaitingAsync(int? afterSaleId, int? orderId, CancellationToken ct = default);

    // Trong transaction của caller (đã khóa đơn): nhận + kiểm tại điểm nhận
    Task<InPersonOnlineReceipt> ReceiveAsync(InPersonOnlineInput input, CancellationToken ct = default);

    // Hàng đổi lấy ngay tại điểm nhận được không (đủ tồn bán được, không add-on, chênh lệch chưa trả online)
    Task<bool> CanHandOverReplacementAsync(int afterSaleId, int warehouseId, CancellationToken ct = default);

    // Trong transaction của caller: thu chênh lệch tại quầy (nếu > 0) + xuất kho hàng đổi + Completed.
    // reserved = hàng đã được giữ sẵn (phiếu hẹn nhận tại cửa hàng) → chỉ xuất bán
    Task HandOverReplacementAsync(int afterSaleId, int warehouseId, int? gapPaymentMethodId, string? gapReference, bool reserved = false, CancellationToken ct = default);

    // Khách trả phần chênh tại quầy (không lấy hàng ngay); false = không có gì để thu (đã trả / không chênh)
    Task<bool> SettlePriceGapAtCounterAsync(int afterSaleId, int paymentMethodId, string? reference, CancellationToken ct = default);

    // R3b: hàng đổi hẹn nhận tại cửa hàng (storeId) hoặc thôi hẹn (null → gửi tới địa chỉ nhận hàng đổi)
    Task MarkReplacementPickupAsync(int afterSaleId, int? storeId, CancellationToken ct = default);
}

public sealed record InPersonOnlineInput(int AfterSaleId, InPersonInspection Inspection, bool Restock, int ReceivingWarehouseId, int ReceivedByUserId);

public sealed record InPersonOnlineReceipt(int AfterSaleId, int OrderId, AfterSaleType Type, bool Passed, bool Restocked, decimal? PriceGap);

// Luật thuần của nhận hàng online tại quầy
public static class InPersonOnlineReturnRules
{
    public static void EnsureReceivable(AfterSales afterSale)
    {
        if (afterSale.ReturnMethod != ReturnMethod.InStore)
            throw new BadRequestException("Yêu cầu này gửi trả qua hãng vận chuyển, không nhận tại cửa hàng.");
        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved)
            throw new BadRequestException("Yêu cầu chưa được duyệt (hoặc đã kết thúc): chưa nhận hàng tại cửa hàng.");
        if (afterSale.ReturnReceivedAt != null || afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new ConflictException("Hàng của yêu cầu này đã được nhận.");
    }

    // Policy 21 tại quầy: đổi vì đổi ý luôn nhập lại (hook kiểm định); trả / đổi khác: nhân viên chọn, hàng lỗi không bao giờ
    public static bool RestockAtCounter(AfterSales afterSale, bool requested)
    {
        if (afterSale.AfterSaleType == AfterSaleType.Exchange && afterSale.ExchangeReason == ExchangeReason.MindChange)
            return false;
        InPersonReturnRules.EnsureRestockAllowed(afterSale.ReturnReason, afterSale.ExchangeReason, requested);
        return requested;
    }

    public static bool CanTakeReplacementAtCounter(AfterSales afterSale) =>
        afterSale is { AfterSaleType: AfterSaleType.Exchange, InspectionStatus: InspectionStatus.Approved, CompletedAt: null, ExchangeItem: not null }
        && afterSale.AfterSaleRequestStatus == AfterSaleRequestStatus.Approved
        && afterSale.ExchangeItem.AddOns.Count == 0;
}

public sealed class InPersonOnlineReturnService(
    StoreDbContext db,
    IAfterSalesService afterSales,
    IOrderItemLifecycleService lifecycle,
    IInventoryService inventory,
    IPaymentRepository payments,
    TimeProvider timeProvider) : IInPersonOnlineReturnService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public Task<List<AfterSales>> FindAwaitingAsync(int? afterSaleId, int? orderId, CancellationToken ct = default) =>
        db.Set<AfterSales>().AsNoTracking().Include(x => x.Item).Include(x => x.ExchangeItem)
            .Where(x => x.ReturnMethod == ReturnMethod.InStore && x.AfterSaleRequestStatus == AfterSaleRequestStatus.Approved
                && x.ReturnReceivedAt == null && (afterSaleId == null || x.Id == afterSaleId) && (orderId == null || x.OrderId == orderId))
            .OrderBy(x => x.Id).ToListAsync(ct);

    public async Task<InPersonOnlineReceipt> ReceiveAsync(InPersonOnlineInput input, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("ReceiveAsync phải chạy trong transaction (đơn đã khóa).");
        InPersonReturnRules.EnsureInspection(input.Inspection);
        var afterSale = await LoadAsync(input.AfterSaleId, ct);
        InPersonOnlineReturnRules.EnsureReceivable(afterSale);
        var passed = input.Inspection.Passed;
        var restock = passed && InPersonOnlineReturnRules.RestockAtCounter(afterSale, input.Restock);
        var now = Now;

        // Có hàng trong tay = khách đã bàn giao; điểm nhận = kho của cửa hàng nhận (mọi cửa hàng, ★ R3)
        AfterSaleDeadlineRules.MarkHandedOver(afterSale, now);
        afterSale.ReturnReceivedAt = now;
        afterSale.ReturnReceivedByUserId = input.ReceivedByUserId;
        afterSale.OptedWarehouseId = input.ReceivingWarehouseId;
        afterSale.InspectedAt = now;
        afterSale.InspectionNote = string.IsNullOrWhiteSpace(input.Inspection.Note) ? "Kiểm tại cửa hàng" : input.Inspection.Note.Trim();
        afterSale.InspectionReason = input.Inspection.Reason;

        if (!passed)
        {
            // Khách nhận lại hàng tại quầy: không phí gửi trả, yêu cầu kết thúc
            afterSale.InspectionStatus = InspectionStatus.Rejected;
            afterSale.ResolutionNote = "Không đạt kiểm tra tại cửa hàng: khách nhận lại hàng.";
            AfterSaleLogisticsService.Complete(afterSale, now);
            await db.SaveChangesAsync(ct);
            await lifecycle.OnAfterSaleChangedAsync(afterSale.OrderId, "After-sale không đạt kiểm tra tại cửa hàng");
            await db.SaveChangesAsync(ct);
            return new InPersonOnlineReceipt(afterSale.Id, afterSale.OrderId, afterSale.AfterSaleType, false, false, null);
        }

        afterSale.InspectionStatus = InspectionStatus.Approved;
        if (restock)
        {
            await inventory.RestockReturnedAsync(afterSale.Item.ProductVariantId, input.ReceivingWarehouseId, afterSale.Item.ReturnQuantity,
                $"Trả hàng online tại cửa hàng, after-sale {afterSale.Id}", afterSale.OrderId);
            afterSale.RestockedAt = now;
        }
        // Cùng hệ quả với kiểm định ở kho: trả → nghĩa vụ hoàn (về phương thức gốc) + Completed; đổi → nhập lại (đổi ý) + chênh lệch
        await afterSales.ApplyInspectionApprovedAsync(afterSale, ct);
        return new InPersonOnlineReceipt(afterSale.Id, afterSale.OrderId, afterSale.AfterSaleType, true, afterSale.RestockedAt != null, afterSale.PriceGapAmount);
    }

    public async Task<bool> CanHandOverReplacementAsync(int afterSaleId, int warehouseId, CancellationToken ct = default)
    {
        var afterSale = await LoadAsync(afterSaleId, ct);
        if (!InPersonOnlineReturnRules.CanTakeReplacementAtCounter(afterSale))
            return false;
        // Chênh lệch khách đã trả online (VNPay) thì vẫn lấy được; đang chờ thanh toán thì thu tại quầy
        var item = afterSale.ExchangeItem!;
        var stock = await db.Set<Stock>().AsNoTracking().SingleOrDefaultAsync(x => x.ProductVariantID == item.ProductVariantId && x.WarehouseID == warehouseId, ct);
        return stock != null && stock.OnHand - stock.ReservedQuantity >= item.Quantity;
    }

    public async Task HandOverReplacementAsync(int afterSaleId, int warehouseId, int? gapPaymentMethodId, string? gapReference, bool reserved = false, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("HandOverReplacementAsync phải chạy trong transaction.");
        var afterSale = await LoadAsync(afterSaleId, ct);
        if (!InPersonOnlineReturnRules.CanTakeReplacementAtCounter(afterSale))
            throw new BadRequestException("Hàng đổi này không giao tại quầy được (gửi từ kho).");
        var now = Now;

        if (!afterSale.IsPriceGapProcessed)
        {
            if (afterSale.PriceGapAmount is not > 0m)
                throw new BadRequestException("Chưa chốt chênh lệch giá của yêu cầu đổi hàng.");
            if (!await SettleGapAsync(afterSale, gapPaymentMethodId, gapReference, now, ct))
                throw new BadRequestException($"Khách cần trả chênh lệch {afterSale.PriceGapAmount:N0} tại quầy.");
        }

        // Xuất bán từ kho điểm nhận qua đúng luồng kho (giữ → xuất: giá vốn, số đã bán, sổ kho theo đơn gốc)
        var item = afterSale.ExchangeItem!;
        if (!reserved)
            await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = item.ProductVariantId, WarehouseID = warehouseId, ReservedProductQuantity = item.Quantity });
        await inventory.SaleStockAsync(new SaleInventoryDto { ProductVariantID = item.ProductVariantId, WarehouseID = warehouseId, SaleProductQuantity = item.Quantity, OrderId = afterSale.OrderId });
        afterSale.ResolutionNote = "Khách nhận hàng đổi tại cửa hàng.";
        AfterSaleLogisticsService.Complete(afterSale, now);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> SettlePriceGapAtCounterAsync(int afterSaleId, int paymentMethodId, string? reference, CancellationToken ct = default)
    {
        var afterSale = await LoadAsync(afterSaleId, ct);
        if (afterSale.IsPriceGapProcessed || afterSale.PriceGapAmount is not > 0m)
            return false;
        var settled = await SettleGapAsync(afterSale, paymentMethodId, reference, Now, ct);
        await db.SaveChangesAsync(ct);
        return settled;
    }

    // Khoản thu chênh lệch after-sale (tạo lúc kiểm định, chờ VNPay) → thu tại quầy; đã trả online thì chỉ chốt.
    // false = chưa trả mà không có phương thức quầy
    private async Task<bool> SettleGapAsync(AfterSales afterSale, int? paymentMethodId, string? reference, DateTime now, CancellationToken ct)
    {
        var payment = await payments.GetAfterSalePaymentAsync(afterSale.Id, PaymentPurpose.AfterSalePriceGap)
            ?? throw new ConflictException("Không tìm thấy khoản chênh lệch của yêu cầu đổi hàng.");
        if (payment.PaymentStatus != PaymentStatus.Paid)
        {
            if (paymentMethodId == null)
                return false;
            payment.PaymentMethodId = paymentMethodId.Value;
            payment.PaymentStatus = PaymentStatus.Paid;
            payment.PaidAt = now;
            payment.ProviderTransactionId = reference;
        }
        afterSale.IsPriceGapProcessed = true;
        afterSale.PriceGapProcessedAt ??= now;
        return true;
    }

    public async Task MarkReplacementPickupAsync(int afterSaleId, int? storeId, CancellationToken ct = default)
    {
        var afterSale = await LoadAsync(afterSaleId, ct);
        var shipped = await db.Set<OrderWarehouseShipment>().AnyAsync(x => x.AftersaleId == afterSaleId && x.AfterSalePurpose == AfterSaleShipmentPurpose.Replacement, ct);
        AfterSaleReplacementRules.EnsureReplacementOpen(afterSale, shipped);
        afterSale.ReplacementPickupStoreId = storeId;
        await db.SaveChangesAsync(ct);
    }

    private async Task<AfterSales> LoadAsync(int afterSaleId, CancellationToken ct) =>
        await db.Set<AfterSales>().Include(x => x.Item).Include(x => x.ExchangeItem).ThenInclude(x => x!.AddOns)
            .SingleOrDefaultAsync(x => x.Id == afterSaleId, ct)
        ?? throw new NotFoundException("Không tìm thấy yêu cầu đổi / trả.");
}

using ef;
using es;
using Microsoft.EntityFrameworkCore;

// s15v (POS R1): trả / đổi hàng trực tiếp tại một điểm nhận (cửa hàng) — khách mang hàng tới, nhân viên KIỂM HÀNG ngay
// (user 2026-10-28: kiểm đạt mới được đổi / trả). Ghi đúng một after-sale lõi để mọi luồng sau dùng chung một sự thật:
// - kiểm đạt: Completed + kiểm định đạt → số lượng đã trả / còn trả được, vòng đời item + khuyến mại (RecordReturnAsync),
//   nghĩa vụ hoàn theo giá thực trả (AddAfterSaleReturnAsync, phần bù trừ cho đơn đổi), nhập lại tồn (policy 21);
// - kiểm không đạt: Declined + kiểm định không đạt + lý do (khách nhận lại hàng; không tính vào số đã trả, không hoàn).
// Module POS gọi qua interface này; R3 (đơn online trả tại cửa hàng) sẽ dùng lại.
public interface IInPersonReturnService
{
    // Chạy trong transaction của caller (caller đã khóa đơn bằng IOrderRepository.LockOrderForUpdateAsync và SaveChanges).
    Task<InPersonReturnResult> RecordAsync(InPersonReturnInput input, CancellationToken ct = default);
}

// Kết quả kiểm hàng tại chỗ: đạt cần lý do đạt (ProductConditionAcceptable / ProductMatchesReturnReason), không đạt cần lý do
// từ chối (InspectionValidator — cùng luật với kiểm định ở kho)
public sealed record InPersonInspection(bool Passed, InspectionReason Reason, string? Note);

// ReturnReason (trả lấy tiền) hoặc ExchangeReason (đổi hàng: giá trị hàng trả bù vào đơn mới tới Offset)
public sealed record InPersonReturnInput(
    int OrderId, int OrderItemId, int Quantity, ReturnReason? ReturnReason, ExchangeReason? ExchangeReason, InPersonInspection Inspection,
    bool Restock, int ReceivingWarehouseId, int ReceivedByUserId, string? Note, decimal Offset = 0m);

public sealed record InPersonReturnResult(int AfterSaleId, bool Passed, bool Restocked, List<ReturnRefundPart> Refunds)
{
    public decimal OffsetUsed => Refunds.Where(x => x.Offset).Sum(x => x.Refund.Amount);
}

public static class InPersonReturnRules
{
    // Policy 21: chỉ hàng còn bán được mới nhập lại tồn; hàng hỏng không bao giờ (giao nhầm: nhân viên kiểm rồi chọn)
    public static void EnsureRestockAllowed(ReturnReason? returnReason, ExchangeReason? exchangeReason, bool restock)
    {
        if (restock && (returnReason == ReturnReason.SpoiledProduct || exchangeReason == ExchangeReason.SpoiledProduct))
            throw new BadRequestException("Hàng lỗi / hỏng không nhập lại tồn bán được.");
    }

    public static void EnsureInspection(InPersonInspection? inspection)
    {
        if (inspection == null)
            throw new BadRequestException("Kiểm hàng trước khi nhận đổi / trả (kết quả kiểm cho từng sản phẩm).");
        var status = inspection.Passed ? InspectionStatus.Approved : InspectionStatus.Rejected;
        if (!InspectionValidator.IsValid(status, inspection.Reason))
            throw new BadRequestException(inspection.Passed
                ? "Kết quả kiểm đạt cần lý do đạt (tình trạng hàng chấp nhận được / đúng lý do khách nêu)."
                : "Kết quả kiểm không đạt cần lý do từ chối hợp lệ.");
        if (inspection.Note?.Trim().Length > 500)
            throw new BadRequestException("Ghi chú kiểm hàng tối đa 500 ký tự.");
    }

    public static void EnsureReason(ReturnReason? returnReason, ExchangeReason? exchangeReason)
    {
        if ((returnReason == null) == (exchangeReason == null))
            throw new BadRequestException("Chọn đúng một lý do: trả hàng hoặc đổi hàng.");
        if (returnReason is { } r && !Enum.IsDefined(r) || exchangeReason is { } e && !Enum.IsDefined(e))
            throw new BadRequestException("Lý do đổi / trả không hợp lệ.");
    }
}

public sealed class InPersonReturnService(
    StoreDbContext db,
    IOrderItemLifecycleService lifecycle,
    IAfterSalesRepository afterSales,
    IPaymentRefundService refunds,
    IInventoryService inventory,
    TimeProvider timeProvider) : IInPersonReturnService
{
    public async Task<InPersonReturnResult> RecordAsync(InPersonReturnInput input, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("RecordAsync phải chạy trong transaction (đơn đã khóa).");
        InPersonReturnRules.EnsureReason(input.ReturnReason, input.ExchangeReason);
        InPersonReturnRules.EnsureInspection(input.Inspection);
        var passed = input.Inspection.Passed;
        InPersonReturnRules.EnsureRestockAllowed(input.ReturnReason, input.ExchangeReason, input.Restock && passed);
        if (input.Quantity <= 0)
            throw new BadRequestException("Số lượng trả hàng phải lớn hơn 0.");

        var order = await db.Set<Order>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.OrderId, ct)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        var item = await db.Set<OrderItem>().Include(x => x.AddOns)
            .SingleOrDefaultAsync(x => x.Id == input.OrderItemId && x.OrderID == input.OrderId, ct)
            ?? throw new NotFoundException("Sản phẩm không thuộc đơn này.");

        // Cùng luật với yêu cầu online: đã giao, chưa chốt, còn hạn (hạn theo kênh đã snapshot), không phải quà / vật tư;
        // đổi vì đổi ý: hàng cá nhân hóa không đổi được (D8)
        lifecycle.EnsureAfterSalesAllowed(item);
        if (input.ExchangeReason == ExchangeReason.MindChange)
            OrderItemLifecycleRules.EnsureChangeOfMindAllowed(item);
        var remaining = item.Quantity - await afterSales.GetTotalAfterSalesQuantityByOrderItemIdAsync(item.Id, ct);
        if (input.Quantity > remaining)
            throw new BadRequestException($"Chỉ còn {Math.Max(0, remaining)} sản phẩm có thể trả.");

        var warehouse = await db.Set<Warehouse>().AsNoTracking()
            .Include(x => x.Country).Include(x => x.Province).Include(x => x.Ward)
            .SingleAsync(x => x.Id == input.ReceivingWarehouseId, ct);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var afterSale = new AfterSales
        {
            UserId = order.UserID,
            OrderId = order.Id,
            AfterSaleType = input.ExchangeReason != null ? AfterSaleType.Exchange : AfterSaleType.Return,
            ReturnReason = input.ReturnReason,
            ExchangeReason = input.ExchangeReason,
            Note = input.Note,
            RequestedAt = now,
            RequestDeadlineSnapshot = item.AfterSalesDeadline,
            // Nhận + kiểm tại chỗ: đạt → xong ngay; không đạt → từ chối, khách nhận lại hàng
            AfterSaleRequestStatus = passed ? AfterSaleRequestStatus.Completed : AfterSaleRequestStatus.Declined,
            ApprovedAt = passed ? now : null,
            ReturnHandedOverAt = now,
            ReturnReceivedAt = now,
            ReturnReceivedByUserId = input.ReceivedByUserId,
            InspectionStatus = passed ? InspectionStatus.Approved : InspectionStatus.Rejected,
            InspectionReason = input.Inspection.Reason,
            InspectedAt = now,
            InspectionNote = string.IsNullOrWhiteSpace(input.Inspection.Note) ? "Kiểm tại quầy" : input.Inspection.Note.Trim(),
            ResolutionNote = passed ? null : "Không đạt kiểm tra tại quầy: khách nhận lại hàng.",
            OptedWarehouseId = warehouse.Id,
            CompletedAt = passed ? now : null,
            Item = new AfterSalesItem { OrderItemId = item.Id, ProductVariantId = item.ProductVariantID, ReturnQuantity = input.Quantity },
            // Nơi khách bàn giao hàng = điểm nhận (không có địa chỉ lấy hàng)
            AfterSalePickUpAddressSnapshot = new AfterSaleAddressSnapshot
            {
                LogisticAddressType = LogisticAddressType.Pickup,
                ReceiverName = warehouse.WarehouseName,
                PhoneNumber = warehouse.ContactPhone ?? "",
                CountryName = warehouse.Country.CountryName,
                StateProvince = warehouse.StateProvince,
                City = warehouse.City,
                PostalCode = warehouse.PostalCode,
                ProvinceName = warehouse.Province?.FullName ?? warehouse.StateProvince ?? "",
                WardName = warehouse.Ward?.FullName ?? warehouse.City ?? "",
                AddressDetail = warehouse.AddressDetail,
                Latitude = warehouse.Latitude,
                Longitude = warehouse.Longitude
            }
        };
        var restock = passed && input.Restock;
        if (restock)
        {
            // R1: hàng nhập vào kho của điểm nhận (có thể khác kho đã bán), đúng giá vốn đã xuất cho đơn
            await inventory.RestockReturnedAsync(item.ProductVariantID, warehouse.Id, input.Quantity,
                $"Đổi / trả hàng tại quầy, đơn #{order.Id}", order.Id);
            afterSale.RestockedAt = now;
        }
        db.Add(afterSale);
        await db.SaveChangesAsync(ct);
        if (!passed)
            return new InPersonReturnResult(afterSale.Id, false, false, []);

        // Đổi tại quầy cũng ghi trả + hoàn: hàng mới là một đơn bán mới, giá trị hàng trả bù vào đó (Offset)
        await lifecycle.RecordReturnAsync(order.Id, item.Id, input.Quantity, "Đổi / trả hàng tại quầy");
        var created = await refunds.AddAfterSaleReturnAsync(afterSale.Id, item, input.Quantity, input.Offset);
        await db.SaveChangesAsync(ct);
        return new InPersonReturnResult(afterSale.Id, true, restock, created);
    }
}

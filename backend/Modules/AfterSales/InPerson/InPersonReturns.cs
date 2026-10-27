using ef;
using es;
using Microsoft.EntityFrameworkCore;

// s15v (POS R1): trả hàng trực tiếp tại một điểm nhận (cửa hàng) — khách mang hàng tới, nhân viên kiểm ngay.
// Ghi đúng một after-sale lõi (Return, đã nhận + kiểm định đạt + Completed) để mọi luồng sau dùng chung một sự thật:
// số lượng đã trả / còn trả được, vòng đời item + khuyến mại (RecordReturnAsync), nghĩa vụ hoàn theo giá thực trả
// (AddAfterSaleReturnAsync), nhập lại tồn (policy 21), danh sách after-sale của Admin. Module POS gọi qua interface này;
// R3 (đơn online trả tại cửa hàng) sẽ dùng lại.
public interface IInPersonReturnService
{
    // Chạy trong transaction của caller (caller đã khóa đơn bằng IOrderRepository.LockOrderForUpdateAsync và SaveChanges).
    Task<InPersonReturnResult> RecordAsync(InPersonReturnInput input, CancellationToken ct = default);
}

public sealed record InPersonReturnInput(
    int OrderId, int OrderItemId, int Quantity, ReturnReason Reason, bool Restock, int ReceivingWarehouseId,
    int ReceivedByUserId, string? Note);

public sealed record InPersonReturnResult(int AfterSaleId, bool Restocked, List<PaymentRefund> Refunds);

public static class InPersonReturnRules
{
    // Policy 21: chỉ hàng còn bán được mới nhập lại tồn; hàng hỏng không bao giờ (giao nhầm: nhân viên kiểm rồi chọn)
    public static void EnsureRestockAllowed(ReturnReason reason, bool restock)
    {
        if (restock && reason == ReturnReason.SpoiledProduct)
            throw new BadRequestException("Hàng lỗi / hỏng không nhập lại tồn bán được.");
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
        InPersonReturnRules.EnsureRestockAllowed(input.Reason, input.Restock);
        if (input.Quantity <= 0)
            throw new BadRequestException("Số lượng trả hàng phải lớn hơn 0.");

        var order = await db.Set<Order>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.OrderId, ct)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        var item = await db.Set<OrderItem>().Include(x => x.AddOns)
            .SingleOrDefaultAsync(x => x.Id == input.OrderItemId && x.OrderID == input.OrderId, ct)
            ?? throw new NotFoundException("Sản phẩm không thuộc đơn này.");

        // Cùng luật với yêu cầu online: đã giao, chưa chốt, còn hạn (hạn theo kênh đã snapshot), không phải quà / vật tư
        lifecycle.EnsureAfterSalesAllowed(item);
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
            AfterSaleType = AfterSaleType.Return,
            ReturnReason = input.Reason,
            Note = input.Note,
            RequestedAt = now,
            RequestDeadlineSnapshot = item.AfterSalesDeadline,
            // Nhận + kiểm tại chỗ: duyệt, nhận, kiểm định đạt và xong cùng lúc
            AfterSaleRequestStatus = AfterSaleRequestStatus.Completed,
            ApprovedAt = now,
            ReturnHandedOverAt = now,
            ReturnReceivedAt = now,
            ReturnReceivedByUserId = input.ReceivedByUserId,
            InspectionStatus = InspectionStatus.Approved,
            InspectionReason = InspectionReason.None,
            InspectedAt = now,
            InspectionNote = "Kiểm tại quầy",
            OptedWarehouseId = warehouse.Id,
            CompletedAt = now,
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
        if (input.Restock)
        {
            // R1: hàng nhập vào kho của điểm nhận (có thể khác kho đã bán), đúng giá vốn đã xuất cho đơn
            await inventory.RestockReturnedAsync(item.ProductVariantID, warehouse.Id, input.Quantity,
                $"Trả hàng tại quầy, đơn #{order.Id}", order.Id);
            afterSale.RestockedAt = now;
        }
        db.Add(afterSale);
        await db.SaveChangesAsync(ct);

        await lifecycle.RecordReturnAsync(order.Id, item.Id, input.Quantity, "Trả hàng tại quầy");
        var created = await refunds.AddAfterSaleReturnAsync(afterSale.Id, item, input.Quantity);
        await db.SaveChangesAsync(ct);
        return new InPersonReturnResult(afterSale.Id, input.Restock, created);
    }
}

using System.Text.Json;
using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Giao thất bại (design/failed-delivery.md, user duyệt 2026-11-01):
//   DF1 kho / Admin yêu cầu hãng giao lại hoặc cho hoàn (qua adapter hãng; hãng chưa hỗ trợ → làm ở cổng hãng)
//   DF2 hàng về shop → kho đếm tốt / hỏng: hàng tốt nhập lại kho, hỏng ghi nhận (không bán lại), kiện → Returned, món → đã trả
//   DF3/DF4 Admin chốt lỗi của ai → nghĩa vụ hoàn qua sổ hoàn tiền; đơn hoàn hết → trả lượt khuyến mại (như hủy sau thanh toán)
// Gọi hãng ngoài transaction; mọi thao tác ghi FailedDeliveryAction (ai / lúc nào / lý do / kết quả).
public interface IFailedDeliveryService
{
    Task<FailedDeliveryDto> GetAsync(int orderId, CancellationToken cancellationToken = default);
    Task<FailedDeliveryDto> RequestCarrierActionAsync(int orderId, int shipmentId, FailedDeliveryCarrierActionDto dto, CancellationToken cancellationToken = default);
    Task<FailedDeliveryDto> ReceiveReturnedAsync(int orderId, int shipmentId, FailedDeliveryReceiptDto dto, CancellationToken cancellationToken = default);
    Task<FailedDeliveryDto> ResolveAsync(int orderId, FailedDeliveryResolveDto dto, CancellationToken cancellationToken = default);
}

public sealed class FailedDeliveryService(
    StoreDbContext db,
    IOrderRepository orders,
    IFulfillmentService fulfillment,
    IInventoryService inventory,
    IPaymentRepository payments,
    IPaymentRefundService refunds,
    IPromotionUsageService promotionUsage,
    IBusinessSettingsService settings,
    IEnumerable<ICarrierFailedDeliveryActions> carriers,
    IWarehouseScope warehouseScope,
    ICurrentUserService currentUser,
    IUserNameLookup userNames,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    ICodRefusals codRefusals) : IFailedDeliveryService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<FailedDeliveryDto> GetAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var order = await LoadAsync(orderId);
        foreach (var warehouseId in order.OrderWarehouses.Select(x => x.WarehouseId).Distinct())
            if (await warehouseScope.CanAsync(warehouseId, WarehouseAccess.View, cancellationToken))
                return await ToDtoAsync(order, cancellationToken);
        throw new ForbiddenException("Bạn không có quyền xem đơn hàng này.");
    }

    // DF1
    public async Task<FailedDeliveryDto> RequestCarrierActionAsync(int orderId, int shipmentId, FailedDeliveryCarrierActionDto dto, CancellationToken cancellationToken = default)
    {
        if (dto.Action is not (FailedDeliveryActionType.Redeliver or FailedDeliveryActionType.ReturnToSender))
            throw new BadRequestException("Chỉ chọn giao lại hoặc cho hoàn về shop.");
        var reason = RequireReason(dto.Reason);
        var order = await LoadAsync(orderId);
        var shipment = FindShipment(order, shipmentId);
        await warehouseScope.EnsureAsync(shipment.OrderWarehouse.WarehouseId, WarehouseAccess.Operate, cancellationToken);

        var failedParcelIds = shipment.Parcels
            .Where(x => dto.Action == FailedDeliveryActionType.Redeliver ? x.Status == ParcelStatus.DeliveryFailed : FailedDeliveryRules.IsFailed(x.Status))
            .Select(x => x.Id).ToList();
        if (failedParcelIds.Count == 0)
            throw new BadRequestException(dto.Action == FailedDeliveryActionType.Redeliver
                ? "Không có kiện giao thất bại để yêu cầu giao lại."
                : "Không có kiện giao thất bại để cho hoàn.");

        var providerCode = shipment.ShippingProviderCode;
        var carrier = carriers.FirstOrDefault(x => string.Equals(x.ProviderCode, providerCode, StringComparison.OrdinalIgnoreCase))
            ?? throw new BadRequestException($"Hãng {providerCode ?? "vận chuyển"} chưa hỗ trợ thao tác này qua hệ thống: thực hiện tại cổng của hãng rồi ghi nhận tại đây khi hàng về.");
        var codes = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
            .Where(x => failedParcelIds.Contains(x.OrderWarehouseShipmentParcelId) && x.TrackingNumber != null)
            .Select(x => x.TrackingNumber!).Distinct().ToListAsync(cancellationToken);
        if (codes.Count == 0)
            throw new BadRequestException("Kiện giao thất bại chưa có mã vận đơn.");
        var shopId = await db.Set<WarehouseShippingProvider>().AsNoTracking()
            .Where(x => x.WarehouseId == shipment.OrderWarehouse.WarehouseId && x.ShipmentProvider.ShipmentProviderCode == providerCode)
            .Select(x => x.ExternalShopId).FirstOrDefaultAsync(cancellationToken);

        // Gọi hãng ngoài transaction (rule 3.5); kết quả từng mã ghi vào nhật ký, kể cả khi hãng từ chối
        var results = dto.Action == FailedDeliveryActionType.Redeliver
            ? await carrier.RequestRedeliveryAsync(codes, shopId, cancellationToken)
            : await carrier.RequestReturnAsync(codes, shopId, cancellationToken);
        Record(orderId, shipmentId, dto.Action, reason, results);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(order, cancellationToken, results);
    }

    // DF2
    public async Task<FailedDeliveryDto> ReceiveReturnedAsync(int orderId, int shipmentId, FailedDeliveryReceiptDto dto, CancellationToken cancellationToken = default)
    {
        var order = await LoadAsync(orderId);
        var shipment = FindShipment(order, shipmentId);
        var warehouseId = shipment.OrderWarehouse.WarehouseId;
        await warehouseScope.EnsureAsync(warehouseId, WarehouseAccess.Operate, cancellationToken);
        if (await db.Set<FailedDeliveryAction>().AnyAsync(x => x.ShipmentId == shipmentId && x.Action == FailedDeliveryActionType.ReceivedBack, cancellationToken))
            throw new ConflictException("Kho đã ghi nhận hàng hoàn của kiện này.");

        var parcels = shipment.Parcels.Where(x => FailedDeliveryRules.IsFailed(x.Status)).ToList();
        if (parcels.Count == 0)
            throw new BadRequestException("Kiện không ở trạng thái giao thất bại / hoàn hàng.");
        var shipped = parcels.SelectMany(x => x.ParcelItems)
            .GroupBy(x => x.OrderItemId).ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));
        var lines = dto.Lines ?? [];
        FailedDeliveryRules.EnsureReceiptMatches(shipped, lines);

        await unitOfWork.BeginTransactionAsync();
        try
        {
            foreach (var line in lines)
            {
                var item = order.OrderItems.Single(x => x.Id == line.OrderItemId);
                // Hàng tốt về lại tồn bán được; hàng hỏng chỉ ghi nhận (đã xuất lúc hãng lấy, không bán lại)
                if (line.Good > 0)
                    await inventory.RestockReturnedAsync(item.ProductVariantID, warehouseId, line.Good,
                        $"Hàng giao thất bại hoàn về, đơn {orderId}", orderId);
                OrderItemLifecycleRules.RecordReturn(item, line.Good + line.Damaged);
            }
            foreach (var parcel in parcels)
                parcel.Status = ParcelStatus.Returned;

            await fulfillment.RecalculateStatuses(order, Now);
            order.UpdatedAt = Now;
            Record(orderId, shipmentId, FailedDeliveryActionType.ReceivedBack, dto.Note?.Trim(), lines);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await unitOfWork.CommitTransactionAsync();
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync();
            throw new ConflictException("Kho đã ghi nhận hàng hoàn của kiện này.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }
        return await ToDtoAsync(order, cancellationToken);
    }

    // DF3 + DF4
    public async Task<FailedDeliveryDto> ResolveAsync(int orderId, FailedDeliveryResolveDto dto, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(dto.Fault))
            throw new BadRequestException("Chọn lỗi thuộc về shop / hãng hay khách.");
        var order = await LoadAsync(orderId);
        var outbound = order.OrderWarehouses.SelectMany(x => x.Shipments).Where(x => x.AftersaleId == null).ToList();
        if (outbound.SelectMany(x => x.Parcels).Any(x => x.Status == ParcelStatus.DeliveryFailed))
            throw new BadRequestException("Còn kiện giao thất bại chưa nhận lại hoặc chưa giao lại.");
        var received = await db.Set<FailedDeliveryAction>().AsNoTracking()
            .Where(x => x.OrderId == orderId && x.Action == FailedDeliveryActionType.ReceivedBack)
            .Select(x => x.ShipmentId).ToListAsync(cancellationToken);
        var returnedUnits = outbound.Where(x => received.Contains(x.Id))
            .SelectMany(x => x.Parcels).SelectMany(x => x.ParcelItems)
            .GroupBy(x => x.OrderItemId).ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));
        if (returnedUnits.Count == 0)
            throw new BadRequestException("Chưa nhận lại hàng hoàn của đơn này.");

        // Tiền của phần hàng đã hoàn về theo giá thực trả từng dòng (rule 15)
        decimal product = 0m, shipping = 0m;
        foreach (var (orderItemId, units) in returnedUnits)
        {
            var item = order.OrderItems.Single(x => x.Id == orderItemId);
            product += OrderItemPricing.ShareForUnits(OrderItemPricing.PaidProductAmount(item) + OrderItemPricing.PaidAddOnsAmount(item),
                item.Quantity, 0, units, order.Currency);
            shipping += OrderItemPricing.ShareForUnits(OrderItemPricing.PaidShippingAmount(item), item.Quantity, 0, units, order.Currency);
        }
        var fee = dto.Fault == FailedDeliveryFault.Customer
            ? await settings.GetIntAsync(BusinessSettingKeys.ShippingRefusedDeliveryReturnFee, cancellationToken)
            : 0;
        var refund = FailedDeliveryRules.Refund(product, shipping, dto.Fault, fee);

        await unitOfWork.BeginTransactionAsync();
        try
        {
            var payment = await payments.GetPaymentByOrderId(orderId);
            if (payment is { PaymentStatus: PaymentStatus.Paid or PaymentStatus.PartiallyRefunded } && refund.Product + refund.Shipping > 0m)
            {
                var amount = Math.Min(refund.Product + refund.Shipping, payment.Amount);
                await refunds.AddObligationAsync(payment, null, amount, order.Currency, PaymentRefundReason.FailedDelivery,
                    $"failed-delivery:{orderId}", Math.Min(refund.Product, amount), amount - Math.Min(refund.Product, amount));
            }
            // Đơn hoàn hết (không còn kiện đã giao) → trả lượt khuyến mại như hủy sau thanh toán; điểm đã dùng trả qua sự kiện Returned
            if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Returned && await promotionUsage.HasReservationsAsync(orderId))
                await promotionUsage.ReleaseAllAsync(orderId, "Giao thất bại, hàng hoàn về shop");

            // COD: khách không nhận hàng → một lần "bom hàng" (đủ CodRefusalLimit thì khách chỉ trả trước được; design/cod.md)
            if (dto.Fault == FailedDeliveryFault.Customer && order.UserID is int customerId)
                await codRefusals.RecordIfCodAsync(orderId, customerId, currentUser.UserId, cancellationToken);

            Record(orderId, null, FailedDeliveryActionType.Resolved, dto.Note?.Trim(),
                new { dto.Fault, refund.Product, refund.Shipping, returnFee = fee });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await unitOfWork.CommitTransactionAsync();
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync();
            throw new ConflictException("Đơn này đã được chốt xử lý giao thất bại.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }
        return await ToDtoAsync(order, cancellationToken);
    }

    private async Task<Order> LoadAsync(int orderId) =>
        await orders.GetWithFulfillmentAsync(orderId) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

    private static OrderWarehouseShipment FindShipment(Order order, int shipmentId) =>
        order.OrderWarehouses.SelectMany(x => x.Shipments).FirstOrDefault(x => x.Id == shipmentId && x.AftersaleId == null)
        ?? throw new NotFoundException("Không tìm thấy kiện giao hàng của đơn.");

    private static string RequireReason(string? reason)
    {
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 500)
            throw new BadRequestException("Nhập lý do (tối đa 500 ký tự).");
        return text;
    }

    private void Record(int orderId, int? shipmentId, FailedDeliveryActionType action, string? reason, object? detail) =>
        db.Add(new FailedDeliveryAction
        {
            OrderId = orderId, ShipmentId = shipmentId, Action = action, Reason = string.IsNullOrEmpty(reason) ? null : reason,
            UserId = currentUser.UserId, At = Now, Detail = detail == null ? null : JsonSerializer.Serialize(detail)
        });

    private async Task<FailedDeliveryDto> ToDtoAsync(Order order, CancellationToken cancellationToken, IReadOnlyList<CarrierActionResult>? lastResults = null)
    {
        var actions = await db.Set<FailedDeliveryAction>().AsNoTracking().Where(x => x.OrderId == order.Id).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        var shipmentIds = order.OrderWarehouses.SelectMany(x => x.Shipments).Select(x => x.Id).ToList();
        var tracking = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
            .Where(x => shipmentIds.Contains(x.Parcel.OrderWarehouseShipmentId))
            .Select(x => new { x.OrderWarehouseShipmentParcelId, x.TrackingNumber }).ToListAsync(cancellationToken);
        // Tên hàng + SKU cho phiếu nhận lại (kho đếm theo tên, không theo mã dòng đơn)
        var names = await db.Set<OrderItem>().AsNoTracking().Where(x => x.OrderID == order.Id)
            .Select(x => new { x.Id, x.ProductVariants.SKU, x.ProductVariants.Product.ProductName }).ToListAsync(cancellationToken);
        // Tên người thao tác cho nhật ký (một truy vấn cho mọi dòng)
        var userNamesById = await userNames.GetNamesAsync(actions.Select(x => (int?)x.UserId), cancellationToken);
        return new FailedDeliveryDto
        {
            OrderId = order.Id,
            OrderStatus = order.OrderFulfillmentStatus,
            Resolved = actions.Any(x => x.Action == FailedDeliveryActionType.Resolved),
            LastCarrierResults = lastResults?.ToList() ?? [],
            Shipments = order.OrderWarehouses.SelectMany(w => w.Shipments.Where(s => s.AftersaleId == null).Select(s => new FailedDeliveryShipmentDto
            {
                ShipmentId = s.Id,
                WarehouseId = w.WarehouseId,
                ProviderCode = s.ShippingProviderCode,
                ReceivedBack = actions.Any(a => a.ShipmentId == s.Id && a.Action == FailedDeliveryActionType.ReceivedBack),
                Parcels = s.Parcels.Select(p => new FailedDeliveryParcelDto
                {
                    ParcelId = p.Id,
                    Status = p.Status,
                    TrackingCode = tracking.FirstOrDefault(t => t.OrderWarehouseShipmentParcelId == p.Id)?.TrackingNumber,
                    Items = p.ParcelItems.Select(i => new FailedDeliveryParcelItemDto
                    {
                        OrderItemId = i.OrderItemId, Good = i.Quantity,
                        ProductName = names.FirstOrDefault(n => n.Id == i.OrderItemId)?.ProductName,
                        Sku = names.FirstOrDefault(n => n.Id == i.OrderItemId)?.SKU
                    }).ToList()
                }).ToList()
            })).ToList(),
            Actions = actions.Select(x => new FailedDeliveryActionDto
            {
                Action = x.Action, ShipmentId = x.ShipmentId, Reason = x.Reason, UserId = x.UserId, UserName = userNamesById.NameOf(x.UserId), At = x.At, Detail = x.Detail
            }).ToList()
        };
    }
}

public class FailedDeliveryCarrierActionDto
{
    public FailedDeliveryActionType Action { get; set; }
    public string? Reason { get; set; }
}

public class FailedDeliveryReceiptDto
{
    public List<FailedDeliveryReceiptLine>? Lines { get; set; }
    public string? Note { get; set; }
}

public class FailedDeliveryResolveDto
{
    public FailedDeliveryFault Fault { get; set; }
    public string? Note { get; set; }
}

public class FailedDeliveryDto
{
    public int OrderId { get; set; }
    public OrderFulfillmentStatus OrderStatus { get; set; }
    public bool Resolved { get; set; }
    public List<FailedDeliveryShipmentDto> Shipments { get; set; } = [];
    public List<FailedDeliveryActionDto> Actions { get; set; } = [];
    // Kết quả từng mã của lần gọi hãng vừa rồi (DF1)
    public List<CarrierActionResult> LastCarrierResults { get; set; } = [];
}

public class FailedDeliveryShipmentDto
{
    public int ShipmentId { get; set; }
    public int WarehouseId { get; set; }
    public string? ProviderCode { get; set; }
    public bool ReceivedBack { get; set; }
    public List<FailedDeliveryParcelDto> Parcels { get; set; } = [];
}

public class FailedDeliveryParcelDto
{
    public int ParcelId { get; set; }
    public ParcelStatus Status { get; set; }
    public string? TrackingCode { get; set; }
    // Số lượng từng dòng trong kiện (gợi ý phiếu nhận lại: mặc định tất cả tốt) + tên hàng / SKU để kho đếm
    public List<FailedDeliveryParcelItemDto> Items { get; set; } = [];
}

public class FailedDeliveryParcelItemDto : FailedDeliveryReceiptLine
{
    public string? ProductName { get; set; }
    public string? Sku { get; set; }
}

public class FailedDeliveryActionDto
{
    public FailedDeliveryActionType Action { get; set; }
    public int? ShipmentId { get; set; }
    public string? Reason { get; set; }
    public int UserId { get; set; }
    // Tên đăng nhập người thao tác (null = người dùng không còn → màn hình hiện #id)
    public string? UserName { get; set; }
    public DateTime At { get; set; }
    public string? Detail { get; set; }
}

[ApiController]
[Route("api/warehouse/orders/{orderId:int}/failed-delivery")]
public class FailedDeliveryController(IFailedDeliveryService failedDeliveries) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<FailedDeliveryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int orderId, CancellationToken cancellationToken) =>
        Ok(await failedDeliveries.GetAsync(orderId, cancellationToken));

    // DF1: { action: 0 Redeliver | 1 ReturnToSender, reason }
    [HttpPost("shipments/{shipmentId:int}/carrier-action")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<FailedDeliveryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CarrierAction(int orderId, int shipmentId, [FromBody] FailedDeliveryCarrierActionDto dto, CancellationToken cancellationToken) =>
        Ok(await failedDeliveries.RequestCarrierActionAsync(orderId, shipmentId, dto, cancellationToken));

    // DF2: { lines: [{ orderItemId, good, damaged }], note }
    [HttpPost("shipments/{shipmentId:int}/receive")]
    [Authorize(Roles = "Admin,Warehouse")]
    [ProducesResponseType<FailedDeliveryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Receive(int orderId, int shipmentId, [FromBody] FailedDeliveryReceiptDto dto, CancellationToken cancellationToken) =>
        Ok(await failedDeliveries.ReceiveReturnedAsync(orderId, shipmentId, dto, cancellationToken));

    // DF3/DF4: { fault: 0 ShopOrCarrier | 1 Customer, note }
    [HttpPost("resolve")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<FailedDeliveryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resolve(int orderId, [FromBody] FailedDeliveryResolveDto dto, CancellationToken cancellationToken) =>
        Ok(await failedDeliveries.ResolveAsync(orderId, dto, cancellationToken));
}

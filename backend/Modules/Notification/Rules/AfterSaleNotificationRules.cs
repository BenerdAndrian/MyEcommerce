using System.Globalization;
using ef;
using Microsoft.EntityFrameworkCore;

// Vòng đời đổi/trả: khách biết từng bước, admin biết việc cần duyệt/xử lý, kho biết hàng sắp về / cần gửi.
// Sự kiện chỉ mang Id; người nhận đọc từ DB lúc gửi (request không đổi chủ / đơn).
internal sealed record AfterSaleInfo(int Id, int OrderId, int? UserId, AfterSaleType Type, int? WarehouseId, int? HandoverDays, string? Note);

internal static class AfterSaleNotification
{
    public static Task<AfterSaleInfo?> LoadAsync(StoreDbContext db, int afterSaleId, CancellationToken cancellationToken) =>
        db.Set<AfterSales>()
            .AsNoTracking()
            .Where(x => x.Id == afterSaleId)
            .Select(x => new AfterSaleInfo(x.Id, x.OrderId, x.UserId, x.AfterSaleType, x.OptedWarehouseId, x.ReturnHandoverDaysSnapshot, x.ResolutionNote))
            .FirstOrDefaultAsync(cancellationToken);

    // Kho nhận hàng trả đã chọn; chưa chọn → các kho của đơn
    public static async Task<List<int>> WarehouseIdsAsync(StoreDbContext db, AfterSaleInfo info, CancellationToken cancellationToken) =>
        info.WarehouseId is { } id
            ? [id]
            : await db.Set<OrderWarehouse>()
                .Where(x => x.OrderId == info.OrderId)
                .Select(x => x.WarehouseId)
                .Distinct()
                .ToListAsync(cancellationToken);

    public static object Data(AfterSaleInfo info, string link) =>
        new { entityType = "afterSale", entityId = info.Id, orderId = info.OrderId, link };

    // s15v: trả tại quầy của khách vãng lai không có tài khoản → không gửi
    public static List<int> Customer(AfterSaleInfo info) => info.UserId is { } userId ? [userId] : [];

    public static object CustomerData(AfterSaleInfo info) => Data(info, $"/after-sales/{info.Id}");

    public static object AdminData(AfterSaleInfo info) => Data(info, $"/admin/after-sales/{info.Id}");

    public static object WarehouseData(AfterSaleInfo info) => Data(info, $"/warehouse/after-sales/{info.Id}");

    public static string TypeText(AfterSaleType type) => type == AfterSaleType.Exchange ? "đổi hàng" : "trả hàng";

    public static string Money(decimal amount, string? currency) =>
        $"{amount.ToString("#,0.##", CultureInfo.InvariantCulture)} {currency ?? ""}".TrimEnd();
}

public sealed class AfterSaleRequestedNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<AfterSaleRequested>
{
    public async Task HandleAsync(AfterSaleRequested e, CancellationToken cancellationToken)
    {
        var info = await AfterSaleNotification.LoadAsync(db, e.AfterSaleId, cancellationToken);
        if (info == null)
            return;

        var rule = nameof(AfterSaleRequestedNotificationRule);
        var type = AfterSaleNotification.TypeText(info.Type);

        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, rule, "customer"), NotificationTypes.AfterSaleRequested,
            $"Đã gửi yêu cầu {type}", $"Yêu cầu {type} #{info.Id} cho đơn hàng #{info.OrderId} đã được gửi, shop sẽ xem xét sớm.",
            AfterSaleNotification.Customer(info), AfterSaleNotification.CustomerData(info)), cancellationToken);

        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, rule, "shop"), NotificationTypes.AfterSaleRequested,
            $"Yêu cầu {type} mới", $"Đơn hàng #{info.OrderId} có yêu cầu {type} #{info.Id} cần duyệt.",
            await recipients.AdminsAsync(cancellationToken), AfterSaleNotification.AdminData(info)), cancellationToken);
    }
}

public sealed class AfterSaleStatusNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<AfterSaleStatusChanged>
{
    public async Task HandleAsync(AfterSaleStatusChanged e, CancellationToken cancellationToken)
    {
        var info = await AfterSaleNotification.LoadAsync(db, e.AfterSaleId, cancellationToken);
        if (info == null)
            return;

        var rule = nameof(AfterSaleStatusNotificationRule);
        var type = AfterSaleNotification.TypeText(info.Type);

        switch (e.To)
        {
            case AfterSaleRequestStatus.Approved:
                await Customer(NotificationTypes.AfterSaleApproved, $"Yêu cầu {type} đã được duyệt",
                    info.HandoverDays is { } days
                        ? $"Yêu cầu #{info.Id} đã được duyệt. Vui lòng bàn giao hàng cho đơn vị vận chuyển trong {days} ngày."
                        : $"Yêu cầu #{info.Id} đã được duyệt. Vui lòng bàn giao hàng cho đơn vị vận chuyển.");

                await publisher.PublishAsync(new NotificationRequest(
                    OrderNotification.Key(e, rule, "warehouse"), NotificationTypes.AfterSaleReturnIncoming,
                    "Hàng trả sắp về kho",
                    $"Yêu cầu {type} #{info.Id} (đơn hàng #{info.OrderId}) đã được duyệt: chuẩn bị vận đơn trả hàng và nhận hàng.",
                    await recipients.WarehouseStaffAsync(await AfterSaleNotification.WarehouseIdsAsync(db, info, cancellationToken), cancellationToken),
                    AfterSaleNotification.WarehouseData(info)), cancellationToken);
                break;

            case AfterSaleRequestStatus.Declined:
                await Customer(NotificationTypes.AfterSaleDeclined, $"Yêu cầu {type} bị từ chối",
                    string.IsNullOrWhiteSpace(info.Note)
                        ? $"Yêu cầu #{info.Id} cho đơn hàng #{info.OrderId} không được chấp nhận."
                        : $"Yêu cầu #{info.Id} cho đơn hàng #{info.OrderId} không được chấp nhận: {info.Note}");
                break;

            case AfterSaleRequestStatus.ClosedNotReturned:
                await Customer(NotificationTypes.AfterSaleClosed, $"Yêu cầu {type} đã đóng",
                    $"Yêu cầu #{info.Id} đã đóng vì shop không nhận được hàng trả đúng hạn.");
                break;

            case AfterSaleRequestStatus.Completed:
                await Customer(NotificationTypes.AfterSaleCompleted, $"Yêu cầu {type} hoàn tất",
                    $"Yêu cầu #{info.Id} cho đơn hàng #{info.OrderId} đã được xử lý xong.");
                break;

            case AfterSaleRequestStatus.Cancelled:
                await publisher.PublishAsync(new NotificationRequest(
                    OrderNotification.Key(e, rule, "shop"), NotificationTypes.AfterSaleCancelled,
                    $"Khách đã hủy yêu cầu {type}", $"Yêu cầu #{info.Id} (đơn hàng #{info.OrderId}) đã được khách hủy.",
                    await recipients.AdminsAsync(cancellationToken), AfterSaleNotification.AdminData(info)), cancellationToken);
                break;
        }

        Task Customer(NotificationTypes notificationType, string title, string message) =>
            publisher.PublishAsync(new NotificationRequest(
                OrderNotification.Key(e, rule, "customer"), notificationType, title, message,
                AfterSaleNotification.Customer(info), AfterSaleNotification.CustomerData(info)), cancellationToken);
    }
}

public sealed class AfterSaleProgressNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<AfterSaleInspected>,
      IDomainEventHandler<AfterSaleReturnReceived>,
      IDomainEventHandler<AfterSaleHandoverOverdue>,
      IDomainEventHandler<AfterSaleHandoverExtended>,
      IDomainEventHandler<AfterSalePaymentRequired>,
      IDomainEventHandler<AfterSaleReadyToShip>
{
    private const string Rule = nameof(AfterSaleProgressNotificationRule);

    public Task HandleAsync(AfterSaleInspected e, CancellationToken cancellationToken) =>
        WithInfo(e.AfterSaleId, cancellationToken, info => ToCustomer(e, info, NotificationTypes.AfterSaleInspected,
            e.Passed ? "Hàng đạt kiểm định" : "Hàng không đạt kiểm định",
            (e.Passed, info.Type) switch
            {
                (true, AfterSaleType.Return) => $"Hàng trả của yêu cầu #{info.Id} đạt kiểm định, khoản hoàn tiền đang được xử lý.",
                (true, _) => $"Hàng của yêu cầu #{info.Id} đạt kiểm định, shop sẽ gửi hàng thay thế.",
                _ => $"Hàng của yêu cầu #{info.Id} không đạt kiểm định. Shop sẽ báo phí gửi trả lại hàng cho bạn."
            }, cancellationToken));

    public Task HandleAsync(AfterSaleReturnReceived e, CancellationToken cancellationToken) =>
        WithInfo(e.AfterSaleId, cancellationToken, info => ToCustomer(e, info, NotificationTypes.AfterSaleReturnReceived,
            "Shop đã nhận hàng trả", $"Hàng của yêu cầu #{info.Id} đã về kho và đang chờ kiểm định.", cancellationToken));

    public Task HandleAsync(AfterSaleHandoverOverdue e, CancellationToken cancellationToken) =>
        WithInfo(e.AfterSaleId, cancellationToken, async info => await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "shop"), NotificationTypes.AfterSaleHandoverOverdue,
            "Quá hạn bàn giao hàng trả",
            $"Yêu cầu #{info.Id} (đơn hàng #{info.OrderId}) quá hạn bàn giao: gia hạn, xác nhận đã bàn giao hoặc đóng yêu cầu.",
            await recipients.AdminsAsync(cancellationToken), AfterSaleNotification.AdminData(info)), cancellationToken));

    public Task HandleAsync(AfterSaleHandoverExtended e, CancellationToken cancellationToken) =>
        WithInfo(e.AfterSaleId, cancellationToken, info => ToCustomer(e, info, NotificationTypes.AfterSaleHandoverExtended,
            "Gia hạn bàn giao hàng trả", $"Hạn bàn giao hàng của yêu cầu #{info.Id} đã được gia hạn.", cancellationToken));

    public Task HandleAsync(AfterSalePaymentRequired e, CancellationToken cancellationToken) =>
        WithInfo(e.AfterSaleId, cancellationToken, async info =>
        {
            var currency = await db.Set<es.Order>().Where(x => x.Id == info.OrderId).Select(x => x.Currency).FirstOrDefaultAsync(cancellationToken);
            var amount = AfterSaleNotification.Money(e.Amount, currency);

            await ToCustomer(e, info, NotificationTypes.AfterSalePaymentRequired, "Cần thanh toán",
                e.Purpose switch
                {
                    PaymentPurpose.AfterSaleShipping => $"Vui lòng thanh toán phí gửi trả {amount} để nhận lại hàng của yêu cầu #{info.Id}.",
                    PaymentPurpose.AfterSaleReturnShippingDifference =>
                        $"Phí gửi trả hàng do bạn chịu: vui lòng thanh toán {amount} để đơn vị vận chuyển tới lấy hàng (yêu cầu #{info.Id}).",
                    PaymentPurpose.AfterSaleReplacementShipping =>
                        $"Phí gửi hàng đổi thực tế cao hơn số đã thu: vui lòng thanh toán thêm {amount} để shop gửi hàng thay thế (yêu cầu #{info.Id}).",
                    PaymentPurpose.AfterSaleExchangeCharge =>
                        $"Vui lòng thanh toán {amount} (chênh lệch giá và phí gửi hàng đổi) để shop gửi hàng thay thế (yêu cầu #{info.Id}).",
                    _ => $"Hàng đổi có giá cao hơn: vui lòng thanh toán {amount} để shop gửi hàng thay thế (yêu cầu #{info.Id})."
                },
                cancellationToken);
        });

    public Task HandleAsync(AfterSaleReadyToShip e, CancellationToken cancellationToken) =>
        WithInfo(e.AfterSaleId, cancellationToken, async info =>
        {
            var (paidText, staffTitle, staffText) = e.Purpose switch
            {
                AfterSaleShipmentPurpose.SendBack => (
                    $"Đã nhận phí gửi trả của yêu cầu #{info.Id}, shop sẽ gửi lại hàng cho bạn.",
                    "Cần gửi trả hàng cho khách",
                    $"Yêu cầu #{info.Id} (đơn hàng #{info.OrderId}): tạo vận đơn gửi trả hàng không đạt kiểm định."),
                AfterSaleShipmentPurpose.Return => (
                    $"Đã nhận phần chênh phí gửi trả của yêu cầu #{info.Id}, đơn vị vận chuyển sẽ tới lấy hàng.",
                    "Có thể mua nhãn trả hàng",
                    $"Yêu cầu #{info.Id} (đơn hàng #{info.OrderId}): khách đã trả phần chênh phí gửi trả, mua nhãn vận đơn trả hàng."),
                _ => (
                    $"Đã nhận tiền chênh lệch của yêu cầu #{info.Id}, shop sẽ gửi hàng thay thế.",
                    "Cần gửi hàng đổi",
                    $"Yêu cầu #{info.Id} (đơn hàng #{info.OrderId}): tạo vận đơn gửi hàng thay thế.")
            };

            if (e.AfterPayment)
                await ToCustomer(e, info, NotificationTypes.AfterSalePaymentRequired, "Thanh toán thành công", paidText, cancellationToken);

            await publisher.PublishAsync(new NotificationRequest(
                OrderNotification.Key(e, Rule, "warehouse"), NotificationTypes.AfterSaleReadyToShip,
                staffTitle,
                staffText,
                await recipients.WarehouseStaffAsync(await AfterSaleNotification.WarehouseIdsAsync(db, info, cancellationToken), cancellationToken),
                AfterSaleNotification.WarehouseData(info)), cancellationToken);
        });

    private async Task WithInfo(int afterSaleId, CancellationToken cancellationToken, Func<AfterSaleInfo, Task> action)
    {
        var info = await AfterSaleNotification.LoadAsync(db, afterSaleId, cancellationToken);
        if (info != null)
            await action(info);
    }

    private Task ToCustomer(DomainEvent e, AfterSaleInfo info, NotificationTypes type, string title, string message, CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), type, title, message,
            AfterSaleNotification.Customer(info), AfterSaleNotification.CustomerData(info)), cancellationToken);
}

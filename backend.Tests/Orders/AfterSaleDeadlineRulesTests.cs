namespace backend.Tests.Orders;

// Policy 7.2: hạn bàn giao hàng trả (snapshot lúc duyệt), ngoại lệ do admin xử lý
public class AfterSaleDeadlineRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 14, 8, 0, 0, DateTimeKind.Utc);

    private static AfterSales Pending() => new()
    {
        AfterSaleRequestStatus = AfterSaleRequestStatus.Pending,
        InspectionStatus = InspectionStatus.Pending
    };

    private static AfterSales Approved(int handoverDays = 6)
    {
        var afterSale = Pending();
        AfterSaleDeadlineRules.Approve(afterSale, Now, handoverDays);
        return afterSale;
    }

    [Fact]
    public void Approval_snapshots_the_handover_deadline()
    {
        var afterSale = Approved(6);

        Assert.Equal(AfterSaleRequestStatus.Approved, afterSale.AfterSaleRequestStatus);
        Assert.Equal(Now, afterSale.ApprovedAt);
        Assert.Equal(6, afterSale.ReturnHandoverDaysSnapshot);
        Assert.Equal(Now.AddDays(6), afterSale.ReturnHandoverDeadline);
        Assert.Throws<BadRequestException>(() => AfterSaleDeadlineRules.Approve(afterSale, Now, 6));
    }

    [Fact]
    public void Late_webhook_uses_the_carrier_event_time()
    {
        var afterSale = Approved();
        var pickedUp = Now.AddDays(5);

        // Webhook tới sau hạn nhưng carrier đã lấy hàng trong hạn
        Assert.True(AfterSaleDeadlineRules.MarkHandedOver(afterSale, pickedUp));
        Assert.False(AfterSaleDeadlineRules.IsHandoverOverdue(afterSale, Now.AddDays(8)));
        Assert.False(AfterSaleDeadlineRules.FlagIfOverdue(afterSale, Now.AddDays(8)));

        // Sự kiện lặp/muộn hơn không đổi mốc; sự kiện sớm hơn (đến sai thứ tự) thì lấy mốc sớm nhất
        Assert.False(AfterSaleDeadlineRules.MarkHandedOver(afterSale, pickedUp.AddHours(3)));
        Assert.True(AfterSaleDeadlineRules.MarkHandedOver(afterSale, pickedUp.AddHours(-3)));
        Assert.Equal(pickedUp.AddHours(-3), afterSale.ReturnHandedOverAt);
    }

    [Fact]
    public void Overdue_requests_are_flagged_once_and_never_auto_closed()
    {
        var afterSale = Approved();

        Assert.False(AfterSaleDeadlineRules.FlagIfOverdue(afterSale, Now.AddDays(6)));
        Assert.True(AfterSaleDeadlineRules.FlagIfOverdue(afterSale, Now.AddDays(7)));
        Assert.False(AfterSaleDeadlineRules.FlagIfOverdue(afterSale, Now.AddDays(8)));
        Assert.Equal(AfterSaleRequestStatus.Approved, afterSale.AfterSaleRequestStatus);
    }

    [Fact]
    public void Admin_can_extend_from_the_later_of_now_and_the_old_deadline()
    {
        var afterSale = Approved();
        AfterSaleDeadlineRules.FlagIfOverdue(afterSale, Now.AddDays(7));

        AfterSaleDeadlineRules.ExtendHandover(afterSale, Now.AddDays(7), 3, "Carrier hẹn lấy trễ");
        Assert.Equal(Now.AddDays(10), afterSale.ReturnHandoverDeadline);
        Assert.Null(afterSale.HandoverOverdueAt);

        Assert.Throws<BadRequestException>(() => AfterSaleDeadlineRules.ExtendHandover(afterSale, Now, 0, "x"));
    }

    [Fact]
    public void Close_requires_an_overdue_request_with_no_handover()
    {
        var afterSale = Approved();
        Assert.Throws<BadRequestException>(() => AfterSaleDeadlineRules.CloseNotReturned(afterSale, Now.AddDays(1), "x"));

        var handedOver = Approved();
        AfterSaleDeadlineRules.MarkHandedOver(handedOver, Now.AddDays(2));
        Assert.Throws<BadRequestException>(() => AfterSaleDeadlineRules.CloseNotReturned(handedOver, Now.AddDays(9), "x"));

        AfterSaleDeadlineRules.CloseNotReturned(afterSale, Now.AddDays(7), "Khách không gửi hàng");
        Assert.Equal(AfterSaleRequestStatus.ClosedNotReturned, afterSale.AfterSaleRequestStatus);
        Assert.False(AfterSaleDeadlineRules.IsAwaitingReturn(afterSale));
    }
}

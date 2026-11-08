using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Payments;

// COD bước 3 (design/cod.md, user chọn đối soát tự động qua API 2026-11-06): kiện đã giao → hỏi hãng (chỉ đọc) tiền đã chuyển về chưa;
// đúng số → giao dịch + đơn "đã thanh toán" khi đủ mọi kiện; lệch → cần kiểm tra, Admin xác nhận tay.
public class CodReconcileTests
{
    // Nguồn COD giả cho hãng giả "EasyPost" của harness: mọi mã vận đơn trả cùng một trạng thái (đổi được giữa các bước)
    internal sealed class FakeCodSource : ICarrierCodSource
    {
        public CarrierCodStatus? Status { get; set; }
        public Exception? Fail { get; set; }
        public int Calls { get; private set; }
        public string ProviderCode => "EasyPost";
        public Task<CarrierCodStatus?> GetAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
        {
            Calls++;
            return Fail != null ? Task.FromException<CarrierCodStatus?>(Fail) : Task.FromResult(Status);
        }
    }

    private static ICodReconcileService Reconcile(IServiceProvider sp) => sp.GetRequiredService<ICodReconcileService>();

    internal static async Task<(AppHarness App, FakeCodSource Source, int OrderId, decimal Total, List<int> Parcels)> DeliveredCodOrderAsync()
    {
        var source = new FakeCodSource();
        var app = await CodWorkflowTests.CodAppAsync(s => s.AddScoped<ICarrierCodSource>(_ => source));
        var (orderId, _, tracking) = await CodWorkflowTests.LabelledCodOrderAsync(app);
        await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = tracking, Status = ShipmentStatus.Delivered, OccurredAt = DateTime.UtcNow }, default));
        await using var db = app.CreateDbContext();
        var total = (await db.Set<es.Order>().SingleAsync(x => x.Id == orderId)).TotalAmount;
        var parcels = await db.Set<Parcel>().Where(x => x.CodAmount > 0).Select(x => x.Id).ToListAsync();
        return (app, source, orderId, total, parcels);
    }

    private static async Task<int> RunAsync(AppHarness app, DateTime now)
    {
        var due = await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, now, 50, default));
        foreach (var candidate in due)
            await app.RunAsync(sp => Reconcile(sp).ReconcileAsync(candidate, default));
        return due.Count;
    }

    private static async Task<(es.Order Order, es.Payment Payment, List<Parcel> Parcels, int Transactions)> StateAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var payment = await db.Set<es.Payment>().AsNoTracking().SingleAsync(x => x.OrderId == orderId);
        return (await db.Set<es.Order>().AsNoTracking().SingleAsync(x => x.Id == orderId), payment,
            await db.Set<Parcel>().AsNoTracking().Where(x => x.CodAmount > 0).ToListAsync(),
            await db.Set<PaymentTransaction>().CountAsync(x => x.PaymentId == payment.Id && x.ProviderTransactionId != null && x.ProviderTransactionId.StartsWith("EasyPost:")));
    }

    [Fact]
    public async Task Transferred_money_marks_the_order_paid_once_and_waiting_parcels_are_asked_again_later()
    {
        var (app, source, orderId, total, parcels) = await DeliveredCodOrderAsync();
        await using var _ = app;
        var parcelAmount = (await StateAsync(app, orderId)).Parcels.Single().CodAmount!.Value;

        // Hãng chưa chuyển tiền: chưa trả, hẹn hỏi lại sau RecheckHours (12 giờ)
        source.Status = new CarrierCodStatus(parcelAmount, true, DateTime.UtcNow, false, null);
        Assert.Equal(1, await RunAsync(app, DateTime.UtcNow));
        var state = await StateAsync(app, orderId);
        Assert.Equal(PaymentStatus.Pending, state.Payment.PaymentStatus);
        Assert.NotNull(state.Parcels.Single().CodCollectedAt);
        Assert.Equal(0, await RunAsync(app, DateTime.UtcNow.AddHours(1)));

        // Đã chuyển đúng số → giao dịch + đơn đã thanh toán; lượt sau không hỏi nữa, không ghi trùng
        source.Status = new CarrierCodStatus(parcelAmount, true, DateTime.UtcNow, true, DateTime.UtcNow);
        Assert.Equal(1, await RunAsync(app, DateTime.UtcNow.AddHours(13)));
        state = await StateAsync(app, orderId);
        Assert.Equal((PaymentStatus.Paid, PaymentStatus.Paid, 1), (state.Payment.PaymentStatus, state.Order.PaymentStatus, state.Transactions));
        Assert.Equal(total, state.Parcels.Sum(x => x.CodTransferredAmount));
        Assert.Equal(0, await RunAsync(app, DateTime.UtcNow.AddDays(3)));
        app.ActAs(1, "Admin");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Reconcile(sp).ConfirmManuallyAsync(parcels[0],
            new CodManualConfirmRequest { Amount = 1, Reference = "GHN-PHIEN-1", Reason = "Bấm lại lần hai" }, default)));
    }

    [Fact]
    public async Task Amount_mismatch_is_flagged_for_review_and_an_admin_confirms_it_manually()
    {
        var (app, source, orderId, _, parcels) = await DeliveredCodOrderAsync();
        await using var _ = app;
        source.Status = new CarrierCodStatus(1_000m, true, DateTime.UtcNow, true, DateTime.UtcNow);
        await RunAsync(app, DateTime.UtcNow);

        var state = await StateAsync(app, orderId);
        Assert.Equal(PaymentStatus.Pending, state.Payment.PaymentStatus);
        Assert.Contains("Hãng báo thu hộ", state.Parcels.Single().CodReviewReason);
        Assert.Equal(0, await RunAsync(app, DateTime.UtcNow.AddDays(2)));   // không tự hỏi / tự sửa nữa

        app.ActAs(1, "Admin");
        var review = await app.RunAsync(sp => Reconcile(sp).ListAsync(CodParcelState.Review, default));
        Assert.Equal(parcels, review.Select(x => x.ParcelId).ToList());
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reconcile(sp).ConfirmManuallyAsync(parcels[0],
            new CodManualConfirmRequest { Amount = 5, Reference = "x", Reason = "ngắn" }, default)));
        var confirmed = await app.RunAsync(sp => Reconcile(sp).ConfirmManuallyAsync(parcels[0],
            new CodManualConfirmRequest { Amount = state.Parcels.Single().CodAmount!.Value, Reference = "GHN-PHIEN-77", Reason = "Đối chiếu sao kê ngân hàng, hãng nhập sai số" }, default));
        Assert.Equal((null, "GHN-PHIEN-77"), (confirmed.ReviewReason, (await StateAsync(app, orderId)).Payment.ProviderTransactionId));
        Assert.Equal(PaymentStatus.Paid, (await StateAsync(app, orderId)).Order.PaymentStatus);
    }

    [Fact]
    public void Carrier_dates_mismatch_and_completion_rules()
    {
        Assert.Null(CodReconcileRules.CarrierDate(new DateTime(1, 1, 1)));
        Assert.Null(CodReconcileRules.CarrierDate(null));
        Assert.NotNull(CodReconcileRules.CarrierDate(new DateTime(2026, 11, 6)));
        Assert.Null(CodReconcileRules.Mismatch(150_000.4m, 150_000m));
        Assert.NotNull(CodReconcileRules.Mismatch(150_000m, 140_000m));
        Assert.True(CodReconcileRules.FullyTransferred([(100m, DateTime.UtcNow), (null, null), (0m, null)]));
        Assert.False(CodReconcileRules.FullyTransferred([(100m, DateTime.UtcNow), (50m, null)]));
        Assert.False(CodReconcileRules.FullyTransferred([(null, null)]));
    }

    // Một lượt của worker: lỗi hãng không làm hỏng lượt (đơn chưa trả, lượt sau hỏi lại); hãng không trả lời → hẹn hỏi lại
    // sau RecheckHours; con trỏ đi tiếp khi lô đầy, về 0 khi hết; tiền về → đơn đã thanh toán
    [Fact]
    public async Task Worker_pass_survives_carrier_errors_reschedules_silent_carriers_and_pages_with_a_cursor()
    {
        var (app, source, orderId, _, parcels) = await DeliveredCodOrderAsync();
        await using var _ = app;
        await using var scope = app.CreateScope();
        var worker = new CodReconcileWorker(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new CodReconcileOptions { BatchSize = 1, RecheckHours = 12 }), TimeProvider.System, NullLogger<CodReconcileWorker>.Instance);
        var parcelAmount = (await StateAsync(app, orderId)).Parcels.Single().CodAmount!.Value;

        // Hãng lỗi: lượt chạy xong không ném lỗi, lô đầy (1/1) → con trỏ = kiện vừa xét; từ con trỏ đó không còn gì → về 0
        source.Fail = new HttpRequestException("GHN 502");
        Assert.Equal(parcels[0], await worker.RunOnceAsync(0, default));
        Assert.Equal(0, await worker.RunOnceAsync(parcels[0], default));
        Assert.Equal(PaymentStatus.Pending, (await StateAsync(app, orderId)).Payment.PaymentStatus);

        // Lỗi không đặt lịch hỏi lại → lượt kế hỏi ngay; hãng không trả lời (null) → hẹn sau 12 giờ, lượt kế không hỏi
        source.Fail = null;
        source.Status = null;
        var calls = source.Calls;
        await worker.RunOnceAsync(0, default);
        Assert.Equal(calls + 1, source.Calls);
        Assert.True((await StateAsync(app, orderId)).Parcels.Single().CodNextCheckAt > DateTime.UtcNow.AddHours(11));
        await worker.RunOnceAsync(0, default);
        Assert.Equal(calls + 1, source.Calls);

        // Tới hạn + tiền đã về → đơn đã thanh toán qua lượt worker
        await using (var db = app.CreateDbContext())
        {
            var parcel = await db.Set<Parcel>().SingleAsync(x => x.Id == parcels[0]);
            parcel.CodNextCheckAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        source.Status = new CarrierCodStatus(parcelAmount, true, DateTime.UtcNow, true, DateTime.UtcNow);
        await worker.RunOnceAsync(0, default);
        var state = await StateAsync(app, orderId);
        Assert.Equal((PaymentStatus.Paid, PaymentStatus.Paid, 1), (state.Payment.PaymentStatus, state.Order.PaymentStatus, state.Transactions));
    }

    // Kiện chưa giao xong (chưa có tiền thu hộ): Admin không xác nhận tay được, đơn giữ nguyên chưa trả
    [Fact]
    public async Task Manual_confirm_is_refused_before_the_parcel_is_delivered()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();
        var (orderId, _, _) = await CodWorkflowTests.LabelledCodOrderAsync(app);
        int parcelId;
        await using (var db = app.CreateDbContext())
            parcelId = await db.Set<Parcel>().Where(x => x.CodAmount > 0).Select(x => x.Id).SingleAsync();

        app.ActAs(1, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reconcile(sp).ConfirmManuallyAsync(parcelId,
            new CodManualConfirmRequest { Amount = 100_000, Reference = "GHN-PHIEN-9", Reason = "Bấm nhầm trước khi giao xong" }, default)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Reconcile(sp).ConfirmManuallyAsync(999_999,
            new CodManualConfirmRequest { Amount = 100_000, Reference = "GHN-PHIEN-9", Reason = "Kiện không tồn tại trong hệ thống" }, default)));
        Assert.Equal(PaymentStatus.Pending, (await StateAsync(app, orderId)).Payment.PaymentStatus);
    }
}

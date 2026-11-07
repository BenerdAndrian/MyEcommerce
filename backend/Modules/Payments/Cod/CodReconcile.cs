using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// COD bước 3 (design/cod.md §2.3–2.4, user chọn đối soát tự động qua API 2026-11-06): kiện COD đã giao → hỏi hãng (CHỈ ĐỌC)
// đã thu / đã chuyển tiền về chưa. Đã chuyển đúng số → ghi giao dịch; mọi kiện COD của đơn đã chuyển → đơn "đã thanh toán".
// Lệch số tiền → cờ cần kiểm tra (không tự sửa); Admin xác nhận tay (ai / lý do / mã chứng từ). Không tạo / hủy đơn ở hãng.
public sealed class CodReconcileOptions
{
    public const string SectionName = "Payments:Cod:Reconcile";

    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 60;
    // Kiện chưa thấy tiền về: hỏi lại sau ngần này giờ (hãng chuyển tiền theo phiên, thường vài ngày)
    public int RecheckHours { get; set; } = 12;
    public int BatchSize { get; set; } = 50;
}

// Tiền thu hộ của một đơn ở hãng. Ngày chưa có = null.
public sealed record CarrierCodStatus(decimal Amount, bool Collected, DateTime? CollectedAt, bool Transferred, DateTime? TransferredAt);

// Điểm mở rộng: mỗi hãng có thu hộ cài một nguồn (chỉ đọc). null = không hỏi được lúc này.
public interface ICarrierCodSource
{
    string ProviderCode { get; }
    Task<CarrierCodStatus?> GetAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken);
}

public sealed class GhnCodSource(GhnProvider ghn, StoreDbContext db) : ICarrierCodSource
{
    public string ProviderCode => GhnProvider.Code;

    public async Task<CarrierCodStatus?> GetAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
    {
        if (!ghn.IsConfigured)
            return null;
        var shopId = await db.Set<WarehouseShippingProvider>()
            .Where(x => x.WarehouseId == warehouseId && x.ShipmentProvider.ShipmentProviderCode == GhnProvider.Code)
            .Select(x => x.ExternalShopId)
            .FirstOrDefaultAsync(cancellationToken);
        var detail = await ghn.GetOrderDetailAsync(trackingNumber, shopId, cancellationToken);
        return detail == null
            ? null
            : new CarrierCodStatus(detail.CodAmount, detail.IsCodCollected, CodReconcileRules.CarrierDate(detail.CodCollectDate),
                detail.IsCodTransferred, CodReconcileRules.CarrierDate(detail.CodTransferDate));
    }
}

public static class CodReconcileRules
{
    // GHN dùng null hoặc 0001-01-01 cho "chưa có"
    public static DateTime? CarrierDate(DateTime? value) => value is { Year: > 1 } d ? d : null;

    // Lý do cần kiểm tra khi số hãng báo khác số đã chốt (so ở đơn vị đồng)
    public static string? Mismatch(decimal expected, decimal reported) =>
        decimal.Round(expected, 0) == decimal.Round(reported, 0)
            ? null
            : $"Hãng báo thu hộ {reported:#,0} ₫, đơn cần thu {expected:#,0} ₫.";

    // Đơn đã nhận đủ tiền thu hộ: có kiện COD và mọi kiện COD đã có tiền chuyển về
    public static bool FullyTransferred(IReadOnlyCollection<(decimal? CodAmount, DateTime? TransferredAt)> parcels)
    {
        var cod = parcels.Where(x => x.CodAmount > 0m).ToList();
        return cod.Count > 0 && cod.All(x => x.TransferredAt != null);
    }
}

public sealed record CodReconcileCandidate(int ParcelId, string TrackingNumber, string ProviderCode, int WarehouseId);

public class CodParcelDto
{
    public int ParcelId { get; set; }
    public int OrderId { get; set; }
    public string? TrackingNumber { get; set; }
    public string? ProviderCode { get; set; }
    public decimal CodAmount { get; set; }
    public DateTime? CollectedAt { get; set; }
    public DateTime? TransferredAt { get; set; }
    public decimal? TransferredAmount { get; set; }
    public string? ReviewReason { get; set; }
}

public class CodManualConfirmRequest
{
    public decimal Amount { get; set; }
    // Mã phiên chuyển tiền / chứng từ của hãng
    public string Reference { get; set; } = "";
    public string Reason { get; set; } = "";
}

public enum CodParcelState { Awaiting = 0, Review = 1, Transferred = 2 }

public interface ICodReconcileService
{
    Task<List<CodReconcileCandidate>> GetDueAsync(int afterParcelId, DateTime now, int take, CancellationToken ct);
    // true = kiện đã ghi nhận tiền về hoặc gắn cờ kiểm tra
    Task<bool> ReconcileAsync(CodReconcileCandidate candidate, CancellationToken ct);
    Task<List<CodParcelDto>> ListAsync(CodParcelState state, CancellationToken ct);
    Task<CodParcelDto> ConfirmManuallyAsync(int parcelId, CodManualConfirmRequest request, CancellationToken ct);
}

public sealed class CodReconcileService(
    StoreDbContext db,
    IEnumerable<ICarrierCodSource> sources,
    IUnitOfWork unitOfWork,
    ICurrentUserService currentUser,
    TimeProvider time,
    IOptions<CodReconcileOptions> options) : ICodReconcileService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<List<CodReconcileCandidate>> GetDueAsync(int afterParcelId, DateTime now, int take, CancellationToken ct)
    {
        var rows = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
            .Where(x => x.OrderWarehouseShipmentParcelId > afterParcelId && x.TrackingNumber != null
                        && x.Parcel.CodAmount > 0m && x.Parcel.CodTransferredAt == null && x.Parcel.CodReviewReason == null
                        && x.Parcel.Status == ParcelStatus.Delivered
                        && (x.Parcel.CodNextCheckAt == null || x.Parcel.CodNextCheckAt <= now))
            .OrderBy(x => x.OrderWarehouseShipmentParcelId)
            .Take(Math.Clamp(take, 1, 500))
            .Select(x => new
            {
                ParcelId = x.OrderWarehouseShipmentParcelId,
                x.TrackingNumber,
                x.Parcel.OrderWarehouseShipment.ShippingProviderCode,
                x.Parcel.OrderWarehouseShipment.OrderWarehouse.WarehouseId
            })
            .ToListAsync(ct);
        return rows.Select(x => new CodReconcileCandidate(x.ParcelId, x.TrackingNumber!, x.ShippingProviderCode ?? "EasyPost", x.WarehouseId)).ToList();
    }

    public async Task<bool> ReconcileAsync(CodReconcileCandidate candidate, CancellationToken ct)
    {
        var source = sources.FirstOrDefault(x => string.Equals(x.ProviderCode, candidate.ProviderCode, StringComparison.OrdinalIgnoreCase));
        var parcel = await db.Set<Parcel>().SingleAsync(x => x.Id == candidate.ParcelId, ct);
        var status = source == null ? null : await source.GetAsync(candidate.TrackingNumber, candidate.WarehouseId, ct);
        parcel.CodNextCheckAt = Now.AddHours(Math.Max(1, options.Value.RecheckHours));
        if (status == null)
        {
            await db.SaveChangesAsync(ct);
            return false;
        }

        if (status.Collected)
            parcel.CodCollectedAt ??= status.CollectedAt ?? Now;
        if (CodReconcileRules.Mismatch(parcel.CodAmount!.Value, status.Amount) is { } mismatch)
        {
            parcel.CodReviewReason = mismatch;
            await db.SaveChangesAsync(ct);
            return true;
        }
        if (!status.Transferred)
        {
            await db.SaveChangesAsync(ct);
            return false;
        }
        await db.SaveChangesAsync(ct);
        return await ApplyTransferAsync(parcel.Id, status.Amount, status.TransferredAt ?? Now, $"{candidate.ProviderCode}:{candidate.TrackingNumber}", null, ct);
    }

    public async Task<List<CodParcelDto>> ListAsync(CodParcelState state, CancellationToken ct)
    {
        var query = db.Set<Parcel>().AsNoTracking().Where(x => x.CodAmount > 0m);
        query = state switch
        {
            CodParcelState.Review => query.Where(x => x.CodTransferredAt == null && x.CodReviewReason != null),
            CodParcelState.Transferred => query.Where(x => x.CodTransferredAt != null),
            _ => query.Where(x => x.CodTransferredAt == null && x.CodReviewReason == null && x.Status == ParcelStatus.Delivered)
        };
        return await query.OrderBy(x => x.Id).Take(500).Select(x => new CodParcelDto
        {
            ParcelId = x.Id,
            OrderId = x.OrderWarehouseShipment.OrderWarehouse.OrderId,
            TrackingNumber = db.Set<OrderWarehouseShipmentParcelProvider>().Where(p => p.OrderWarehouseShipmentParcelId == x.Id).Select(p => p.TrackingNumber).FirstOrDefault(),
            ProviderCode = x.OrderWarehouseShipment.ShippingProviderCode,
            CodAmount = x.CodAmount!.Value,
            CollectedAt = x.CodCollectedAt,
            TransferredAt = x.CodTransferredAt,
            TransferredAmount = x.CodTransferredAmount,
            ReviewReason = x.CodReviewReason
        }).ToListAsync(ct);
    }

    // Admin xác nhận tay (lệch tiền / hãng không trả trạng thái): số tiền thực nhận + mã chứng từ + lý do
    public async Task<CodParcelDto> ConfirmManuallyAsync(int parcelId, CodManualConfirmRequest request, CancellationToken ct)
    {
        var reference = request.Reference?.Trim() ?? "";
        var reason = request.Reason?.Trim() ?? "";
        if (request.Amount <= 0m || reference.Length is < 3 or > 100 || reason.Length is < 10 or > 500)
            throw new BadRequestException("Nhập số tiền thực nhận (> 0), mã chứng từ của hãng (3–100 ký tự) và lý do (10–500 ký tự).");
        var parcel = await db.Set<Parcel>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == parcelId && x.CodAmount > 0m, ct)
                     ?? throw new NotFoundException("Không tìm thấy kiện thu hộ.");
        if (parcel.Status != ParcelStatus.Delivered)
            throw new BadRequestException("Kiện chưa giao thành công, chưa có tiền thu hộ để xác nhận.");
        if (!await ApplyTransferAsync(parcelId, request.Amount, Now, reference, (currentUser.UserId, reason), ct))
            throw new ConflictException("Tiền thu hộ của kiện này đã được ghi nhận.");
        return (await ListAsync(CodParcelState.Transferred, ct)).Single(x => x.ParcelId == parcelId);
    }

    // ⚙️ Một chỗ ghi tiền về (tự động + tay): giữ kiện bằng UPDATE có điều kiện (CodTransferredAt IS NULL) → hai lượt cùng lúc chỉ một
    // bên ghi; cùng transaction: giao dịch Paid + (đủ mọi kiện COD) khoản thanh toán và đơn "đã thanh toán".
    private async Task<bool> ApplyTransferAsync(int parcelId, decimal amount, DateTime at, string reference,
        (int UserId, string Reason)? manual, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync();
        try
        {
            var claimed = await db.Set<Parcel>()
                .Where(x => x.Id == parcelId && x.CodTransferredAt == null)
                .ExecuteUpdateAsync(x => x
                    .SetProperty(p => p.CodTransferredAt, at)
                    .SetProperty(p => p.CodTransferredAmount, amount)
                    .SetProperty(p => p.CodReviewReason, (string?)null)
                    .SetProperty(p => p.CodConfirmedByUserId, manual == null ? null : manual.Value.UserId)
                    .SetProperty(p => p.CodConfirmNote, manual == null ? null : manual.Value.Reason), ct);
            if (claimed == 0)
            {
                await unitOfWork.RollbackTransactionAsync();
                return false;
            }

            var orderId = await db.Set<Parcel>().Where(x => x.Id == parcelId)
                .Select(x => x.OrderWarehouseShipment.OrderWarehouse.OrderId).SingleAsync(ct);
            var payment = await db.Set<Payment>()
                .SingleAsync(x => x.OrderId == orderId && x.Purpose == PaymentPurpose.Order && x.PaymentMethods.PaymentMethodType == PaymentMethodType.Cod, ct);
            db.Add(new PaymentTransaction
            {
                PaymentId = payment.Id, PaymentStatus = PaymentStatus.Paid, Amount = amount, ProviderTransactionId = reference, CreatedAt = Now
            });

            var parcels = await db.Set<Parcel>().AsNoTracking()
                .Where(x => x.OrderWarehouseShipment.OrderWarehouse.OrderId == orderId && x.OrderWarehouseShipment.AftersaleId == null)
                .Select(x => new { x.CodAmount, x.CodTransferredAt })
                .ToListAsync(ct);
            // Chưa ghi nhận tiền về (PaidAt) chứ không phải "còn Pending": khách trả hàng trước khi hãng chuyển tiền thì khoản hoàn
            // có thể đã xong (payment PartiallyRefunded / Refunded) — vẫn ghi tiền về, giữ trạng thái hoàn đã có (design/cod.md §6)
            if (payment.PaidAt == null
                && CodReconcileRules.FullyTransferred(parcels.Select(x => (x.CodAmount, x.CodTransferredAt)).ToList()))
            {
                var order = await db.Set<Order>().SingleAsync(x => x.Id == orderId, ct);
                if (payment.PaymentStatus == PaymentStatus.Pending)
                    payment.PaymentStatus = PaymentStatus.Paid;
                if (order.PaymentStatus == PaymentStatus.Pending)
                    order.PaymentStatus = PaymentStatus.Paid;
                payment.PaidAt = at;
                payment.ProviderTransactionId = reference;
                order.UpdatedAt = Now;
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync();
            return true;
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }
}

public sealed class CodReconcileWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<CodReconcileOptions> options,
    TimeProvider timeProvider,
    ILogger<CodReconcileWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
            return;
        var cursor = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                cursor = await RunOnceAsync(cursor, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi khi quét kiện thu hộ cần đối soát.");
            }
        }
    }

    // Một lượt: tối đa BatchSize kiện sau con trỏ, mỗi kiện một scope (lỗi kiện này không ảnh hưởng kiện khác). Tách ra để test.
    internal async Task<int> RunOnceAsync(int cursor, CancellationToken stoppingToken)
    {
        var batchSize = Math.Max(1, options.Value.BatchSize);
        List<CodReconcileCandidate> due;
        using (var scope = scopeFactory.CreateScope())
            due = await scope.ServiceProvider.GetRequiredService<ICodReconcileService>()
                .GetDueAsync(cursor, timeProvider.GetUtcNow().UtcDateTime, batchSize, stoppingToken);

        foreach (var candidate in due)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ICodReconcileService>().ReconcileAsync(candidate, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Không đối soát được thu hộ {TrackingNumber} ({Error}).", candidate.TrackingNumber, ex.GetType().Name);
            }
        }
        return due.Count < batchSize ? 0 : due[^1].ParcelId;
    }
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/cod/parcels")]
public class CodParcelsController(ICodReconcileService reconcile) : ControllerBase
{
    // GET api/admin/cod/parcels?state=Awaiting|Review|Transferred — kiện thu hộ chờ tiền về / cần kiểm tra / đã nhận
    [HttpGet]
    public async Task<ActionResult<List<CodParcelDto>>> List([FromQuery] CodParcelState state, CancellationToken ct) =>
        Ok(await reconcile.ListAsync(state, ct));

    // POST api/admin/cod/parcels/{parcelId}/confirm — Admin xác nhận tay tiền thu hộ đã về (số tiền, mã chứng từ, lý do)
    [HttpPost("{parcelId:int}/confirm")]
    public async Task<ActionResult<CodParcelDto>> Confirm(int parcelId, CodManualConfirmRequest request, CancellationToken ct) =>
        Ok(await reconcile.ConfirmManuallyAsync(parcelId, request, ct));
}

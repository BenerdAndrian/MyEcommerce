using System.Globalization;
using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// VX8b (design/seller-verification.md §9, user duyệt 2026-10-31): nhật ký đơn BẤT BIẾN — ai, lúc nào, lý do, trước / sau — cho mọi lần đổi
// trạng thái / thanh toán / tiền của đơn. Ghi ở MỘT chỗ (bộ chặn SaveChanges theo scope request) nên mọi luồng (service, webhook, worker)
// đều có dấu vết mà không phải sửa từng chỗ; hai chỗ UPDATE hàng loạt của POS ghi tay qua OrderAudit.Add. Không có API sửa / xóa.
public class OrderAuditEntry : Entity
{
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    // created | status | payment | returnStatus | total | discount | shippingFee | loyaltyDiscount
    public string Field { get; set; } = "";
    public string? Before { get; set; }
    public string? After { get; set; }
    // null = hệ thống (worker, webhook, sự kiện)
    public int? ActorUserId { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class OrderAuditEntryConfiguration : IEntityTypeConfiguration<OrderAuditEntry>
{
    public void Configure(EntityTypeBuilder<OrderAuditEntry> b)
    {
        b.ToTable("OrderAuditEntries");
        b.Property(x => x.Field).HasMaxLength(40).IsRequired();
        b.Property(x => x.Before).HasMaxLength(100);
        b.Property(x => x.After).HasMaxLength(100);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasIndex(x => new { x.OrderId, x.Id });
        b.HasIndex(x => new { x.ActorUserId, x.CreatedAt });
        b.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

// Lý do cho lần lưu kế tiếp (scoped theo request): service đặt trước khi SaveChanges, bộ chặn dùng rồi xóa
public sealed class OrderAuditContext
{
    public string? Reason { get; private set; }

    public void Use(string? reason) => Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim() is { Length: > 500 } r ? r[..500] : reason.Trim();
    internal void Clear() => Reason = null;
}

public static class OrderAudit
{
    // Trường theo dõi trên Order → tên trong nhật ký
    internal static readonly (string Property, string Field)[] Tracked =
    [
        (nameof(Order.OrderFulfillmentStatus), "status"), (nameof(Order.PaymentStatus), "payment"), (nameof(Order.OrderReturnStatus), "returnStatus"),
        (nameof(Order.TotalAmount), "total"), (nameof(Order.DiscountAmount), "discount"), (nameof(Order.ShippingFee), "shippingFee"),
        (nameof(Order.LoyaltyDiscountAmount), "loyaltyDiscount")
    ];

    public static string? Text(object? value) => value switch
    {
        null => null,
        decimal d => d.ToString("0.##", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()
    };

    // Cho UPDATE hàng loạt (ExecuteUpdate không qua bộ chặn): thêm dòng nhật ký vào cùng lần lưu / transaction của caller
    public static void Add(DbContext db, int orderId, string field, object? before, object? after, int? actorUserId, string? reason, DateTime now) =>
        db.Set<OrderAuditEntry>().Add(new OrderAuditEntry
        {
            OrderId = orderId, Field = field, Before = Text(before), After = Text(after), ActorUserId = actorUserId,
            Reason = reason is { Length: > 500 } ? reason[..500] : reason, CreatedAt = now
        });
}

// Scoped: biết người đang thao tác của request (hoặc hub). Gắn vào DbContext ở Program.cs / AppHarness.
public sealed class OrderAuditInterceptor(ICurrentUserService currentUser, OrderAuditContext context, TimeProvider time) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Record(DbContext? db)
    {
        if (db == null)
            return;
        db.ChangeTracker.DetectChanges();
        var orders = db.ChangeTracker.Entries<Order>().Where(x => x.State is EntityState.Added or EntityState.Modified).ToList();
        if (orders.Count == 0)
            return;
        var now = time.GetUtcNow().UtcDateTime;
        var actor = Actor();
        var reason = context.Reason;
        foreach (var entry in orders)
        {
            if (entry.State == EntityState.Added)
            {
                db.Set<OrderAuditEntry>().Add(new OrderAuditEntry
                {
                    Order = entry.Entity, Field = "created", After = OrderAudit.Text(entry.Entity.TotalAmount), ActorUserId = actor, Reason = reason, CreatedAt = now
                });
                continue;
            }
            foreach (var (property, field) in OrderAudit.Tracked)
            {
                var prop = entry.Property(property);
                if (prop.IsModified && !Equals(prop.OriginalValue, prop.CurrentValue))
                    OrderAudit.Add(db, entry.Entity.Id, field, prop.OriginalValue, prop.CurrentValue, actor, reason, now);
            }
        }
        context.Clear();
    }

    private int? Actor()
    {
        try { return currentUser.UserId; }
        catch (UnauthorizedAccessException) { return null; }   // worker / webhook / sự kiện = hệ thống
    }
}

public class OrderAuditEntryDto
{
    public int Id { get; set; }
    public string Field { get; set; } = "";
    public string? Before { get; set; }
    public string? After { get; set; }
    public int? ActorUserId { get; set; }
    public string? ActorName { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
}

public interface IOrderAuditService
{
    Task<List<OrderAuditEntryDto>> ForOrderAsync(int orderId, CancellationToken ct = default);
}

// Xem: Admin / kế toán mọi đơn; quản lý cửa hàng các đơn của cửa hàng mình (đơn tại quầy / nhận tại cửa hàng)
public sealed class OrderAuditService(StoreDbContext db, ICurrentUserService currentUser, IStoreAccessCheck stores) : IOrderAuditService
{
    public async Task<List<OrderAuditEntryDto>> ForOrderAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking().Where(x => x.Id == orderId).Select(x => new { x.StoreId, x.PickupStoreId }).SingleOrDefaultAsync(ct)
                    ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        var storeId = order.StoreId ?? order.PickupStoreId;
        if (!currentUser.IsInRole("Admin") && !currentUser.IsInRole("Accountant")
            && !(storeId is { } id && await stores.CanManageAsync(id, ct)))
            throw new ForbiddenException("Không có quyền xem nhật ký đơn này.");
        return await (from entry in db.Set<OrderAuditEntry>().AsNoTracking()
                      where entry.OrderId == orderId
                      join user in db.Users on entry.ActorUserId equals user.Id into users
                      from user in users.DefaultIfEmpty()
                      orderby entry.Id
                      select new OrderAuditEntryDto
                      {
                          Id = entry.Id, Field = entry.Field, Before = entry.Before, After = entry.After, ActorUserId = entry.ActorUserId,
                          ActorName = user == null ? null : user.UserName, Reason = entry.Reason, CreatedAt = entry.CreatedAt
                      }).Take(500).ToListAsync(ct);
    }
}

// Lõi không biết module cửa hàng: hỏi "quản lý được cửa hàng này không" (module Stores cài; mặc định không)
public interface IStoreAccessCheck
{
    Task<bool> CanManageAsync(int storeId, CancellationToken ct = default);
}

public sealed class NoStoreAccessCheck : IStoreAccessCheck
{
    public Task<bool> CanManageAsync(int storeId, CancellationToken ct = default) => Task.FromResult(false);
}

// Lõi kiểm "cửa hàng này có tồn tại không" mà không đọc bảng của module Stores (module cài; mặc định không có cửa hàng nào)
public interface IStoreDirectory
{
    Task<bool> ExistsAsync(int storeId, bool activeOnly, CancellationToken ct = default);
}

public sealed class NoStores : IStoreDirectory
{
    public Task<bool> ExistsAsync(int storeId, bool activeOnly, CancellationToken ct = default) => Task.FromResult(false);
}

[ApiController]
[Authorize]
public class OrderAuditController(IOrderAuditService audit) : ControllerBase
{
    [HttpGet("api/orders/{orderId:int}/audit")]
    [ProducesResponseType<List<OrderAuditEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForOrder(int orderId, CancellationToken ct) => Ok(await audit.ForOrderAsync(orderId, ct));
}

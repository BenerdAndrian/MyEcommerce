using es;

// Quy tắc khóa / đóng tài khoản (user duyệt s15c, 2026-10-21) — thuần, không I/O, mọi luồng gọi chung:
// - Khóa: chỉ Admin, bắt buộc lý do; không tự khóa mình; không khóa Admin còn hoạt động cuối cùng. Khóa đổi
//   SecurityStamp → mọi JWT bị từ chối; đăng nhập trả 403 kèm lý do (sau khi kiểm mật khẩu, không lộ tài khoản).
// - Đóng (xóa) tài khoản: đơn hàng / thanh toán / hoàn tiền / đổi trả là chứng từ kế toán → giữ lại; dữ liệu cá nhân
//   trên tài khoản bị ẩn danh và xóa (địa chỉ, giỏ, wishlist, thông báo, token, phân công kho). Chỉ đóng được khi
//   không còn việc dở: đơn chưa kết thúc, yêu cầu đổi trả đang mở, khoản hoàn tiền chưa xong, hoặc là Admin cuối cùng.
public static class AccountStatusRules
{
    public const int MaxLockReasonLength = 500;
    public const string LastActiveAdminBlocker = "đây là Admin còn hoạt động cuối cùng";

    // Đơn đã kết thúc (không còn tiền / hàng / giao vận đang chạy)
    public static readonly IReadOnlySet<OrderFulfillmentStatus> FinishedOrderStatuses = new HashSet<OrderFulfillmentStatus>
    {
        OrderFulfillmentStatus.Completed,
        OrderFulfillmentStatus.Cancelled,
        OrderFulfillmentStatus.Returned
    };

    public static readonly IReadOnlySet<AfterSaleRequestStatus> OpenAfterSaleStatuses = new HashSet<AfterSaleRequestStatus>
    {
        AfterSaleRequestStatus.Pending,
        AfterSaleRequestStatus.Approved
    };

    public static readonly IReadOnlySet<PaymentRefundStatus> OpenRefundStatuses = new HashSet<PaymentRefundStatus>
    {
        PaymentRefundStatus.Pending,
        PaymentRefundStatus.Approved,
        PaymentRefundStatus.SubmittedToProvider,
        PaymentRefundStatus.ProviderAccepted
    };

    public static bool IsDeleted(User user) => user.DeletedAt != null;

    public static bool IsLocked(User user) => user.LockedAt != null;

    public static string LockedMessage(string? reason) =>
        string.IsNullOrWhiteSpace(reason)
            ? "Tài khoản đã bị khóa. Vui lòng liên hệ cửa hàng để được hỗ trợ."
            : $"Tài khoản đã bị khóa. Lý do: {reason}. Vui lòng liên hệ cửa hàng để được hỗ trợ.";

    public static string NormalizeLockReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new BadRequestException("Vui lòng nhập lý do khóa tài khoản.");
        if (trimmed.Length > MaxLockReasonLength)
            throw new BadRequestException($"Lý do khóa tối đa {MaxLockReasonLength} ký tự.");
        return trimmed;
    }

    public static void EnsureCanLock(User target, int actingUserId, bool targetIsLastActiveAdmin)
    {
        if (IsDeleted(target))
            throw new NotFoundException("Không tìm thấy tài khoản.");
        if (target.Id == actingUserId)
            throw new BadRequestException("Không thể tự khóa tài khoản của mình.");
        if (targetIsLastActiveAdmin)
            throw new BadRequestException("Không thể khóa Admin còn hoạt động cuối cùng.");
    }

    // Lý do không đóng được; rỗng = đóng được
    public static IReadOnlyList<string> ClosureBlockers(AccountClosureFacts facts)
    {
        var blockers = new List<string>();
        if (facts.UnfinishedOrders > 0)
            blockers.Add($"còn {facts.UnfinishedOrders} đơn hàng chưa hoàn tất (hủy hoặc chờ hoàn tất trước)");
        if (facts.OpenAfterSales > 0)
            blockers.Add($"còn {facts.OpenAfterSales} yêu cầu đổi/trả đang xử lý");
        if (facts.OpenRefunds > 0)
            blockers.Add($"còn {facts.OpenRefunds} khoản hoàn tiền chưa hoàn tất");
        if (facts.IsLastActiveAdmin)
            blockers.Add(LastActiveAdminBlocker);
        return blockers;
    }

    public static string ClosureBlockedMessage(IReadOnlyList<string> blockers) =>
        "Chưa thể xóa tài khoản: " + string.Join("; ", blockers) + ".";

    // Dữ liệu định danh thay thế: không trùng (unique theo Id), không phải địa chỉ email thật (.invalid, RFC 2606)
    public static string AnonymizedUserName(int userId) => $"deleted-user-{userId}";

    public static string AnonymizedEmail(int userId) => $"deleted-{userId}@deleted.invalid";
}

public sealed record AccountClosureFacts(int UnfinishedOrders, int OpenAfterSales, int OpenRefunds, bool IsLastActiveAdmin);

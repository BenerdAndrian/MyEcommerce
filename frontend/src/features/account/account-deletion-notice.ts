import { formatDateTime } from "@/lib/format";

// Sau khi gửi yêu cầu xóa tài khoản, khách đã bị đăng xuất → thông báo hiện ở trang đăng nhập qua tham số URL
// (chỉ trạng thái + ngày, không có thông tin cá nhân). Một chỗ cho cả tạo đường dẫn lẫn đọc lại.

export function deletionNoticeHref(status: { closed: boolean; scheduledAt: string | null }): string {
  if (status.closed) return "/login?notice=account-closed";
  const params = new URLSearchParams({ notice: "deletion-scheduled" });
  if (status.scheduledAt) params.set("until", status.scheduledAt);
  return `/login?${params}`;
}

export type LoginNotice = { tone: "info" | "success"; title: string; detail?: string };

export function loginNotice(notice?: string, until?: string): LoginNotice | null {
  if (notice === "account-closed") {
    return { tone: "success", title: "Tài khoản đã được xóa.", detail: "Cảm ơn bạn đã mua sắm cùng chúng tôi." };
  }
  if (notice === "deletion-scheduled") {
    const date = until && !Number.isNaN(Date.parse(until)) ? formatDateTime(until) : null;
    return {
      tone: "info",
      title: date ? `Tài khoản sẽ bị xóa vào ${date}.` : "Đã ghi nhận yêu cầu xóa tài khoản.",
      detail: "Đăng nhập lại trước thời điểm này nếu bạn muốn giữ tài khoản (yêu cầu sẽ được hủy).",
    };
  }
  return null;
}

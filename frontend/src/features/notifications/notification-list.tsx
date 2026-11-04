"use client";

import { Bell, Trash2 } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { isStaff } from "@/lib/auth/roles";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { notificationHref, parseNotificationData } from "./notification-link";
import { useMyNotifications, useNotificationAction, useUnreadCount } from "./notifications-api";

// Chuông ở header: số chưa đọc, bấm vào trang Thông báo
export function NotificationBell({ className }: { className?: string }) {
  const unread = useUnreadCount();
  const count = unread.data ?? 0;
  return (
    <Link
      href="/account/notifications"
      aria-label={count > 0 ? `Thông báo, ${count} chưa đọc` : "Thông báo"}
      className={cn(
        "relative flex flex-col items-center gap-0.5 whitespace-nowrap rounded-xl px-2 py-1 text-[0.6875rem] font-medium hover:bg-muted",
        className,
      )}
    >
      <Bell className="size-5" />
      <span className="hidden sm:block">Thông báo</span>
      {count > 0 ? (
        <span className="absolute right-1 top-0 min-w-4 rounded-full bg-danger px-1 text-center text-[0.625rem] font-bold leading-4 text-white">
          {count > 99 ? "99+" : count}
        </span>
      ) : null}
    </Link>
  );
}

// Trang Thông báo: mới nhất trước; bấm một thông báo → đánh dấu đã đọc + mở nơi liên quan
export function NotificationList() {
  const router = useRouter();
  const { user } = useSession();
  const list = useMyNotifications();
  const action = useNotificationAction();
  const staff = user ? isStaff(user.roles) : false;
  const hasUnread = list.data?.some((n) => !n.isRead) ?? false;

  return (
    <div className="space-y-6">
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div className="space-y-2">
          <p className="eyebrow">Tài khoản</p>
          <h1 className="display text-4xl">Thông báo</h1>
        </div>
        {list.data && list.data.length > 0 ? (
          <div className="flex gap-2">
            <Button variant="outline" size="sm" disabled={!hasUnread || action.isPending} onClick={() => action.mutate({ kind: "readAll" })}>
              Đánh dấu đã đọc hết
            </Button>
            <Button
              variant="ghost"
              size="sm"
              disabled={action.isPending}
              onClick={() => {
                if (window.confirm("Xóa tất cả thông báo?")) action.mutate({ kind: "clear" });
              }}
            >
              Xóa tất cả
            </Button>
          </div>
        ) : null}
      </header>
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}

      {list.isPending ? (
        <Skeleton className="h-48" />
      ) : list.isError ? (
        <Alert tone="danger" title={errorMessage(list.error)} />
      ) : list.data.length === 0 ? (
        <EmptyState icon={Bell} title="Chưa có thông báo" description="Cập nhật đơn hàng, đổi / trả, hoàn tiền sẽ hiện ở đây." />
      ) : (
        <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
          {list.data.map((n) => {
            const href = notificationHref(parseNotificationData(n.data), staff);
            return (
              <li key={n.userNotificationId} className={cn("flex gap-3 p-4", !n.isRead && "bg-accent/15")}>
                <button
                  type="button"
                  className="min-w-0 flex-1 space-y-1 text-left"
                  onClick={async () => {
                    if (!n.isRead) await action.mutateAsync({ kind: "read", notificationId: n.notificationId }).catch(() => undefined);
                    if (href) router.push(href);
                  }}
                >
                  <span className="flex items-center gap-2">
                    {!n.isRead ? <span className="size-2 shrink-0 rounded-full bg-danger" aria-label="Chưa đọc" /> : null}
                    <span className="font-semibold">{n.notificationTitle}</span>
                  </span>
                  <span className="block text-sm text-muted-foreground">{n.message}</span>
                  <span className="block text-xs text-muted-foreground">{formatDateTime(n.sentAt)}</span>
                </button>
                <Button
                  variant="ghost"
                  size="icon"
                  aria-label="Xóa thông báo"
                  disabled={action.isPending}
                  onClick={() => action.mutate({ kind: "delete", userNotificationId: n.userNotificationId })}
                >
                  <Trash2 />
                </Button>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}

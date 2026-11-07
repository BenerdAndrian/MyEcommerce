"use client";

import { Trash2 } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { useRoleNames } from "@/features/users/users-api";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDate, formatDateTime, formatUserName } from "@/lib/format";
import {
  useChatGrantAction,
  useChatGrants,
  useChatMetrics,
  useChatSchedule,
  useSaveChatSchedule,
  type ChatSchedule,
} from "./chat-admin-api";
import { WEEK_DAYS, formatDuration, isDayOpen, minutesToTime, timeToMinutes, toggleDay } from "./chat-settings-rules";

// Cấu hình chat (Admin): quyền trả lời chat, giờ hỗ trợ, số liệu 30 ngày.
export function ChatSettings() {
  return (
    <div className="space-y-8">
      <Alert title="Bật / tắt chat cho cả cửa hàng ở cài đặt kinh doanh (Chat.Enabled).">
        Khi tắt, khách không thấy khung chat và nhân viên không mở được hộp chat.
      </Alert>
      <GrantsSection />
      <ScheduleSection />
      <MetricsSection />
    </div>
  );
}

function Section({ title, description, children }: { title: string; description: string; children: React.ReactNode }) {
  return (
    <section className="space-y-4 rounded-2xl border border-border bg-card p-5">
      <div className="space-y-1">
        <h2 className="text-lg font-semibold">{title}</h2>
        <p className="text-sm text-muted-foreground">{description}</p>
      </div>
      {children}
    </section>
  );
}

function GrantsSection() {
  const grants = useChatGrants();
  const roles = useRoleNames();
  const action = useChatGrantAction();
  const [mode, setMode] = useState<"role" | "user">("role");
  const [role, setRole] = useState("");
  const [userId, setUserId] = useState("");
  const staffRoles = (roles.data ?? []).filter((name) => name !== "Customer" && name !== "Admin");

  return (
    <Section
      title="Ai được trả lời chat"
      description="Admin luôn được. Cấp theo vai trò (mọi người có vai trò đó) hoặc theo từng nhân viên."
    >
      {grants.isPending ? <Skeleton className="h-16" /> : null}
      {grants.isError ? <Alert tone="danger" title={errorMessage(grants.error)} /> : null}
      {grants.data?.length === 0 ? <p className="text-sm text-muted-foreground">Chưa cấp cho ai ngoài Admin.</p> : null}
      <ul className="divide-y divide-border text-sm">
        {grants.data?.map((grant) => (
          <li key={grant.id} className="flex items-center justify-between gap-3 py-2">
            <span>
              {grant.roleName ? (
                <>
                  Vai trò <strong>{grant.roleName}</strong>
                </>
              ) : (
                <Link
                  href={`/admin/users/${grant.userId}`}
                  className="font-semibold underline-offset-4 hover:underline"
                >
                  {formatUserName(grant.userName, grant.userId)}
                </Link>
              )}
              {grant.storeId ? ` · cửa hàng #${grant.storeId}` : ""}
              <span className="block text-xs text-muted-foreground">Cấp lúc {formatDateTime(grant.createdAt)}</span>
            </span>
            <ConfirmButton
              loading={action.isPending && action.variables?.kind === "revoke" && action.variables.id === grant.id}
              confirmLabel="Xác nhận thu hồi"
              onConfirm={() => action.mutate({ kind: "revoke", id: grant.id })}
            >
              <Trash2 /> Thu hồi
            </ConfirmButton>
          </li>
        ))}
      </ul>
      <form
        className="flex flex-wrap items-end gap-2"
        onSubmit={(event) => {
          event.preventDefault();
          if (mode === "role" && role) action.mutate({ kind: "grant", roleName: role });
          if (mode === "user" && Number(userId) > 0) action.mutate({ kind: "grant", userId: Number(userId) });
        }}
      >
        <Select
          aria-label="Cấp theo"
          value={mode}
          onChange={(e) => setMode(e.target.value as "role" | "user")}
          className="w-auto"
        >
          <option value="role">Theo vai trò</option>
          <option value="user">Theo mã nhân viên</option>
        </Select>
        {mode === "role" ? (
          <Select aria-label="Vai trò" value={role} onChange={(e) => setRole(e.target.value)} className="w-auto">
            <option value="">Chọn vai trò</option>
            {staffRoles.map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </Select>
        ) : (
          <Input
            aria-label="Mã nhân viên"
            inputMode="numeric"
            placeholder="Mã nhân viên (xem ở Người dùng)"
            value={userId}
            onChange={(e) => setUserId(e.target.value.replace(/\D/g, ""))}
            className="w-56"
          />
        )}
        <Button
          type="submit"
          variant="outline"
          loading={action.isPending && action.variables?.kind === "grant"}
          disabled={mode === "role" ? !role : !(Number(userId) > 0)}
        >
          Cấp quyền chat
        </Button>
      </form>
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </Section>
  );
}

function ScheduleSection() {
  const schedule = useChatSchedule();
  if (schedule.isPending) return <Skeleton className="h-48" />;
  if (schedule.isError) return <Alert tone="danger" title={errorMessage(schedule.error)} />;
  return <ScheduleForm key={JSON.stringify(schedule.data)} initial={schedule.data} />;
}

function ScheduleForm({ initial }: { initial: ChatSchedule }) {
  const save = useSaveChatSchedule();
  const [daysMask, setDaysMask] = useState(initial.daysMask);
  const [open, setOpen] = useState(minutesToTime(initial.openMinute));
  const [close, setClose] = useState(minutesToTime(initial.closeMinute));
  const [autoReply, setAutoReply] = useState(initial.autoReply);
  const openMinute = timeToMinutes(open);
  const closeMinute = timeToMinutes(close);
  const invalid = openMinute === null || closeMinute === null || closeMinute === 0 || !autoReply.trim();

  return (
    <Section
      title="Giờ hỗ trợ"
      description="Ngoài giờ, khách vẫn nhắn được và nhận tin tự động; giờ theo múi giờ cửa hàng (UTC+7 mặc định)."
    >
      <form
        className="space-y-4"
        onSubmit={(event) => {
          event.preventDefault();
          if (invalid) return;
          save.mutate({
            ...initial,
            daysMask,
            openMinute: openMinute!,
            closeMinute: closeMinute!,
            autoReply: autoReply.trim(),
          });
        }}
      >
        <div className="flex flex-wrap gap-2" role="group" aria-label="Ngày hỗ trợ">
          {WEEK_DAYS.map((day) => {
            const on = isDayOpen(daysMask, day.bit);
            return (
              <button
                key={day.bit}
                type="button"
                aria-pressed={on}
                onClick={() => setDaysMask((mask) => toggleDay(mask, day.bit))}
                className={cn(
                  "min-w-12 rounded-xl border px-3 py-2 text-sm font-medium",
                  on ? "border-ink bg-ink text-ink-foreground" : "border-border bg-card hover:border-ink",
                )}
              >
                {day.label}
              </button>
            );
          })}
        </div>
        <div className="flex flex-wrap items-end gap-3 text-sm">
          <label className="space-y-1">
            <span className="block font-medium">Mở lúc</span>
            <Input type="time" value={open} onChange={(e) => setOpen(e.target.value)} className="w-32" />
          </label>
          <label className="space-y-1">
            <span className="block font-medium">Đóng lúc</span>
            <Input value={close} onChange={(e) => setClose(e.target.value)} placeholder="24:00" className="w-32" />
          </label>
          <p className="text-xs text-muted-foreground">Đóng trước giờ mở = qua đêm; 24:00 = hết ngày.</p>
        </div>
        <label className="block space-y-1 text-sm">
          <span className="block font-medium">Tin tự động ngoài giờ</span>
          <Textarea value={autoReply} maxLength={500} onChange={(e) => setAutoReply(e.target.value)} />
        </label>
        {invalid ? (
          <p className="text-xs text-danger">Giờ phải dạng HH:MM (00:00–24:00) và cần nội dung tin tự động.</p>
        ) : null}
        {save.isError ? <Alert tone="danger" title={errorMessage(save.error)} /> : null}
        {save.isSuccess ? <Alert tone="success" title="Đã lưu giờ hỗ trợ." /> : null}
        <Button type="submit" loading={save.isPending} disabled={invalid}>
          Lưu giờ hỗ trợ
        </Button>
      </form>
    </Section>
  );
}

function MetricsSection() {
  const metrics = useChatMetrics();
  return (
    <Section
      title="Số liệu 30 ngày"
      description="Theo nhân viên: số hội thoại đã đóng, thời gian phản hồi đầu, thời gian xử lý."
    >
      {metrics.isPending ? <Skeleton className="h-24" /> : null}
      {metrics.isError ? <Alert tone="danger" title={errorMessage(metrics.error)} /> : null}
      {metrics.data ? (
        <>
          <p className="text-xs text-muted-foreground">
            {formatDate(metrics.data.from)} – {formatDate(metrics.data.to)} · đang mở:{" "}
            {metrics.data.active.reduce((sum, row) => sum + row.count, 0)} hội thoại
          </p>
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="text-left text-xs text-muted-foreground">
                <tr>
                  <th className="py-2 pr-4 font-medium">Nhân viên</th>
                  <th className="py-2 pr-4 font-medium">Đã đóng</th>
                  <th className="py-2 pr-4 font-medium">Phản hồi đầu (TB)</th>
                  <th className="py-2 font-medium">Xử lý (TB)</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {metrics.data.closed.map((row) => (
                  <tr key={row.staffUserId}>
                    <td className="py-2 pr-4">
                      <Link href={`/admin/users/${row.staffUserId}`} className="underline-offset-4 hover:underline">
                        {formatUserName(row.staffUserName, row.staffUserId)}
                      </Link>
                    </td>
                    <td className="py-2 pr-4 tabular-nums">{row.closedCount}</td>
                    <td className="py-2 pr-4">{formatDuration(row.averageFirstResponseSeconds)}</td>
                    <td className="py-2">{formatDuration(row.averageResolutionSeconds)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {metrics.data.closed.length === 0 ? (
            <p className="text-sm text-muted-foreground">Chưa có hội thoại nào được đóng.</p>
          ) : null}
        </>
      ) : null}
    </Section>
  );
}

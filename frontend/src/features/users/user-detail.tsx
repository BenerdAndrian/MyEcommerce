"use client";

import { ArrowLeft, Plus, X } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { PageHeader, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Label, Select, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { ACCOUNT_STATUS, accountStatus, addableRoles, removableRoles } from "./user-status";
import { useAdminUser, useLockReasons, useRoleNames, useUserAction, type AdminUser, type UserAction } from "./users-api";

// Độ dài tối đa lý do khóa (AccountStatusRules.MaxLockReasonLength của backend)
const LOCK_REASON_MAX = 500;

// Chi tiết một tài khoản (Admin): thông tin, vai trò, khóa / mở khóa, đóng tài khoản.
// Mọi luật (role vận hành cần email đã xác thực, không tự khóa mình, còn đơn dở thì không đóng…) do backend kiểm;
// màn hình chỉ hiện thông báo lỗi backend trả về.
export function UserDetailView({ userId }: { userId: number }) {
  const user = useAdminUser(userId);
  const { user: me } = useSession();
  const action = useUserAction(userId);
  const [done, setDone] = useState<string | null>(null);

  // true = thành công; lỗi hiện qua action.error (form giữ nguyên nội dung để sửa lại)
  const run = async (input: UserAction, message: string) => {
    setDone(null);
    try {
      await action.mutateAsync(input);
      setDone(message);
      return true;
    } catch {
      return false;
    }
  };

  if (user.isPending) return <Skeleton className="h-96" />;
  if (user.isError) return <Alert tone="danger" title={errorMessage(user.error)} />;

  const data = user.data;
  const status = accountStatus(data);

  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/users">
          <ArrowLeft /> Danh sách tài khoản
        </Link>
      </Button>
      <PageHeader
        title={data.fullName || data.userName}
        description={`#${data.userID} · tạo ${formatDateTime(data.createdAt)}`}
        actions={<StatusBadge value={status} map={ACCOUNT_STATUS} />}
      />

      {action.error ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
      {done ? <Alert tone="success" title={done} /> : null}

      <div className="grid gap-6 lg:grid-cols-2">
        <AccountInfo user={data} />
        <RolesCard user={data} disabled={status === "deleted" || action.isPending} onAction={run} />
        {status === "deleted" ? null : (
          <>
            <LockCard user={data} pending={action.isPending} onAction={run} />
            {me?.id === data.userID ? null : <CloseCard pending={action.isPending} onAction={run} />}
          </>
        )}
      </div>
    </div>
  );
}

function AccountInfo({ user }: { user: AdminUser }) {
  const rows: [string, React.ReactNode][] = [
    ["Tên đăng nhập", user.userName],
    ["Họ tên", user.fullName ?? "—"],
    [
      "Email",
      user.email ? (
        <span className="flex flex-wrap items-center gap-2">
          {user.email}
          <Badge tone={user.emailConfirmedAt ? "success" : "warning"}>
            {user.emailConfirmedAt ? "Đã xác thực" : "Chưa xác thực"}
          </Badge>
        </span>
      ) : (
        "—"
      ),
    ],
    [
      "Số điện thoại",
      user.phoneNumber ? (
        <span className="flex flex-wrap items-center gap-2">
          {user.phoneNumber}
          <Badge tone={user.phoneVerifiedAt ? "success" : "warning"}>
            {user.phoneVerifiedAt ? "Đã xác minh" : "Chưa xác minh"}
          </Badge>
        </span>
      ) : (
        "—"
      ),
    ],
  ];
  if (user.lockedAt) rows.push(["Khóa lúc", formatDateTime(user.lockedAt)], ["Lý do khóa", user.lockReason ?? "—"]);
  if (user.deletionRequestedAt)
    rows.push(
      ["Yêu cầu xóa lúc", formatDateTime(user.deletionRequestedAt)],
      ["Hẹn xóa", formatDateTime(user.deletionScheduledAt)],
      ["Lý do xóa", user.deletionReason ?? "—"],
    );
  if (user.deletedAt) rows.push(["Đóng lúc", formatDateTime(user.deletedAt)]);

  return (
    <Card>
      <CardHeader>
        <CardTitle>Thông tin</CardTitle>
      </CardHeader>
      <CardContent>
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
          {rows.map(([label, value]) => (
            <div key={label} className="contents">
              <dt className="text-muted-foreground">{label}</dt>
              <dd className="min-w-0 break-words">{value}</dd>
            </div>
          ))}
        </dl>
      </CardContent>
    </Card>
  );
}

type ActionProps = { onAction: (input: UserAction, message: string) => Promise<boolean> };

function RolesCard({ user, disabled, onAction }: { user: AdminUser; disabled: boolean } & ActionProps) {
  const allRoles = useRoleNames();
  const [adding, setAdding] = useState("");
  const removable = new Set(removableRoles(user.roles, user.roleName));
  const options = addableRoles(allRoles.data ?? [], user.roles);

  return (
    <Card>
      <CardHeader>
        <CardTitle>Vai trò</CardTitle>
        <CardDescription>
          Vai trò chính: {user.roleName}. Vai trò vận hành cần email đã xác thực; quyền mới có hiệu lực từ lần đăng nhập sau.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <ul className="flex flex-wrap gap-2">
          {user.roles.map((role) => (
            <li key={role}>
              <Badge tone={removable.has(role) ? "neutral" : "ink"} className="gap-1.5 py-1 pr-1.5">
                {role}
                {removable.has(role) ? (
                  <button
                    type="button"
                    disabled={disabled}
                    aria-label={`Gỡ vai trò ${role}`}
                    className="rounded-full p-0.5 hover:bg-foreground/10 disabled:opacity-50"
                    onClick={() => onAction({ kind: "removeRole", roleName: role }, `Đã gỡ vai trò ${role}.`)}
                  >
                    <X className="size-3" />
                  </button>
                ) : null}
              </Badge>
            </li>
          ))}
        </ul>
        {options.length > 0 ? (
          <form
            className="flex gap-2"
            onSubmit={async (event) => {
              event.preventDefault();
              if (!adding) return;
              if (await onAction({ kind: "addRole", roleName: adding }, `Đã thêm vai trò ${adding}.`)) setAdding("");
            }}
          >
            <Select aria-label="Vai trò thêm" value={adding} onChange={(event) => setAdding(event.target.value)}>
              <option value="">— Chọn vai trò —</option>
              {options.map((role) => (
                <option key={role} value={role}>
                  {role}
                </option>
              ))}
            </Select>
            <Button type="submit" variant="outline" disabled={disabled || !adding}>
              <Plus /> Thêm
            </Button>
          </form>
        ) : null}
      </CardContent>
    </Card>
  );
}

function LockCard({ user, pending, onAction }: { user: AdminUser; pending: boolean } & ActionProps) {
  const reasons = useLockReasons();
  const { user: me } = useSession();
  const [templateId, setTemplateId] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  if (user.lockedAt) {
    return (
      <Card>
        <CardHeader>
          <CardTitle>Mở khóa</CardTitle>
          <CardDescription>Tài khoản đăng nhập lại được ngay sau khi mở khóa.</CardDescription>
        </CardHeader>
        <CardContent>
          <Button loading={pending} onClick={() => onAction({ kind: "unlock" }, "Đã mở khóa tài khoản.")}>
            Mở khóa
          </Button>
        </CardContent>
      </Card>
    );
  }

  // Không tự khóa chính mình (backend cũng chặn); ẩn hẳn để tránh bấm nhầm
  if (me?.id === user.userID) return null;

  return (
    <Card>
      <CardHeader>
        <CardTitle>Khóa tài khoản</CardTitle>
        <CardDescription>
          Tài khoản bị đăng xuất ngay và thấy lý do khi đăng nhập. Chọn mẫu lý do và / hoặc tự nhập.
        </CardDescription>
      </CardHeader>
      <CardContent>
        <form
          className="space-y-3"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            const text = reason.trim();
            if (!templateId && !text) {
              setError("Hãy chọn hoặc nhập lý do khóa.");
              return;
            }
            setError(null);
            const locked = await onAction(
              { kind: "lock", reasonTemplateId: templateId ? Number(templateId) : null, reason: text || null },
              "Đã khóa tài khoản.",
            );
            if (locked) {
              setTemplateId("");
              setReason("");
            }
          }}
        >
          {reasons.data && reasons.data.length > 0 ? (
            <div className="space-y-1.5">
              <Label htmlFor="lock-template">Mẫu lý do</Label>
              <Select id="lock-template" value={templateId} onChange={(event) => setTemplateId(event.target.value)}>
                <option value="">— Không dùng mẫu —</option>
                {reasons.data.map((item) => (
                  <option key={item.reasonTemplateId} value={item.reasonTemplateId}>
                    {item.title}
                  </option>
                ))}
              </Select>
            </div>
          ) : null}
          <div className="space-y-1.5">
            <Label htmlFor="lock-reason">Lý do</Label>
            <Textarea
              id="lock-reason"
              maxLength={LOCK_REASON_MAX}
              value={reason}
              aria-invalid={error ? true : undefined}
              onChange={(event) => setReason(event.target.value)}
            />
            {error ? <p className="text-xs text-danger">{error}</p> : null}
          </div>
          <Button type="submit" variant="danger" loading={pending}>
            Khóa tài khoản
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}

// Đóng tài khoản = ẩn danh dữ liệu cá nhân, giữ đơn hàng; không hoàn tác được → phải tích xác nhận
function CloseCard({ pending, onAction }: { pending: boolean } & ActionProps) {
  const [confirmed, setConfirmed] = useState(false);
  return (
    <Card className="border-danger/40">
      <CardHeader>
        <CardTitle>Đóng tài khoản</CardTitle>
        <CardDescription>
          Xóa thông tin cá nhân, giữ lịch sử đơn hàng. Không hoàn tác được; còn đơn / đổi trả / hoàn tiền chưa xong thì
          hệ thống từ chối.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        <label className="flex items-start gap-2 text-sm">
          <input type="checkbox" className="mt-1" checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)} />
          <span>Tôi hiểu thao tác này không hoàn tác được.</span>
        </label>
        <Button
          variant="danger"
          disabled={!confirmed}
          loading={pending}
          onClick={() => onAction({ kind: "close" }, "Đã đóng tài khoản.")}
        >
          Đóng tài khoản
        </Button>
      </CardContent>
    </Card>
  );
}

"use client";

import { Search } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { EmptyState, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Textarea } from "@/components/ui/input";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { recipientBlocker, type RecipientInput } from "@/features/orders/order-refunds";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  ADMIN_REFUND_STATUS,
  REFUND_NOTE_MAX,
  REFUND_TABS,
  refundActions,
  refundReasonText,
  refundTab,
} from "./refund-rules";
import { providerResultHint } from "@/features/payments-admin/reconciliation-api";
import { useAdminRefunds, useRefundAction, useRefundEvents, type AdminRefund } from "./refunds-api";

// Màn Hoàn tiền (Admin): tab theo trạng thái + lọc mã đơn trên URL (?tab=&order=)
export function RefundReview() {
  const router = useRouter();
  const params = useSearchParams();
  const tab = refundTab(params.get("tab"));
  const orderParam = Number(params.get("order"));
  const orderId = Number.isInteger(orderParam) && orderParam > 0 ? orderParam : undefined;
  // Một trạng thái → lọc ở backend; "Cần xử lý" gồm nhiều trạng thái → lấy tất cả rồi lọc ở đây
  const list = useAdminRefunds({ status: tab.statuses.length === 1 ? tab.statuses[0] : undefined, orderId });
  const [order, setOrder] = useState(orderId ? String(orderId) : "");

  const go = (next: { tab?: string; order?: string }) => {
    const query = new URLSearchParams();
    const t = next.tab ?? tab.key;
    const o = next.order ?? (orderId ? String(orderId) : "");
    if (t !== "open") query.set("tab", t);
    if (o) query.set("order", o);
    const text = query.toString();
    router.replace(text ? `/admin/refunds?${text}` : "/admin/refunds", { scroll: false });
  };

  const rows = (list.data ?? []).filter((r) => tab.statuses.length === 0 || (tab.statuses as readonly number[]).includes(r.status));
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-2" role="tablist" aria-label="Lọc khoản hoàn">
        {REFUND_TABS.map((item) => (
          <button
            key={item.key}
            type="button"
            role="tab"
            aria-selected={tab.key === item.key}
            onClick={() => go({ tab: item.key })}
            className={cn(
              "rounded-full px-4 py-2 text-sm font-medium",
              tab.key === item.key ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary",
            )}
          >
            {item.label}
          </button>
        ))}
      </div>
      <form
        role="search"
        className="flex max-w-sm gap-2"
        onSubmit={(event) => {
          event.preventDefault();
          go({ order: /^\d+$/.test(order.trim()) ? order.trim() : "" });
        }}
      >
        <Input aria-label="Mã đơn" placeholder="Lọc theo mã đơn" inputMode="numeric" value={order} onChange={(e) => setOrder(e.target.value)} />
        <Button type="submit" variant="outline" size="icon" aria-label="Lọc">
          <Search />
        </Button>
      </form>
      {list.isError ? <Alert tone="danger" title={errorMessage(list.error)} /> : null}
      {list.isPending ? <Skeleton className="h-48" /> : <RefundCards refunds={rows} />}
      {list.data && list.data.length >= 200 ? (
        <p className="text-xs text-muted-foreground">Hiện 200 khoản mới nhất; lọc theo mã đơn để xem khoản cũ hơn.</p>
      ) : null}
    </div>
  );
}

// Danh sách thẻ khoản hoàn (dùng lại ở chi tiết đơn quản trị)
export function RefundCards({ refunds, showOrder = true }: { refunds: AdminRefund[]; showOrder?: boolean }) {
  if (refunds.length === 0) return <EmptyState title="Không có khoản hoàn nào" />;
  return (
    <ul className="space-y-3">
      {refunds.map((refund) => (
        <li key={refund.id}>
          <RefundCard refund={refund} showOrder={showOrder} />
        </li>
      ))}
    </ul>
  );
}

type Form = "approve" | "complete" | "fail" | "cancel" | null;

function RefundCard({ refund, showOrder }: { refund: AdminRefund; showOrder: boolean }) {
  const action = useRefundAction(refund.id);
  const [form, setForm] = useState<Form>(null);
  const [showEvents, setShowEvents] = useState(false);
  const [message, setMessage] = useState<{ tone: "success" | "danger"; text: string } | null>(null);
  const actions = refundActions(refund);
  const money = (value: number) => formatMoney(value, refund.currency);

  const run = async (input: Parameters<typeof action.mutateAsync>[0], done: string) => {
    setMessage(null);
    try {
      await action.mutateAsync(input);
      setMessage({ tone: "success", text: done });
      setForm(null);
    } catch (error) {
      setMessage({ tone: "danger", text: errorMessage(error) });
    }
  };

  return (
    <Card>
      <CardContent className="space-y-3 pt-5 text-sm">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <p className="font-medium">
              Khoản hoàn #{refund.id} · {money(refund.amount)}
            </p>
            <p className="text-xs text-muted-foreground">
              {refundReasonText(refund.reason)}
              {showOrder ? (
                <>
                  {" · "}
                  <Link href={`/admin/orders/${refund.orderId}`} className="underline">
                    Đơn #{refund.orderId}
                  </Link>
                </>
              ) : null}
              {refund.afterSaleId ? (
                <>
                  {" · "}
                  <Link href={`/admin/after-sales/${refund.afterSaleId}`} className="underline">
                    Đổi / trả #{refund.afterSaleId}
                  </Link>
                </>
              ) : null}
              {" · "}tạo {formatDateTime(refund.createdAt)}
            </p>
          </div>
          <StatusBadge value={refund.status} map={ADMIN_REFUND_STATUS} />
        </div>

        {refund.productAmount > 0 || refund.shippingAmount > 0 ? (
          <p className="text-muted-foreground">
            Tiền hàng {money(refund.productAmount)} · phí ship {money(refund.shippingAmount)}
            {refund.otherAmount > 0 ? ` · khác ${money(refund.otherAmount)}` : ""}
          </p>
        ) : null}
        {refund.recipientAccountNumber ? (
          <p>
            Nhận hoàn: {refund.recipientBankName} · {refund.recipientAccountNumber} · {refund.recipientAccountName}
          </p>
        ) : null}
        {/* Đổi được khi chưa gửi lệnh chuyển (Pending / Approved / Failed): khách báo tài khoản qua điện thoại / chat */}
        {[0, 2, 5].includes(refund.status) ? <AdminRecipientEditor refund={refund} /> : null}
        {refund.providerReference ? (
          <p>
            Mã tham chiếu: <span className="font-mono">{refund.providerReference}</span>
            {refund.completedAt ? ` · hoàn lúc ${formatDateTime(refund.completedAt)}` : ""}
          </p>
        ) : null}
        {refund.note ? <p>Ghi chú: {refund.note}</p> : null}
        {refund.failureReason ? <p className="text-danger">Lỗi: {refund.failureReason}</p> : null}
        {refund.reviewRequiredAt ? (
          <Alert tone="warning" title="Cần kiểm tra: đối soát với cổng nhiều lần chưa ra kết quả.">
            {refund.lastProviderResult}
            {providerResultHint(refund.lastProviderResult) ? <span className="block">{providerResultHint(refund.lastProviderResult)}</span> : null}
          </Alert>
        ) : null}
        {message ? <Alert tone={message.tone} title={message.text} /> : null}

        <div className="flex flex-wrap gap-2">
          {actions.approve ? <Button onClick={() => setForm("approve")}>Duyệt hoàn</Button> : null}
          {actions.submit ? (
            <ConfirmButton
              size="md"
              confirmLabel="Gửi lệnh hoàn qua cổng (chuyển tiền thật)"
              loading={action.isPending}
              onConfirm={() => run({ kind: "submit" }, "Đã gửi lệnh hoàn tới cổng thanh toán.")}
            >
              Hoàn qua cổng thanh toán
            </ConfirmButton>
          ) : null}
          {actions.complete ? (
            <Button variant="outline" onClick={() => setForm("complete")}>
              Đã hoàn — nhập mã tham chiếu
            </Button>
          ) : null}
          {actions.reconcile ? (
            <Button
              variant="outline"
              loading={action.isPending}
              onClick={() => run({ kind: "reconcile" }, "Đã hỏi cổng thanh toán kết quả lệnh hoàn.")}
            >
              Đối soát với cổng
            </Button>
          ) : null}
          {actions.fail ? (
            <Button variant="ghost" onClick={() => setForm("fail")}>
              Đánh thất bại
            </Button>
          ) : null}
          {actions.cancel ? (
            <Button variant="ghost" onClick={() => setForm("cancel")}>
              Hủy khoản hoàn
            </Button>
          ) : null}
          <Button variant="link" onClick={() => setShowEvents((v) => !v)}>
            {showEvents ? "Ẩn lịch sử" : "Lịch sử"}
          </Button>
        </div>

        {form === "approve" ? (
          <TextForm
            title="Duyệt khoản hoàn (chưa chuyển tiền; sau đó hoàn qua cổng hoặc hoàn tay rồi nhập mã)"
            label="Ghi chú (không bắt buộc)"
            submit="Duyệt"
            required={false}
            pending={action.isPending}
            onCancel={() => setForm(null)}
            onSubmit={(text) => run({ kind: "approve", note: text || null }, "Đã duyệt khoản hoàn.")}
          />
        ) : null}
        {form === "complete" ? (
          <CompleteForm
            pending={action.isPending}
            onCancel={() => setForm(null)}
            onSubmit={(reference, note) =>
              run({ kind: "complete", providerReference: reference, note: note || null }, "Đã xác nhận hoàn tiền.")
            }
          />
        ) : null}
        {form === "fail" ? (
          <TextForm
            title="Đánh dấu thất bại (có thể duyệt lại sau)"
            label="Lý do"
            submit="Đánh thất bại"
            danger
            required
            pending={action.isPending}
            onCancel={() => setForm(null)}
            onSubmit={(text) => run({ kind: "fail", reason: text }, "Đã ghi thất bại.")}
          />
        ) : null}
        {form === "cancel" ? (
          <TextForm
            title="Hủy khoản hoàn ghi nhầm (không hoàn tác được)"
            label="Lý do hủy"
            submit="Hủy khoản hoàn"
            danger
            required
            pending={action.isPending}
            onCancel={() => setForm(null)}
            onSubmit={(text) => run({ kind: "cancel", note: text }, "Đã hủy khoản hoàn.")}
          />
        ) : null}
        {showEvents ? <RefundEvents refundId={refund.id} /> : null}
      </CardContent>
    </Card>
  );
}

function RefundEvents({ refundId }: { refundId: number }) {
  const events = useRefundEvents(refundId, true);
  if (events.isPending) return <Skeleton className="h-16" />;
  if (events.isError) return <Alert tone="danger" title={errorMessage(events.error)} />;
  return (
    <ol className="space-y-1 border-l border-border pl-3 text-xs">
      {events.data.map((event) => (
        <li key={event.id}>
          <span className="text-muted-foreground">{formatDateTime(event.occurredAt)}</span> ·{" "}
          {event.fromStatus === null ? "" : `${ADMIN_REFUND_STATUS[event.fromStatus]?.label ?? event.fromStatus} → `}
          {ADMIN_REFUND_STATUS[event.toStatus]?.label ?? event.toStatus}
          {event.providerReference ? ` · mã ${event.providerReference}` : ""}
          {event.note ? ` · ${event.note}` : ""}
        </li>
      ))}
    </ol>
  );
}

function TextForm({
  title,
  label,
  submit,
  required,
  danger,
  pending,
  onSubmit,
  onCancel,
}: {
  title: string;
  label: string;
  submit: string;
  required: boolean;
  danger?: boolean;
  pending: boolean;
  onSubmit: (text: string) => Promise<void>;
  onCancel: () => void;
}) {
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        if (required && !text.trim()) return setError(`Hãy nhập ${label.toLowerCase()}.`);
        setError(null);
        await onSubmit(text.trim());
      }}
    >
      <p className="font-medium">{title}</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor="refund-text">{label}</Label>
        <Textarea id="refund-text" maxLength={REFUND_NOTE_MAX} value={text} onChange={(e) => setText(e.target.value)} />
      </div>
      <div className="flex gap-2">
        <Button type="submit" variant={danger ? "danger" : "primary"} loading={pending}>
          {submit}
        </Button>
        <Button type="button" variant="ghost" onClick={onCancel}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

function CompleteForm({
  pending,
  onSubmit,
  onCancel,
}: {
  pending: boolean;
  onSubmit: (reference: string, note: string) => Promise<void>;
  onCancel: () => void;
}) {
  const [reference, setReference] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        if (!reference.trim()) return setError("Hãy nhập mã giao dịch hoàn tiền (ở cổng / ngân hàng) để đối chiếu.");
        setError(null);
        await onSubmit(reference.trim(), note.trim());
      }}
    >
      <p className="font-medium">Xác nhận tiền đã hoàn tới khách (chỉ khi đã thấy giao dịch hoàn)</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor="refund-reference">Mã giao dịch hoàn</Label>
        <Input id="refund-reference" maxLength={100} value={reference} onChange={(e) => setReference(e.target.value)} />
      </div>
      <div className="space-y-1.5">
        <Label htmlFor="refund-complete-note">Ghi chú (không bắt buộc)</Label>
        <Textarea id="refund-complete-note" maxLength={REFUND_NOTE_MAX} value={note} onChange={(e) => setNote(e.target.value)} />
      </div>
      <div className="flex gap-2">
        <Button type="submit" loading={pending}>
          Xác nhận đã hoàn
        </Button>
        <Button type="button" variant="ghost" onClick={onCancel}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

// Admin nhập / sửa tài khoản nhận hoàn (khoản phải chuyển khoản: đơn COD…). Luật kiểm chung với phía khách (recipientBlocker).
function AdminRecipientEditor({ refund }: { refund: AdminRefund }) {
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [input, setInput] = useState<RecipientInput>({
    bankName: refund.recipientBankName ?? "",
    accountNumber: refund.recipientAccountNumber ?? "",
    accountName: refund.recipientAccountName ?? "",
  });
  const [error, setError] = useState<string | null>(null);
  const save = useMutation({
    mutationFn: async () => {
      const { error } = await api.PUT("/api/admin/payment-refunds/{refundId}/recipient", {
        params: { path: { refundId: refund.id } },
        body: input,
      });
      if (error) throw error;
    },
    onSuccess: async () => {
      setOpen(false);
      await queryClient.invalidateQueries();
    },
    onError: (e) => setError(errorMessage(e)),
  });
  if (!open)
    return (
      <Button variant="outline" size="sm" onClick={() => setOpen(true)}>
        {refund.recipientAccountNumber ? "Sửa tài khoản nhận" : "Nhập tài khoản nhận"}
      </Button>
    );
  return (
    <form
      className="space-y-2 rounded-lg bg-muted/50 p-3"
      onSubmit={(e) => {
        e.preventDefault();
        const blocker = recipientBlocker(input);
        setError(blocker);
        if (!blocker) save.mutate();
      }}
    >
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="grid gap-2 sm:grid-cols-3">
        <Input aria-label="Ngân hàng" placeholder="Ngân hàng" value={input.bankName} onChange={(e) => setInput({ ...input, bankName: e.target.value })} />
        <Input aria-label="Số tài khoản" placeholder="Số tài khoản" inputMode="numeric" value={input.accountNumber} onChange={(e) => setInput({ ...input, accountNumber: e.target.value })} />
        <Input aria-label="Tên chủ tài khoản" placeholder="Tên chủ tài khoản" value={input.accountName} onChange={(e) => setInput({ ...input, accountName: e.target.value })} />
      </div>
      <div className="flex gap-2">
        <Button type="submit" size="sm" loading={save.isPending}>
          Lưu
        </Button>
        <Button type="button" variant="ghost" size="sm" onClick={() => setOpen(false)}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

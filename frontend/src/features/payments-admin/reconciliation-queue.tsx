"use client";

import Link from "next/link";
import { useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Textarea } from "@/components/ui/input";
import { ADMIN_PAYMENT_PURPOSE } from "@/features/after-sales-admin/after-sale-admin-rules";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  manualCloseBlocker,
  providerResultHint,
  useManualClose,
  useReconcileNow,
  useReconcileQueue,
  type ReconcileItem,
  type ReconcileOutcome,
} from "./reconciliation-api";

// Hàng đợi đối soát thanh toán online (Admin): payment quá hạn chưa kết luận + khoản thu đổi / trả có link đã hết hạn.
// Worker tự thử lại theo lịch; Admin xem lý do, số lần thử và chạy lại ngay khi cần.
export function ReconciliationQueue() {
  const [reviewOnly, setReviewOnly] = useState(false);
  const queue = useReconcileQueue(reviewOnly);

  return (
    <div className="space-y-4">
      <div className="flex gap-2" role="tablist" aria-label="Lọc hàng đợi">
        {[
          { value: false, label: "Tất cả chưa kết luận" },
          { value: true, label: "Cần kiểm tra (thử nhiều lần)" },
        ].map((tab) => (
          <button
            key={tab.label}
            type="button"
            role="tab"
            aria-selected={reviewOnly === tab.value}
            onClick={() => setReviewOnly(tab.value)}
            className={cn(
              "rounded-full px-4 py-2 text-sm font-medium",
              reviewOnly === tab.value ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary",
            )}
          >
            {tab.label}
          </button>
        ))}
      </div>
      {queue.isError ? <Alert tone="danger" title={errorMessage(queue.error)} /> : null}
      {queue.isPending ? <Skeleton className="h-40" /> : null}
      {queue.data && queue.data.length === 0 ? (
        <EmptyState
          title="Không có thanh toán nào chờ đối soát"
          description="Mọi thanh toán online đã có kết luận từ cổng."
        />
      ) : null}
      <ul className="space-y-3">
        {(queue.data ?? []).map((item) => (
          <li key={item.paymentId}>
            <QueueCard item={item} />
          </li>
        ))}
      </ul>
    </div>
  );
}

function QueueCard({ item }: { item: ReconcileItem }) {
  const reconcile = useReconcileNow();
  const [result, setResult] = useState<ReconcileOutcome | null>(null);
  const [error, setError] = useState<string | null>(null);

  return (
    <Card>
      <CardContent className="space-y-2 pt-5 text-sm">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <p className="font-medium">
              Thanh toán #{item.paymentId} · {formatMoney(item.amount)}
              {item.providerCode ? ` · ${item.providerCode}` : ""}
            </p>
            <p className="text-xs text-muted-foreground">
              <Link href={`/admin/orders/${item.orderId}`} className="underline">
                Đơn #{item.orderId}
              </Link>
              {item.afterSaleId !== null ? (
                <>
                  {" · "}
                  <Link href={`/admin/after-sales/${item.afterSaleId}`} className="underline">
                    Đổi / trả #{item.afterSaleId}
                  </Link>
                  {` · ${ADMIN_PAYMENT_PURPOSE[item.purpose] ?? "Khoản thu"}`}
                </>
              ) : (
                " · tiền đơn hàng"
              )}
            </p>
          </div>
          {item.reconcileReviewRequiredAt ? <Badge tone="warning">Cần kiểm tra</Badge> : null}
        </div>
        <dl className="grid gap-1 sm:grid-cols-2">
          <Row label="Hết hạn thanh toán" value={formatDateTime(item.paymentExpiresAt)} />
          <Row label="Số lần hỏi cổng" value={String(item.reconcileAttempts)} />
          <Row label="Lần thử tiếp theo" value={formatDateTime(item.nextReconcileAt)} />
          <Row label="Giao dịch đang chờ" value={item.pendingTransactionIds.map((id) => `#${id}`).join(", ") || "—"} />
        </dl>
        {item.lastReconcileResult ? <p>Kết quả gần nhất: {item.lastReconcileResult}</p> : null}
        {providerResultHint(item.lastReconcileResult) ? (
          <p className="text-muted-foreground">{providerResultHint(item.lastReconcileResult)}</p>
        ) : null}
        {item.reconcileReviewRequiredAt && !providerResultHint(item.lastReconcileResult) ? (
          <p className="text-muted-foreground">
            Cổng chưa kết luận sau nhiều lần. Kiểm tra giao dịch trên trang quản trị của cổng, rồi đối soát lại.
          </p>
        ) : null}
        {result ? <Alert tone={result.tone} title={result.text} /> : null}
        {error ? <Alert tone="danger" title={error} /> : null}
        <Button
          variant="outline"
          loading={reconcile.isPending}
          onClick={async () => {
            setError(null);
            setResult(null);
            try {
              setResult(await reconcile.mutateAsync(item));
            } catch (e) {
              setError(errorMessage(e));
            }
          }}
        >
          Đối soát ngay
        </Button>
        {item.reconcileReviewRequiredAt ? <ManualClosePanel item={item} /> : null}
      </CardContent>
    </Card>
  );
}

// Luật 65: khoản đã thử nhiều lần mà cổng không kết luận → Admin tự kiểm trên trang quản trị của cổng rồi đóng tay.
// Mỗi lần đóng được ghi lại (ai, lúc nào, lý do); đơn có thêm dòng trong nhật ký đơn.
function ManualClosePanel({ item }: { item: ReconcileItem }) {
  const close = useManualClose(item.paymentId);
  const [kind, setKind] = useState<"notPaid" | "paid" | null>(null);
  const [reason, setReason] = useState("");
  const [txn, setTxn] = useState(String(item.pendingTransactionIds.at(-1) ?? ""));
  const [providerNo, setProviderNo] = useState("");
  const [amount, setAmount] = useState(String(item.amount));
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);

  const submit = async () => {
    if (!kind) return;
    const input =
      kind === "notPaid"
        ? ({ kind, reason } as const)
        : ({
            kind,
            reason,
            transactionId: Number(txn),
            providerTransactionNo: providerNo,
            amount: Number(amount),
          } as const);
    const blocker = manualCloseBlocker(input);
    if (blocker) return setError(blocker);
    setError(null);
    try {
      await close.mutateAsync(input);
      setDone(kind === "notPaid" ? "Đã đóng: chưa thanh toán." : "Đã ghi nhận: đã thanh toán.");
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  if (done) return <Alert tone="success" title={done} />;
  return (
    <div className="space-y-3 border-t border-border pt-3">
      <p className="font-medium">Đóng tay sau khi kiểm trên trang quản trị của cổng</p>
      <div className="flex flex-wrap gap-2">
        <Button variant={kind === "notPaid" ? "primary" : "outline"} size="sm" onClick={() => setKind("notPaid")}>
          Chưa thanh toán
        </Button>
        <Button variant={kind === "paid" ? "primary" : "outline"} size="sm" onClick={() => setKind("paid")}>
          Đã thanh toán
        </Button>
      </div>
      {kind ? (
        <div className="space-y-2">
          <p className="text-xs text-muted-foreground">
            {kind === "notPaid"
              ? item.afterSaleId === null
                ? "Đơn sẽ bị hủy như hết hạn thanh toán (nhả hàng). Nếu sau này cổng báo đã thu tiền, hệ thống tự tạo khoản hoàn."
                : "Các link thanh toán cũ bị đóng; khoản vẫn chờ để khách tạo link mới."
              : "Chỉ khi thấy giao dịch thành công trên cổng. Số tiền phải khớp đúng số tiền của giao dịch."}
          </p>
          {kind === "paid" ? (
            <div className="grid gap-2 sm:grid-cols-3">
              <div className="space-y-1">
                <Label htmlFor={`txn-${item.paymentId}`}>Giao dịch (TxnRef)</Label>
                <Input
                  id={`txn-${item.paymentId}`}
                  inputMode="numeric"
                  value={txn}
                  onChange={(e) => setTxn(e.target.value)}
                />
              </div>
              <div className="space-y-1">
                <Label htmlFor={`provider-${item.paymentId}`}>Mã giao dịch của cổng</Label>
                <Input
                  id={`provider-${item.paymentId}`}
                  maxLength={100}
                  value={providerNo}
                  onChange={(e) => setProviderNo(e.target.value)}
                />
              </div>
              <div className="space-y-1">
                <Label htmlFor={`amount-${item.paymentId}`}>Số tiền trên cổng</Label>
                <Input
                  id={`amount-${item.paymentId}`}
                  type="number"
                  min={0}
                  value={amount}
                  onChange={(e) => setAmount(e.target.value)}
                />
              </div>
            </div>
          ) : null}
          <Textarea
            aria-label="Lý do đóng tay"
            placeholder="Đã kiểm gì trên cổng (bắt buộc)"
            maxLength={500}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          {error ? <Alert tone="danger" title={error} /> : null}
          <ConfirmButton
            size="md"
            loading={close.isPending}
            confirmLabel={kind === "notPaid" ? "Xác nhận: chưa thanh toán" : "Xác nhận: đã thanh toán"}
            onConfirm={submit}
          >
            {kind === "notPaid" ? "Đóng là chưa thanh toán" : "Ghi nhận đã thanh toán"}
          </ConfirmButton>
        </div>
      ) : null}
    </div>
  );
}

function Row({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}

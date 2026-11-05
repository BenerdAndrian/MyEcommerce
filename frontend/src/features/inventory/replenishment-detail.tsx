"use client";

import { ArrowLeftRight } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime } from "@/lib/format";
import { useReplenishment, useReplenishmentAction } from "./replenishment-api";
import {
  FULFILLMENT,
  NOTE_MAX,
  REPLENISHMENT_REASON_LABEL,
  REPLENISHMENT_STATUS,
  remainingLines,
  replenishmentActions,
  type Replenishment,
} from "./replenishment-rules";
import { useTransferAction } from "./transfer-api";
import { createBlocker } from "./transfer-rules";

// Chi tiết yêu cầu bổ sung hàng: dòng (xin / đã nhận / đang về / còn bán ở kho), phiếu đáp ứng, thao tác theo vai trò.
// Admin đáp ứng bằng phiếu điều chuyển từ kho khác (số mặc định = phần còn thiếu) rồi đóng khi đủ.
export function ReplenishmentDetail({ id }: { id: number }) {
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const request = useReplenishment(id);
  const action = useReplenishmentAction();
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [fulfilling, setFulfilling] = useState(false);

  if (request.isPending) return <Skeleton className="h-96" />;
  if (request.isError) return <Alert tone="danger" title={errorMessage(request.error)} />;
  const r = request.data;
  const can = replenishmentActions(r, { userId: user?.id ?? 0, isAdmin });
  const run = async (kind: "approve" | "reject" | "close" | "cancel") => {
    setError(null);
    if ((kind === "reject" || kind === "close") && note.trim().length < 3)
      return setError("Ghi lý do (ít nhất 3 ký tự) để kho xin hàng biết.");
    try {
      await action.mutateAsync(kind === "cancel" ? { kind, id } : { kind, id, note });
      setNote("");
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <div className="space-y-6 text-sm">
      <Link href="/admin/replenishment" className="underline-offset-4 hover:underline">
        ← Bổ sung hàng
      </Link>
      <header className="flex flex-wrap items-center gap-3">
        <h2 className="display font-mono text-2xl">#{r.requestId}</h2>
        <StatusBadge value={r.status} map={REPLENISHMENT_STATUS} />
        {r.status === 1 || r.status === 4 ? <StatusBadge value={r.fulfillment} map={FULFILLMENT} /> : null}
      </header>
      <dl className="grid gap-x-6 gap-y-1 sm:grid-cols-[auto_1fr]">
        <dt className="text-muted-foreground">Kho xin hàng</dt>
        <dd>{r.warehouseName}</dd>
        <dt className="text-muted-foreground">Lý do</dt>
        <dd>{REPLENISHMENT_REASON_LABEL[r.reason] ?? "—"}</dd>
        <dt className="text-muted-foreground">Gửi lúc</dt>
        <dd>{formatDateTime(r.requestedAt)}</dd>
        {r.note ? (
          <>
            <dt className="text-muted-foreground">Ghi chú</dt>
            <dd>{r.note}</dd>
          </>
        ) : null}
        {r.decidedAt ? (
          <>
            <dt className="text-muted-foreground">Quản trị viên xử lý</dt>
            <dd>
              {formatDateTime(r.decidedAt)}
              {r.decisionNote ? ` · ${r.decisionNote}` : ""}
            </dd>
          </>
        ) : null}
      </dl>

      <LinesTable request={r} />

      {r.transferIds.length > 0 || r.purchaseOrderIds.length > 0 ? (
        <section className="space-y-1">
          <p className="font-semibold">Đáp ứng bằng</p>
          <ul className="flex flex-wrap gap-2">
            {r.transferIds.map((t) => (
              <li key={`t${t}`}>
                <Link href={`/admin/transfers/${t}`} className="underline">
                  Phiếu điều chuyển #{t}
                </Link>
              </li>
            ))}
            {r.purchaseOrderIds.map((p) => (
              <li key={`p${p}`}>Đơn mua hàng #{p}</li>
            ))}
          </ul>
        </section>
      ) : null}

      {can.canApprove || can.canReject || can.canCancel || can.canClose ? (
        <section className="space-y-2 rounded-2xl border border-border bg-card p-4">
          {can.canApprove || can.canReject || can.canClose ? (
            <Textarea
              aria-label="Ghi chú xử lý"
              placeholder="Ghi chú cho kho xin hàng (bắt buộc khi từ chối / đóng)"
              maxLength={NOTE_MAX}
              value={note}
              onChange={(e) => setNote(e.target.value)}
            />
          ) : null}
          {error ? <Alert tone="danger" title={error} /> : null}
          <div className="flex flex-wrap gap-2">
            {can.canApprove ? (
              <ConfirmButton loading={action.isPending} confirmLabel="Duyệt yêu cầu" onConfirm={() => run("approve")}>
                Duyệt
              </ConfirmButton>
            ) : null}
            {can.canReject ? (
              <Button variant="outline" disabled={action.isPending} onClick={() => run("reject")}>
                Từ chối
              </Button>
            ) : null}
            {can.canFulfil ? (
              <Button variant="outline" onClick={() => setFulfilling(!fulfilling)}>
                <ArrowLeftRight /> Điều chuyển từ kho khác
              </Button>
            ) : null}
            {can.canClose ? (
              <Button variant="outline" disabled={action.isPending} onClick={() => run("close")}>
                Đóng yêu cầu
              </Button>
            ) : null}
            {can.canCancel ? (
              <ConfirmButton loading={action.isPending} confirmLabel="Hủy yêu cầu này" onConfirm={() => run("cancel")}>
                Hủy yêu cầu
              </ConfirmButton>
            ) : null}
          </div>
        </section>
      ) : null}

      {fulfilling && can.canFulfil ? <FulfilByTransfer request={r} /> : null}
    </div>
  );
}

function LinesTable({ request }: { request: Replenishment }) {
  return (
    <div className="overflow-x-auto rounded-2xl border border-border">
      <table className="w-full min-w-[560px] text-left">
        <thead className="bg-muted/50 text-xs text-muted-foreground">
          <tr>
            <th className="px-3 py-2">Hàng</th>
            <th className="px-3 py-2 text-right">Xin</th>
            <th className="px-3 py-2 text-right">Đã nhận</th>
            <th className="px-3 py-2 text-right">Đang về</th>
            <th className="px-3 py-2 text-right">Còn bán ở kho</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {request.lines.map((l) => (
            <tr key={l.productVariantId}>
              <td className="px-3 py-2">
                <span className="block">{l.productName}</span>
                <span className="font-mono text-xs text-muted-foreground">{l.sku}</span>
              </td>
              <td className="px-3 py-2 text-right tabular-nums">{l.quantity}</td>
              <td className="px-3 py-2 text-right tabular-nums">{l.receivedQuantity}</td>
              <td className="px-3 py-2 text-right tabular-nums">{l.incomingQuantity}</td>
              <td className="px-3 py-2 text-right tabular-nums">{l.currentAvailable}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

// Phiếu điều chuyển đáp ứng yêu cầu: kho đến = kho xin (cố định), kho đi chọn, số mặc định = phần còn thiếu
function FulfilByTransfer({ request }: { request: Replenishment }) {
  const router = useRouter();
  const warehouses = useMyWarehouses();
  const transfer = useTransferAction();
  const [from, setFrom] = useState<number | null>(null);
  const [quantities, setQuantities] = useState<Record<number, number>>(() =>
    Object.fromEntries(remainingLines(request.lines).map((l) => [l.productVariantId, l.quantity])),
  );
  const [error, setError] = useState<string | null>(null);
  const lines = request.lines
    .map((l) => ({ productVariantId: l.productVariantId, quantity: quantities[l.productVariantId] ?? 0 }))
    .filter((l) => l.quantity > 0);

  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-5"
      onSubmit={async (e) => {
        e.preventDefault();
        const blocker = createBlocker({ fromWarehouseId: from, toWarehouseId: request.warehouseId, lines });
        setError(blocker);
        if (blocker) return;
        try {
          const created = await transfer.mutateAsync({
            kind: "create",
            fromWarehouseId: from!,
            toWarehouseId: request.warehouseId,
            reason: `Bổ sung hàng theo yêu cầu #${request.requestId}`,
            lines,
            replenishmentRequestId: request.requestId,
          });
          router.push(`/admin/transfers/${created.transferId}`);
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <p className="font-semibold">Phiếu điều chuyển tới {request.warehouseName}</p>
      <label className="block space-y-1">
        <span className="block font-medium">Kho đi</span>
        <Select value={from ?? ""} onChange={(e) => setFrom(Number(e.target.value) || null)}>
          <option value="">Chọn kho</option>
          {warehouses.data
            ?.filter((w) => w.warehouseId !== request.warehouseId)
            .map((w) => (
              <option key={w.warehouseId} value={w.warehouseId}>
                {w.warehouseName}
              </option>
            ))}
        </Select>
      </label>
      <ul className="divide-y divide-border">
        {request.lines.map((l) => (
          <li key={l.productVariantId} className="flex items-center gap-2 py-2">
            <span className="min-w-0 flex-1 truncate">
              {l.productName} · <span className="font-mono text-xs">{l.sku}</span>
            </span>
            <Input
              aria-label={`Số chuyển ${l.sku}`}
              inputMode="numeric"
              className="w-24 text-right"
              value={quantities[l.productVariantId] ?? 0}
              onChange={(e) =>
                setQuantities((q) => ({ ...q, [l.productVariantId]: Number(e.target.value.replace(/\D/g, "")) }))
              }
            />
          </li>
        ))}
      </ul>
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      <Button type="submit" loading={transfer.isPending}>
        Tạo phiếu điều chuyển (đã gắn yêu cầu)
      </Button>
    </form>
  );
}

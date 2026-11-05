"use client";

import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime } from "@/lib/format";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { useTransfer, useTransferAction, useTransferShipping } from "./transfer-api";
import { TransferShippingPanel } from "./transfer-shipping-panel";
import { shipsByCarrier, showsShippingPanel } from "./transfer-shipping-rules";
import {
  TRANSFER_ACTION,
  TRANSFER_STATUS,
  quantityLines,
  transferActions,
  type StockTransfer,
  type TransferLine,
} from "./transfer-rules";

// Chi tiết phiếu điều chuyển: dòng hàng (yêu cầu / đã xuất / đã nhận / mất / đang chuyển), nhật ký, thao tác theo vai trò + kho.
export function TransferDetail({ id }: { id: number }) {
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const myWarehouses = useMyWarehouses(user !== null && !isAdmin);
  const transfer = useTransfer(id);
  const shipping = useTransferShipping(id);
  const action = useTransferAction();
  const [note, setNote] = useState("");
  const [panel, setPanel] = useState<"ship" | "receive" | "resolve" | null>(null);

  if (transfer.isPending) return <Skeleton className="h-96" />;
  if (transfer.isError) return <Alert tone="danger" title={errorMessage(transfer.error)} />;
  const t = transfer.data;
  const can = transferActions(t, {
    userId: user?.id ?? 0,
    isAdmin,
    operableWarehouseIds: (myWarehouses.data ?? []).map((w) => w.warehouseId),
  });
  const simple = (kind: "approve" | "reject" | "cancel") => action.mutate({ kind, id, note });
  // Cùng điều kiện "kho đi" với canShip: Admin hoặc người phụ trách kho đi
  const canOperateFrom = isAdmin || (myWarehouses.data ?? []).some((w) => w.warehouseId === t.fromWarehouseId);
  const byCarrier = shipsByCarrier(shipping.data);

  return (
    <div className="space-y-6 text-sm">
      <Link href="/admin/transfers" className="underline-offset-4 hover:underline">
        ← Điều chuyển kho
      </Link>
      <header className="flex flex-wrap items-center gap-3">
        <h2 className="display font-mono text-2xl">{t.code}</h2>
        <StatusBadge value={t.status} map={TRANSFER_STATUS} />
        <span>
          {t.fromWarehouseName} → {t.toWarehouseName}
        </span>
      </header>
      {t.reason ? <p>Lý do: {t.reason}</p> : null}
      {t.closeReason ? <Alert title={`Đóng phiếu: ${t.closeReason}`} /> : null}
      {t.shippingNote ? <p className="text-muted-foreground">Vận chuyển: {t.shippingNote}</p> : null}

      <LinesTable lines={t.lines} />

      {shipping.isError ? <Alert tone="danger" title={errorMessage(shipping.error)} /> : null}
      {shipping.data && showsShippingPanel(t, shipping.data) ? (
        <TransferShippingPanel transfer={t} shipping={shipping.data} canOperateFrom={canOperateFrom} />
      ) : null}

      {can.canApprove || can.canReject || can.canCancel ? (
        <section className="space-y-2 rounded-2xl border border-border bg-card p-4">
          <Textarea
            aria-label="Ghi chú"
            placeholder="Ghi chú (bắt buộc khi từ chối / hủy)"
            maxLength={500}
            value={note}
            onChange={(e) => setNote(e.target.value)}
          />
          <div className="flex flex-wrap gap-2">
            {can.canApprove ? (
              <ConfirmButton
                loading={action.isPending}
                confirmLabel="Duyệt và giữ hàng ở kho đi"
                onConfirm={() => simple("approve")}
              >
                Duyệt
              </ConfirmButton>
            ) : null}
            {can.canReject ? (
              <ConfirmButton
                loading={action.isPending}
                disabled={!note.trim()}
                confirmLabel="Xác nhận từ chối"
                onConfirm={() => simple("reject")}
              >
                Từ chối
              </ConfirmButton>
            ) : null}
            {can.canCancel ? (
              <ConfirmButton
                loading={action.isPending}
                disabled={!note.trim()}
                confirmLabel="Xác nhận hủy phiếu"
                onConfirm={() => simple("cancel")}
              >
                Hủy phiếu
              </ConfirmButton>
            ) : null}
          </div>
        </section>
      ) : null}

      <div className="flex flex-wrap gap-2">
        {can.canShip ? <Button onClick={() => setPanel(panel === "ship" ? null : "ship")}>Xuất kho</Button> : null}
        {can.canReceive ? (
          <Button onClick={() => setPanel(panel === "receive" ? null : "receive")}>Nhận hàng</Button>
        ) : null}
        {can.canResolve ? (
          <Button variant="outline" onClick={() => setPanel(panel === "resolve" ? null : "resolve")}>
            Ghi mất / hỏng khi chuyển
          </Button>
        ) : null}
      </div>
      {panel ? (
        <QuantityPanel
          key={panel}
          kind={panel}
          transfer={t}
          lockFull={panel === "ship" && byCarrier}
          onDone={() => setPanel(null)}
        />
      ) : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}

      <section className="space-y-1">
        <h3 className="font-semibold">Nhật ký</h3>
        <ol className="space-y-1 border-l border-border pl-3 text-xs">
          {t.events.map((e, i) => (
            <li key={`${e.at}-${i}`}>
              <span className="font-medium">{TRANSFER_ACTION[e.action] ?? e.action}</span> · {e.userName} ·{" "}
              {formatDateTime(e.at)}
              {e.note ? <span className="block text-muted-foreground">{e.note}</span> : null}
            </li>
          ))}
        </ol>
      </section>
    </div>
  );
}

function LinesTable({ lines }: { lines: TransferLine[] }) {
  return (
    <div className="overflow-x-auto rounded-2xl border border-border bg-card">
      <table className="w-full">
        <thead className="text-left text-xs text-muted-foreground">
          <tr className="border-b border-border">
            <th className="p-3 font-medium">Hàng</th>
            <th className="p-3 text-right font-medium">Yêu cầu</th>
            <th className="p-3 text-right font-medium">Đã xuất</th>
            <th className="p-3 text-right font-medium">Đã nhận</th>
            <th className="p-3 text-right font-medium">Mất / hỏng</th>
            <th className="p-3 text-right font-medium">Đang chuyển</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border tabular-nums">
          {lines.map((l) => (
            <tr key={l.productVariantId}>
              <td className="p-3">
                {l.productName}
                <span className="block font-mono text-xs text-muted-foreground">{l.sku}</span>
              </td>
              <td className="p-3 text-right">{l.quantity}</td>
              <td className="p-3 text-right">{l.shippedQuantity}</td>
              <td className="p-3 text-right">{l.receivedQuantity}</td>
              <td className="p-3 text-right">{l.lostQuantity}</td>
              <td className={l.inTransitQuantity > 0 ? "p-3 text-right font-semibold" : "p-3 text-right"}>
                {l.inTransitQuantity}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

// Xuất (mặc định đủ số đã duyệt), nhận (mặc định đủ số đang chuyển), ghi mất / hỏng (Admin, có lý do).
// lockFull: đã mua vận đơn → xuất đúng đủ số (label khai đủ hàng; muốn xuất ít hơn phải hủy vận đơn trước).
function QuantityPanel({
  kind,
  transfer: t,
  lockFull = false,
  onDone,
}: {
  kind: "ship" | "receive" | "resolve";
  transfer: StockTransfer;
  lockFull?: boolean;
  onDone: () => void;
}) {
  const action = useTransferAction();
  const max = (l: TransferLine) => (kind === "ship" ? l.quantity : l.inTransitQuantity);
  const [values, setValues] = useState<Record<number, number>>(() =>
    Object.fromEntries(t.lines.map((l) => [l.productVariantId, kind === "resolve" ? 0 : max(l)])),
  );
  const [final, setFinal] = useState(true);
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);
  const title = {
    ship: "Xuất kho (trừ tồn kho đi)",
    receive: "Nhận hàng (cộng tồn kho đến)",
    resolve: "Ghi mất / hỏng khi chuyển",
  }[kind];

  const submit = async () => {
    const lines = quantityLines(
      t.lines,
      lockFull ? Object.fromEntries(t.lines.map((l) => [l.productVariantId, max(l)])) : values,
      max,
      kind === "ship"
        ? "Chưa xuất sản phẩm nào: hủy phiếu thay vì xuất 0."
        : kind === "receive"
          ? "Nhập số đã nhận."
          : "Nhập số mất / hỏng.",
    );
    if ("error" in lines) return setError(lines.error);
    if (kind === "resolve" && !text.trim()) return setError("Ghi lý do mất / hỏng.");
    setError(null);
    try {
      if (kind === "ship") await action.mutateAsync({ kind, id: t.transferId, lines, shippingNote: text });
      else if (kind === "receive") await action.mutateAsync({ kind, id: t.transferId, lines, final, note: text });
      else
        await action.mutateAsync({
          kind,
          id: t.transferId,
          lines: lines.map((l) => ({ productVariantId: l.productVariantId, lostQuantity: l.quantity })),
          reason: text,
        });
      onDone();
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <section className="space-y-3 rounded-2xl border border-border bg-card p-4">
      <p className="font-semibold">{title}</p>
      {lockFull ? (
        <p className="text-xs text-muted-foreground">
          Đi bằng vận đơn đã mua: xuất đủ số trên phiếu. Muốn xuất ít hơn, hủy vận đơn trước.
        </p>
      ) : null}
      {t.lines
        .filter((l) => max(l) > 0)
        .map((l) => (
          <label key={l.productVariantId} className="flex items-center justify-between gap-2">
            <span className="min-w-0 truncate">
              {l.productName} <span className="font-mono text-xs text-muted-foreground">{l.sku}</span>
            </span>
            <span className="flex items-center gap-1">
              <Input
                aria-label={`Số lượng ${l.sku}`}
                inputMode="numeric"
                className="w-20 text-right"
                readOnly={lockFull}
                value={lockFull ? max(l) : (values[l.productVariantId] ?? 0)}
                onChange={(e) =>
                  setValues((v) => ({ ...v, [l.productVariantId]: Number(e.target.value.replace(/\D/g, "")) }))
                }
              />
              <span className="text-xs text-muted-foreground">/ {max(l)}</span>
            </span>
          </label>
        ))}
      {kind === "receive" ? (
        <label className="flex items-center gap-2">
          <input
            type="checkbox"
            className="size-4 accent-[var(--ink)]"
            checked={final}
            onChange={(e) => setFinal(e.target.checked)}
          />
          Hàng tới chỉ có vậy (phần còn thiếu chuyển sang Chênh lệch để Admin xử lý)
        </label>
      ) : null}
      <Input
        aria-label="Ghi chú"
        placeholder={
          kind === "ship"
            ? "Thông tin vận chuyển (xe, người giao…)"
            : kind === "receive"
              ? "Ghi chú"
              : "Lý do mất / hỏng"
        }
        maxLength={kind === "ship" ? 300 : 500}
        value={text}
        onChange={(e) => setText(e.target.value)}
      />
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      <ConfirmButton loading={action.isPending} confirmLabel="Xác nhận" onConfirm={submit}>
        {kind === "ship" ? "Xuất kho" : kind === "receive" ? "Ghi nhận đã nhận" : "Ghi mất / hỏng"}
      </ConfirmButton>
    </section>
  );
}

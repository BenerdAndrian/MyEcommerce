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
import { cn } from "@/lib/cn";
import { formatDate, formatDateTime, formatMoney } from "@/lib/format";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { useStocktake, useStocktakeAction } from "./stocktake-api";
import {
  STOCKTAKE_STATUS,
  StocktakeStatus,
  countLines,
  stocktakeActions,
  surplusNeedingExpiry,
  type Stocktake,
} from "./stocktake-rules";

// Phiếu kiểm kê: đang đếm → ô nhập số đếm (đếm mù, không có số sổ), lưu từng phần, nộp; chờ duyệt → sổ / đếm / chênh lệch / giá trị,
// duyệt (ghi sổ kho) hoặc không duyệt (ghi lý do); đã duyệt → số đã ghi sổ.
export function StocktakeDetail({ id }: { id: number }) {
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const myWarehouses = useMyWarehouses(user !== null && !isAdmin);
  const sheet = useStocktake(id);
  const action = useStocktakeAction();

  if (sheet.isPending) return <Skeleton className="h-96" />;
  if (sheet.isError) return <Alert tone="danger" title={errorMessage(sheet.error)} />;
  const s = sheet.data;
  const can = stocktakeActions(s, {
    isAdmin,
    canOperate: (myWarehouses.data ?? []).some((w) => w.warehouseId === s.warehouseId),
  });

  return (
    <div className="space-y-5 text-sm">
      <Link href="/admin/stocktakes" className="underline-offset-4 hover:underline">
        ← Kiểm kê
      </Link>
      <header className="flex flex-wrap items-center gap-3">
        <h2 className="display font-mono text-2xl">{s.code}</h2>
        <StatusBadge value={s.status} map={STOCKTAKE_STATUS} />
        <span className="text-muted-foreground">
          Đã đếm {s.countedLines}/{s.totalLines} hàng · lập {formatDateTime(s.createdAt)}
        </span>
      </header>
      {s.note ? <p>Ghi chú: {s.note}</p> : null}
      {s.reviewNote ? (
        <Alert
          title={`Ghi chú khi duyệt${s.reviewedAt ? ` (${formatDateTime(s.reviewedAt)})` : ""}: ${s.reviewNote}`}
        />
      ) : null}
      {s.status !== StocktakeStatus.Counting && s.varianceValue !== null ? (
        <Alert tone={s.requiresAdmin ? "warning" : "info"} title={`Chênh lệch giá trị ${formatMoney(s.varianceValue)}`}>
          Thiếu {formatMoney(s.lossValue)} · thừa {formatMoney(s.gainValue)}
          {s.approvalThreshold !== null ? ` · ngưỡng cần Admin duyệt ${formatMoney(s.approvalThreshold)}` : ""}
        </Alert>
      ) : null}

      {can.canCount ? <CountForm sheet={s} /> : <ResultTable sheet={s} />}

      <div className="flex flex-wrap gap-2">
        {can.canSubmit ? (
          <ConfirmButton
            loading={action.isPending}
            confirmLabel="Nộp phiếu (không sửa số đếm được nữa)"
            onConfirm={() => action.mutate({ kind: "submit", id })}
          >
            Nộp phiếu
          </ConfirmButton>
        ) : null}
        {can.canCancel ? (
          <ConfirmButton
            loading={action.isPending}
            confirmLabel="Xác nhận hủy phiếu"
            onConfirm={() => action.mutate({ kind: "cancel", id })}
          >
            Hủy phiếu
          </ConfirmButton>
        ) : null}
      </div>
      {can.needsAdmin ? <p className="text-warning">Chênh lệch vượt ngưỡng: cần quản trị viên duyệt.</p> : null}
      {can.canReview ? <ReviewPanel sheet={s} /> : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </div>
  );
}

function CountForm({ sheet }: { sheet: Stocktake }) {
  const action = useStocktakeAction();
  const [values, setValues] = useState<Record<number, string>>(() =>
    Object.fromEntries(
      sheet.lines.map((l) => [l.productVariantId, l.countedQuantity === null ? "" : String(l.countedQuantity)]),
    ),
  );
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  return (
    <form
      className="space-y-3"
      onSubmit={async (e) => {
        e.preventDefault();
        setSaved(false);
        const lines = countLines(values);
        if ("error" in lines) return setError(lines.error);
        setError(null);
        try {
          await action.mutateAsync({ kind: "counts", id: sheet.stocktakeId, lines });
          setSaved(true);
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <div className="overflow-x-auto rounded-2xl border border-border bg-card">
        <table className="w-full">
          <thead className="text-left text-xs text-muted-foreground">
            <tr className="border-b border-border">
              <th className="p-3 font-medium">Hàng</th>
              <th className="p-3 text-right font-medium">Số đếm thực tế</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {sheet.lines.map((l) => (
              <tr key={l.productVariantId}>
                <td className="p-3">
                  {l.productName}
                  <span className="block font-mono text-xs text-muted-foreground">
                    {l.sku}
                    {l.countableLots.length > 0 ? " · hàng theo lô: nhập tổng số đếm" : ""}
                  </span>
                </td>
                <td className="p-3 text-right">
                  <Input
                    aria-label={`Số đếm ${l.sku}`}
                    inputMode="numeric"
                    className="ml-auto w-24 text-right"
                    value={values[l.productVariantId] ?? ""}
                    onChange={(e) =>
                      setValues((v) => ({ ...v, [l.productVariantId]: e.target.value.replace(/\D/g, "") }))
                    }
                  />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      {saved ? <Alert tone="success" title="Đã lưu số đếm. Nộp phiếu khi đếm xong." /> : null}
      <Button type="submit" variant="outline" loading={action.isPending}>
        Lưu số đếm
      </Button>
    </form>
  );
}

function ResultTable({ sheet }: { sheet: Stocktake }) {
  return (
    <div className="overflow-x-auto rounded-2xl border border-border bg-card">
      <table className="w-full">
        <thead className="text-left text-xs text-muted-foreground">
          <tr className="border-b border-border">
            <th className="p-3 font-medium">Hàng</th>
            <th className="p-3 text-right font-medium">Sổ</th>
            <th className="p-3 text-right font-medium">Đếm</th>
            <th className="p-3 text-right font-medium">Chênh</th>
            <th className="p-3 text-right font-medium">Giá trị</th>
            <th className="p-3 text-right font-medium">Đã ghi sổ</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border tabular-nums">
          {sheet.lines.map((l) => (
            <tr key={l.productVariantId}>
              <td className="p-3">
                {l.productName}
                <span className="block font-mono text-xs text-muted-foreground">
                  {l.sku}
                  {l.expiresAt ? ` · HSD ${formatDate(l.expiresAt)}` : ""}
                  {l.supersededByStocktakeId ? ` · thay bằng phiếu #${l.supersededByStocktakeId}` : ""}
                </span>
              </td>
              <td className="p-3 text-right">{l.bookQuantity ?? "—"}</td>
              <td className="p-3 text-right">{l.countedQuantity ?? "chưa đếm"}</td>
              <td
                className={cn(
                  "p-3 text-right font-semibold",
                  (l.variance ?? 0) < 0 && "text-danger",
                  (l.variance ?? 0) > 0 && "text-success",
                )}
              >
                {l.variance === null ? "—" : l.variance > 0 ? `+${l.variance}` : l.variance}
              </td>
              <td className="p-3 text-right">{l.varianceValue === null ? "—" : formatMoney(l.varianceValue)}</td>
              <td className="p-3 text-right">{l.postedDelta ?? "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function ReviewPanel({ sheet }: { sheet: Stocktake }) {
  const action = useStocktakeAction();
  const [note, setNote] = useState("");
  const needExpiry = surplusNeedingExpiry(sheet);
  const [expiries, setExpiries] = useState<Record<number, string>>({});
  const missingExpiry = needExpiry.some((l) => !expiries[l.productVariantId]);

  return (
    <section className="space-y-3 rounded-2xl border border-info/30 bg-card p-4">
      <p className="font-semibold">Duyệt phiếu</p>
      <p className="text-muted-foreground">
        Duyệt = ghi thiếu / thừa vào sổ kho theo giá vốn bình quân; phiếu đã duyệt không sửa được.
      </p>
      {needExpiry.map((l) => (
        <label key={l.productVariantId} className="flex flex-wrap items-center gap-2">
          <span>Hạn sử dụng của phần thừa — {l.productName}</span>
          <Input
            type="date"
            className="w-44"
            value={expiries[l.productVariantId] ?? ""}
            onChange={(e) => setExpiries((v) => ({ ...v, [l.productVariantId]: e.target.value }))}
          />
        </label>
      ))}
      <Textarea
        aria-label="Ghi chú duyệt"
        placeholder="Ghi chú (bắt buộc khi không duyệt)"
        maxLength={500}
        value={note}
        onChange={(e) => setNote(e.target.value)}
      />
      <div className="flex flex-wrap gap-2">
        <ConfirmButton
          loading={action.isPending}
          disabled={missingExpiry}
          confirmLabel="Duyệt và ghi sổ kho"
          onConfirm={() =>
            action.mutate({
              kind: "approve",
              id: sheet.stocktakeId,
              note,
              surplusExpiries: needExpiry.map((l) => ({
                productVariantId: l.productVariantId,
                expiresAt: `${expiries[l.productVariantId]}T00:00:00Z`,
              })),
            })
          }
        >
          Duyệt
        </ConfirmButton>
        <ConfirmButton
          loading={action.isPending}
          disabled={!note.trim()}
          confirmLabel="Xác nhận không duyệt (đếm lại bằng phiếu mới)"
          onConfirm={() => action.mutate({ kind: "reject", id: sheet.stocktakeId, note })}
        >
          Không duyệt
        </ConfirmButton>
      </div>
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </section>
  );
}

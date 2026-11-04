"use client";

import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  ADJUSTMENT_KIND,
  ADJUSTMENT_STATUS,
  BUYER_TYPE,
  INVOICE_STATUS,
  adjustmentActions,
  attentionReasons,
  invoiceActions,
  type InvoiceAdjustment,
  type InvoiceLine,
  type SalesInvoice,
} from "./invoice-admin-rules";
import {
  useAdminInvoice,
  useInvoiceAction,
  useInvoiceAdjustments,
  useInvoiceCancelReasons,
  type BuyerInput,
} from "./invoices-admin-api";

// Chi tiết hóa đơn: số / ký hiệu / mã tra cứu, người mua, dòng hàng + thuế, lỗi phát hành, các thao tác của kế toán
// (phát hành lại, sửa người mua khi chưa phát hành, hủy có lý do, yêu cầu thay thế), điều chỉnh / thay thế kèm theo.
export function InvoiceDetail({ id }: { id: number }) {
  const invoice = useAdminInvoice(id);
  const adjustments = useInvoiceAdjustments(id);
  const action = useInvoiceAction();
  const [panel, setPanel] = useState<"buyer" | "cancel" | "replace" | null>(null);

  if (invoice.isPending) return <Skeleton className="h-96" />;
  if (invoice.isError) return <Alert tone="danger" title={errorMessage(invoice.error)} />;
  const inv = invoice.data;
  const can = invoiceActions(inv);
  const reasons = attentionReasons(inv);

  return (
    <div className="space-y-6">
      <Link href="/admin/invoices" className="text-sm underline-offset-4 hover:underline">
        ← Danh sách hóa đơn
      </Link>

      <header className="flex flex-wrap items-center gap-3">
        <h2 className="display text-2xl">{inv.invoiceNo ? `Số ${inv.invoiceNo}` : inv.reference}</h2>
        <StatusBadge value={inv.status} map={INVOICE_STATUS} />
        <Link href={`/admin/orders/${inv.orderId}`} className="text-sm underline-offset-4 hover:underline">
          Đơn #{inv.orderId}
        </Link>
      </header>

      {reasons.map((reason) => (
        <Alert key={reason} tone="warning" title={reason} />
      ))}
      {inv.lastError ? (
        <Alert tone="danger" title={`Lỗi lần ${inv.attempts}`}>
          <span className="whitespace-pre-wrap break-words">{inv.lastError}</span>
          {inv.nextAttemptAt ? <span className="block">Thử lại lúc {formatDateTime(inv.nextAttemptAt)}</span> : null}
        </Alert>
      ) : null}

      <div className="flex flex-wrap gap-2">
        {can.canRetry ? (
          <Button
            loading={action.isPending && action.variables?.kind === "retry"}
            onClick={() => action.mutate({ kind: "retry", id })}
          >
            Phát hành lại
          </Button>
        ) : null}
        {can.canEditBuyer ? (
          <Button variant="outline" onClick={() => setPanel(panel === "buyer" ? null : "buyer")}>
            Sửa người mua
          </Button>
        ) : null}
        {can.canReplace ? (
          <Button variant="outline" onClick={() => setPanel(panel === "replace" ? null : "replace")}>
            Yêu cầu thay thế
          </Button>
        ) : null}
        {can.canCancel ? (
          <Button variant="outline" onClick={() => setPanel(panel === "cancel" ? null : "cancel")}>
            Hủy hóa đơn
          </Button>
        ) : null}
      </div>
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}

      {panel === "buyer" ? (
        <BuyerForm
          title="Sửa người mua (hóa đơn chưa phát hành)"
          invoice={inv}
          submitLabel="Lưu người mua"
          busy={action.isPending}
          onSubmit={async (buyer) => {
            await action.mutateAsync({ kind: "buyer", id, buyer });
            setPanel(null);
          }}
        />
      ) : null}
      {panel === "replace" ? (
        <BuyerForm
          title="Yêu cầu hóa đơn thay thế (lập sai người mua / thông tin)"
          invoice={inv}
          withReason
          submitLabel="Gửi yêu cầu thay thế"
          busy={action.isPending}
          onSubmit={async (buyer, reason) => {
            await action.mutateAsync({ kind: "replace", id, reason: reason ?? "", buyer });
            setPanel(null);
          }}
        />
      ) : null}
      {panel === "cancel" ? <CancelForm invoice={inv} onDone={() => setPanel(null)} /> : null}

      <div className="grid gap-4 lg:grid-cols-2">
        <InfoCard title="Hóa đơn">
          <Info
            label="Ký hiệu / số"
            value={inv.invoiceNo ? `${inv.series ?? "—"} / ${inv.invoiceNo}` : "Chưa phát hành"}
          />
          <Info label="Mã tra cứu" value={inv.lookupCode ?? "—"} />
          <Info label="Nhà cung cấp" value={inv.providerCode ?? "—"} />
          <Info label="Mã tham chiếu" value={inv.reference} />
          <Info label="Phát hành lúc" value={formatDateTime(inv.issuedAt)} />
          <Info label="Tạo lúc" value={formatDateTime(inv.createdAt)} />
          {inv.cancelledAt ? (
            <Info label="Hủy lúc" value={`${formatDateTime(inv.cancelledAt)} · ${inv.cancelReason ?? ""}`} />
          ) : null}
        </InfoCard>
        <InfoCard title="Người mua">
          <Info label="Loại" value={BUYER_TYPE[inv.buyerType] ?? "—"} />
          <Info label="Tên" value={inv.buyerName} />
          <Info label="Mã số thuế" value={inv.buyerTaxCode ?? "—"} />
          <Info label="Địa chỉ" value={inv.buyerAddress ?? "—"} />
          <Info label="Email" value={inv.buyerEmail ?? "—"} />
        </InfoCard>
      </div>

      <LinesTable lines={inv.lines} currency={inv.currency} totals={inv} />

      <section className="space-y-3">
        <h3 className="text-lg font-semibold">Điều chỉnh / thay thế</h3>
        {adjustments.isPending ? <Skeleton className="h-16" /> : null}
        {adjustments.data?.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có.</p> : null}
        {adjustments.data?.map((adj) => (
          <AdjustmentCard key={adj.adjustmentId} adjustment={adj} currency={inv.currency} />
        ))}
      </section>
    </div>
  );
}

function InfoCard({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="space-y-2 rounded-2xl border border-border bg-card p-5 text-sm">
      <h3 className="font-semibold">{title}</h3>
      <dl className="space-y-1">{children}</dl>
    </section>
  );
}

function Info({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="text-right break-words">{value}</dd>
    </div>
  );
}

function LinesTable({
  lines,
  currency,
  totals,
}: {
  lines: InvoiceLine[];
  currency: string;
  totals: { totalAmount: number; amountBeforeTax: number; taxAmount: number };
}) {
  return (
    <section className="overflow-x-auto rounded-2xl border border-border bg-card">
      <table className="w-full text-sm">
        <thead className="text-left text-xs text-muted-foreground">
          <tr className="border-b border-border">
            <th className="p-3 font-medium">Hàng hóa, dịch vụ</th>
            <th className="p-3 text-right font-medium">SL</th>
            <th className="p-3 text-right font-medium">Chưa thuế</th>
            <th className="p-3 text-right font-medium">Thuế suất</th>
            <th className="p-3 text-right font-medium">Tiền thuế</th>
            <th className="p-3 text-right font-medium">Thành tiền</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border tabular-nums">
          {lines.map((line, index) => (
            <tr key={`${line.name}-${index}`}>
              <td className="p-3">
                {line.name}
                {line.sku ? <span className="block text-xs text-muted-foreground">{line.sku}</span> : null}
                {line.isGift ? <Badge tone="accent">Quà tặng</Badge> : null}
              </td>
              <td className="p-3 text-right">{line.quantity}</td>
              <td className="p-3 text-right">{formatMoney(line.amountBeforeTax, currency)}</td>
              <td className="p-3 text-right">{line.notSubjectToVat ? "KCT" : `${line.vatRatePercent}%`}</td>
              <td className="p-3 text-right">{formatMoney(line.taxAmount, currency)}</td>
              <td className="p-3 text-right font-medium">{formatMoney(line.amount, currency)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot className="border-t border-border font-semibold tabular-nums">
          <tr>
            <td className="p-3" colSpan={2}>
              Tổng
            </td>
            <td className="p-3 text-right">{formatMoney(totals.amountBeforeTax, currency)}</td>
            <td />
            <td className="p-3 text-right">{formatMoney(totals.taxAmount, currency)}</td>
            <td className="p-3 text-right">{formatMoney(totals.totalAmount, currency)}</td>
          </tr>
        </tfoot>
      </table>
    </section>
  );
}

function BuyerForm({
  title,
  invoice,
  withReason,
  submitLabel,
  busy,
  onSubmit,
}: {
  title: string;
  invoice: SalesInvoice;
  withReason?: boolean;
  submitLabel: string;
  busy: boolean;
  onSubmit: (buyer: BuyerInput, reason?: string) => Promise<void>;
}) {
  const [buyer, setBuyer] = useState<BuyerInput>({
    buyerType: invoice.buyerType,
    name: invoice.buyerName,
    taxCode: invoice.buyerTaxCode ?? "",
    address: invoice.buyerAddress ?? "",
    email: invoice.buyerEmail ?? "",
  });
  const [reason, setReason] = useState("");
  const company = buyer.buyerType === 1;
  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-5 text-sm"
      onSubmit={async (e) => {
        e.preventDefault();
        try {
          await onSubmit(buyer, reason);
        } catch {
          // lỗi hiện phía trên (action.error)
        }
      }}
    >
      <p className="font-semibold">{title}</p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="space-y-1">
          <span className="block font-medium">Loại người mua</span>
          <Select value={buyer.buyerType} onChange={(e) => setBuyer({ ...buyer, buyerType: Number(e.target.value) })}>
            <option value={0}>Cá nhân</option>
            <option value={1}>Công ty</option>
          </Select>
        </label>
        <label className="space-y-1">
          <span className="block font-medium">{company ? "Tên công ty" : "Họ tên"}</span>
          <Input maxLength={200} value={buyer.name} onChange={(e) => setBuyer({ ...buyer, name: e.target.value })} />
        </label>
        <label className="space-y-1">
          <span className="block font-medium">Mã số thuế{company ? "" : " (không bắt buộc)"}</span>
          <Input
            maxLength={20}
            value={buyer.taxCode}
            onChange={(e) => setBuyer({ ...buyer, taxCode: e.target.value })}
          />
        </label>
        <label className="space-y-1">
          <span className="block font-medium">Email nhận hóa đơn</span>
          <Input
            type="email"
            maxLength={200}
            value={buyer.email}
            onChange={(e) => setBuyer({ ...buyer, email: e.target.value })}
          />
        </label>
        <label className="space-y-1 sm:col-span-2">
          <span className="block font-medium">Địa chỉ{company ? "" : " (không bắt buộc)"}</span>
          <Input
            maxLength={500}
            value={buyer.address}
            onChange={(e) => setBuyer({ ...buyer, address: e.target.value })}
          />
        </label>
        {withReason ? (
          <label className="space-y-1 sm:col-span-2">
            <span className="block font-medium">Lý do thay thế</span>
            <Textarea maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
          </label>
        ) : null}
      </div>
      <Button type="submit" loading={busy} disabled={withReason && !reason.trim()}>
        {submitLabel}
      </Button>
    </form>
  );
}

function CancelForm({ invoice, onDone }: { invoice: SalesInvoice; onDone: () => void }) {
  const reasons = useInvoiceCancelReasons();
  const action = useInvoiceAction();
  const [templateId, setTemplateId] = useState("");
  const [reason, setReason] = useState("");
  const issued = invoice.status === 2;
  return (
    <div className="space-y-3 rounded-2xl border border-danger/30 bg-card p-5 text-sm">
      <p className="font-semibold">Hủy hóa đơn</p>
      <p className="text-muted-foreground">
        {issued
          ? "Hóa đơn đã phát hành: hệ thống gửi yêu cầu hủy tới nhà cung cấp trước. Thường nên lập hóa đơn thay thế / điều chỉnh thay vì hủy."
          : "Hóa đơn chưa phát hành sẽ không được phát hành nữa."}
      </p>
      <Select aria-label="Lý do mẫu" value={templateId} onChange={(e) => setTemplateId(e.target.value)}>
        <option value="">Tự nhập lý do</option>
        {reasons.data?.map((r) => (
          <option key={r.reasonTemplateId} value={r.reasonTemplateId}>
            {r.title}
          </option>
        ))}
      </Select>
      <Textarea
        aria-label="Lý do hủy"
        maxLength={500}
        placeholder="Ghi chú thêm"
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
      <ConfirmButton
        loading={action.isPending}
        disabled={!templateId && !reason.trim()}
        confirmLabel="Xác nhận hủy hóa đơn"
        onConfirm={async () => {
          try {
            await action.mutateAsync({
              kind: "cancel",
              id: invoice.invoiceId,
              reasonTemplateId: templateId ? Number(templateId) : undefined,
              reason,
            });
            onDone();
          } catch {
            // lỗi hiện ở trên
          }
        }}
      >
        Hủy hóa đơn
      </ConfirmButton>
    </div>
  );
}

function AdjustmentCard({ adjustment: adj, currency }: { adjustment: InvoiceAdjustment; currency: string }) {
  const action = useInvoiceAction();
  const can = adjustmentActions(adj);
  const [invoiceNo, setInvoiceNo] = useState("");
  const [note, setNote] = useState("");
  return (
    <article className="space-y-2 rounded-2xl border border-border bg-card p-4 text-sm">
      <div className="flex flex-wrap items-center gap-2">
        <strong>{ADJUSTMENT_KIND[adj.kind]}</strong>
        <StatusBadge value={adj.status} map={ADJUSTMENT_STATUS} />
        <span className="text-muted-foreground">{adj.reference}</span>
        <span className="ml-auto font-semibold tabular-nums">{formatMoney(adj.totalAmount, currency)}</span>
      </div>
      <p>{adj.reason}</p>
      {adj.invoiceNo ? (
        <p>
          Số hóa đơn: {adj.invoiceNo} · {formatDateTime(adj.issuedAt ?? adj.manualResolvedAt)}
        </p>
      ) : null}
      {adj.lastError ? <p className="text-danger">Lỗi: {adj.lastError}</p> : null}
      {adj.manualRequiredAt ? (
        <p className="text-muted-foreground">
          Cần làm tay từ {formatDateTime(adj.manualRequiredAt)} · đã nhắc {adj.reminderCount} lần
        </p>
      ) : null}
      {adj.manualNote ? <p className="text-muted-foreground">Ghi chú: {adj.manualNote}</p> : null}
      <div className="flex flex-wrap items-end gap-2">
        {can.canRetry ? (
          <Button
            size="sm"
            variant="outline"
            loading={action.isPending && action.variables?.kind === "adjustmentRetry"}
            onClick={() => action.mutate({ kind: "adjustmentRetry", adjustmentId: adj.adjustmentId })}
          >
            Thử lại qua API
          </Button>
        ) : null}
        {can.canResolve ? (
          <form
            className="flex flex-wrap items-end gap-2"
            onSubmit={(e) => {
              e.preventDefault();
              if (invoiceNo.trim())
                action.mutate({ kind: "adjustmentResolve", adjustmentId: adj.adjustmentId, invoiceNo, note });
            }}
          >
            <Input
              aria-label="Số hóa đơn đã lập trên cổng"
              placeholder="Số hóa đơn đã lập trên cổng"
              maxLength={50}
              className="w-56"
              value={invoiceNo}
              onChange={(e) => setInvoiceNo(e.target.value)}
            />
            <Input
              aria-label="Ghi chú làm tay"
              placeholder="Ghi chú"
              maxLength={500}
              className="w-48"
              value={note}
              onChange={(e) => setNote(e.target.value)}
            />
            <Button
              type="submit"
              size="sm"
              disabled={!invoiceNo.trim()}
              loading={action.isPending && action.variables?.kind === "adjustmentResolve"}
            >
              Ghi đã làm tay
            </Button>
          </form>
        ) : null}
      </div>
      {action.isError ? <p className="text-xs text-danger">{errorMessage(action.error)}</p> : null}
    </article>
  );
}

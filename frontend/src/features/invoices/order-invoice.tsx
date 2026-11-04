"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/feedback";
import { formatDateTime, formatMoney } from "@/lib/format";
import { BuyerType, useIssuedInvoice, useOrderInvoiceInfo, useSetOrderInvoiceInfo } from "./invoice-api";
import { InvoiceBuyerForm } from "./invoice-buyer-form";

// Hóa đơn điện tử trong chi tiết đơn: đã phát hành → số / ký hiệu / mã tra cứu; chưa → khai người mua cho đơn này
// (backend từ chối khi hóa đơn đã được lập hoặc đơn đã hủy).
export function OrderInvoice({ orderId, cancelled }: { orderId: number; cancelled: boolean }) {
  const issued = useIssuedInvoice(orderId);
  const info = useOrderInvoiceInfo(orderId);
  const setInfo = useSetOrderInvoiceInfo(orderId);
  const [editing, setEditing] = useState(false);

  if (issued.isPending || info.isPending) return <Skeleton className="h-24" />;

  return (
    <section className="space-y-3 rounded-2xl border border-border bg-card p-5">
      <p className="eyebrow">Hóa đơn điện tử</p>
      {issued.data ? (
        <dl className="space-y-1 text-sm">
          <Row label="Số hóa đơn" value={`${issued.data.series ?? ""} ${issued.data.invoiceNo}`.trim()} />
          {issued.data.lookupCode ? <Row label="Mã tra cứu" value={issued.data.lookupCode} /> : null}
          <Row label="Người mua" value={issued.data.buyerName + (issued.data.buyerTaxCode ? ` · MST ${issued.data.buyerTaxCode}` : "")} />
          {issued.data.issuedAt ? <Row label="Phát hành" value={formatDateTime(issued.data.issuedAt)} /> : null}
          <Row label="Tổng tiền" value={formatMoney(issued.data.totalAmount, issued.data.currency)} />
        </dl>
      ) : cancelled ? (
        <p className="text-sm text-muted-foreground">Đơn đã hủy, không xuất hóa đơn.</p>
      ) : editing ? (
        <InvoiceBuyerForm
          initial={info.data}
          submitLabel="Lưu cho đơn này"
          onSubmit={async (buyer) => {
            await setInfo.mutateAsync(buyer);
            setEditing(false);
          }}
          extraActions={
            <Button type="button" variant="ghost" onClick={() => setEditing(false)}>
              Hủy
            </Button>
          }
        />
      ) : (
        <div className="space-y-2 text-sm">
          <p>
            {info.data
              ? `${info.data.buyerType === BuyerType.Company ? "Công ty" : "Cá nhân"}: ${info.data.name ?? "tên người nhận hàng"}${info.data.taxCode ? ` · MST ${info.data.taxCode}` : ""}`
              : "Chưa khai: hóa đơn cá nhân theo tên người nhận hàng (hoặc thông tin mặc định trong Hồ sơ)."}
          </p>
          <p className="text-xs text-muted-foreground">Sửa được tới khi cửa hàng lập hóa đơn.</p>
          <Button variant="outline" size="sm" onClick={() => setEditing(true)}>
            {info.data ? "Sửa thông tin xuất hóa đơn" : "Xuất hóa đơn công ty / cá nhân"}
          </Button>
        </div>
      )}
    </section>
  );
}

function Row({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="text-right">{value}</dd>
    </div>
  );
}

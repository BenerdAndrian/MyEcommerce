"use client";

import { AfterSalePhotos } from "@/features/after-sales/after-sale-photos";
import { ArrowLeft } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { PageHeader, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Label, Select, Textarea } from "@/components/ui/input";
import {
  AFTER_SALE_TYPE,
  exchangeTargetText,
  AfterSaleType,
  INSPECTION_STATUS,
  reasonLabel,
  REQUEST_STATUS,
  HAND_OVER_ADDRESS_LABEL,
  RETURN_METHOD_LABEL,
} from "@/features/after-sales/after-sale-rules";
import { ProductImage } from "@/features/catalog/product-image";
import { useSession } from "@/features/auth/session-context";
import { useAdminOrder, type AdminOrderDetail } from "@/features/orders-admin/admin-orders-api";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime } from "@/lib/format";
import { AddOnRefundSection } from "./after-sale-addon-refunds";
import { RefundCards } from "@/features/refunds-admin/refund-review";
import { useAdminRefunds } from "@/features/refunds-admin/refunds-api";
import { adminAfterSaleActions, inspectionReasonLabel, needsRefundBackfill, NOTE_MAX } from "./after-sale-admin-rules";
import { ProgressSection } from "./after-sale-progress";
import { ShipmentsSection } from "./after-sale-shipments";
import {
  REASON_PURPOSE,
  useAdminAfterSale,
  useAdminAfterSaleAction,
  useAdminAfterSaleLogistics,
  useReasonTemplates,
  type AdminAfterSaleAction,
  type AfterSaleAddress,
} from "./after-sales-admin-api";

// Chạy một thao tác, trả true nếu thành công; lỗi / thông báo hiện ở đầu trang
export type AfterSaleRun = (action: AdminAfterSaleAction, done: string) => Promise<boolean>;

// Chi tiết một yêu cầu đổi / trả (Admin, kho): hàng + lý do, duyệt / từ chối, tiến trình hàng trả (vận đơn, bàn giao,
// nhận, kiểm hàng), vận đơn + mua nhãn, khoản thu, hoàn phí dịch vụ kèm theo. Mỗi nút chỉ hiện ở đúng bước của luồng.
export function AdminAfterSaleDetailView({ id }: { id: number }) {
  const detail = useAdminAfterSale(id);
  const logistics = useAdminAfterSaleLogistics(id);
  const action = useAdminAfterSaleAction(id);
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  // Tên / ảnh hàng + tiền tệ lấy từ đơn (chỉ Admin xem được đơn; kho thấy mã phiên bản, tiền theo VND mặc định)
  const order = useAdminOrder(detail.data?.orderId ?? 0, { enabled: isAdmin && detail.data !== undefined });
  const refunds = useAdminRefunds({ afterSaleId: id }, isAdmin);
  const [message, setMessage] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const run: AfterSaleRun = async (input, done) => {
    setMessage(null);
    try {
      await action.mutateAsync(input);
      setMessage({ tone: "success", text: done });
      return true;
    } catch (error) {
      setMessage({ tone: "danger", text: errorMessage(error) });
      return false;
    }
  };

  if (detail.isPending || logistics.isPending) return <Skeleton className="h-96" />;
  if (detail.isError) return <Alert tone="danger" title={errorMessage(detail.error)} />;
  if (logistics.isError) return <Alert tone="danger" title={errorMessage(logistics.error)} />;

  const d = detail.data;
  const l = logistics.data;
  const actions = adminAfterSaleActions({
    isAdmin,
    type: d.afterSaleType,
    status: d.afterSaleRequestStatus,
    inspectionStatus: d.inspectionStatus,
    returnMethod: d.returnMethod,
    receivingWarehouseId: l.receivingWarehouseId,
    returnHandedOverAt: l.returnHandedOverAt,
    returnReceivedAt: l.returnReceivedAt,
    sendBackShippingAmount: l.sendBackShippingAmount,
    shipments: l.shipments,
    payments: l.payments,
  });
  const pending = action.isPending;
  const currency = order.data?.currency ?? "VND";

  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/after-sales">
          <ArrowLeft /> Đổi / trả
        </Link>
      </Button>
      <PageHeader
        title={`${AFTER_SALE_TYPE[d.afterSaleType]} #${d.afterSaleId}`}
        description={`Gửi lúc ${formatDateTime(d.requestedAt)}`}
        actions={<StatusBadge value={d.afterSaleRequestStatus} map={REQUEST_STATUS} />}
      />
      {message ? <Alert tone={message.tone} title={message.text} /> : null}
      {d.resolutionNote ? (
        <Alert tone="info" title="Ghi chú xử lý (khách thấy)">
          {d.resolutionNote}
        </Alert>
      ) : null}

      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>
              Hàng {d.afterSaleType === AfterSaleType.Return ? "trả" : "đổi"} ·{" "}
              {/* Trang đơn chỉ Admin mở được; nhân viên kho thấy mã đơn dạng chữ */}
              {isAdmin ? (
                <Link href={`/admin/orders/${d.orderId}`} className="underline">
                  Đơn #{d.orderId}
                </Link>
              ) : (
                <>Đơn #{d.orderId}</>
              )}
            </CardTitle>
          </CardHeader>
          <CardContent className="space-y-4 text-sm">
            <ReturnedItem
              order={order.data}
              orderItemId={d.afterSaleItems?.orderItemId ?? null}
              variantId={d.afterSaleItems?.productVariantId ?? d.afterSaleExchangeItems?.productVariantId ?? null}
              quantity={d.afterSaleItems?.returnQuantity ?? d.afterSaleExchangeItems?.exchangeQuantity ?? 0}
              productName={d.afterSaleItems?.productName ?? null}
              sku={d.afterSaleItems?.sku ?? null}
            />
            {d.afterSaleExchangeItems ? (
              <p>
                Đổi sang: {exchangeTargetText(d.afterSaleExchangeItems)}
                {d.afterSaleExchangeItems.addOns.length > 0
                  ? ` · kèm ${d.afterSaleExchangeItems.addOns.map((a) => a.name).join(", ")}`
                  : ""}
              </p>
            ) : null}
            <dl className="grid gap-2">
              <Info
                label="Lý do"
                value={reasonLabel(
                  d.afterSaleType,
                  d.afterSaleType === AfterSaleType.Return ? d.returnReason : d.exchangeReason,
                )}
              />
              <Info label="Cách gửi trả" value={RETURN_METHOD_LABEL[d.returnMethod]} />
              <Info label={HAND_OVER_ADDRESS_LABEL[d.returnMethod]} value={addressText(d.pickUpAddress)} />
              {d.afterSaleType === AfterSaleType.Exchange ? (
                <Info label="Giao hàng đổi tới" value={addressText(d.deliveryAddress)} />
              ) : null}
            </dl>
            {d.note ? <p className="rounded-xl bg-muted/50 p-3">Khách ghi: {d.note}</p> : null}
            <AfterSalePhotos urls={d.imageUrls} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Kiểm hàng</CardTitle>
          </CardHeader>
          <CardContent className="space-y-2 text-sm">
            <StatusBadge value={d.inspectionStatus} map={INSPECTION_STATUS} />
            {d.inspectedAt ? <p className="text-muted-foreground">Lúc {formatDateTime(d.inspectedAt)}</p> : null}
            {inspectionReasonLabel(d.inspectionReason) ? (
              <p>Lý do: {inspectionReasonLabel(d.inspectionReason)}</p>
            ) : null}
            {d.inspectionNote ? <p>Ghi chú: {d.inspectionNote}</p> : null}
          </CardContent>
        </Card>
      </div>

      {actions.review ? <ReviewCard pending={pending} run={run} /> : null}

      <ProgressSection logistics={l} actions={actions} pending={pending} run={run} />
      <ShipmentsSection
        logistics={l}
        actions={actions}
        isAdmin={isAdmin}
        currency={currency}
        pending={pending}
        run={run}
      />
      {actions.addOnRefunds ? (
        <AddOnRefundSection afterSaleId={id} currency={currency} pending={pending} run={run} />
      ) : null}

      {/* Khoản hoàn của yêu cầu này (cùng thẻ + thao tác như màn Hoàn tiền); chỉ Admin đọc được sổ hoàn tiền */}
      {refunds.data?.length ? (
        <section className="space-y-3">
          <h2 className="text-lg font-semibold">Hoàn tiền</h2>
          <RefundCards refunds={refunds.data} showOrder={false} />
        </section>
      ) : null}
      {needsRefundBackfill(actions.refundObligation, refunds.data) ? (
        <p className="flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
          Yêu cầu trả hàng đã đạt kiểm định nhưng chưa có khoản hoàn tiền.
          <ConfirmButton
            confirmLabel="Ghi khoản hoàn"
            loading={pending}
            onConfirm={async () =>
              void (await run({ kind: "refundObligation" }, "Đã ghi khoản hoàn tiền (nếu chưa có)."))
            }
          >
            Ghi bù khoản hoàn
          </ConfirmButton>
        </p>
      ) : null}
    </div>
  );
}

function ReturnedItem({
  order,
  orderItemId,
  variantId,
  quantity,
  productName,
  sku,
}: {
  order: AdminOrderDetail | undefined;
  orderItemId: number | null;
  variantId: number | null;
  quantity: number;
  // Từ chính yêu cầu (nhân viên kho không có dữ liệu đơn): tên + SKU khi không có dòng đơn để hiện ảnh / tùy chọn
  productName: string | null;
  sku: string | null;
}) {
  const item =
    order?.orderItems.find((x) => x.orderItemID === orderItemId) ??
    order?.orderItems.find((x) => x.productVariantID === variantId);
  if (!item)
    return productName ? (
      <div>
        <p className="font-semibold">{productName}</p>
        <p className="text-muted-foreground">
          {sku ? <span className="font-mono">{sku}</span> : null} · SL {quantity}
        </p>
      </div>
    ) : (
      <p>
        Phiên bản #{variantId ?? "—"} × {quantity}
      </p>
    );
  return (
    <div className="flex gap-4">
      <ProductImage src={item.imageUrl} alt={item.productName} sizes="64px" className="size-16 shrink-0 rounded-xl" />
      <div>
        <p className="font-semibold">{item.productName}</p>
        <p className="text-muted-foreground">
          {(item.optionValues ?? []).map((v) => v.value).join(" · ") || item.sku} · SL {quantity}
        </p>
      </div>
    </div>
  );
}

function ReviewCard({ pending, run }: { pending: boolean; run: AfterSaleRun }) {
  const reasons = useReasonTemplates(REASON_PURPOSE.AfterSaleReject);
  const [declining, setDeclining] = useState(false);
  const [templateId, setTemplateId] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);

  return (
    <Card>
      <CardHeader>
        <CardTitle>Duyệt yêu cầu</CardTitle>
      </CardHeader>
      <CardContent className="space-y-3">
        {!declining ? (
          <div className="flex flex-wrap gap-2">
            <ConfirmButton
              size="md"
              confirmLabel="Duyệt yêu cầu"
              loading={pending}
              onConfirm={async () => void (await run({ kind: "approve" }, "Đã duyệt yêu cầu."))}
            >
              Duyệt
            </ConfirmButton>
            <Button variant="outline" onClick={() => setDeclining(true)}>
              Từ chối
            </Button>
          </div>
        ) : (
          <form
            className="space-y-3"
            onSubmit={async (event) => {
              event.preventDefault();
              const text = note.trim();
              if (!templateId && !text) return setError("Hãy chọn hoặc nhập lý do từ chối (khách sẽ thấy).");
              setError(null);
              const ok = await run(
                { kind: "reject", reasonTemplateId: templateId ? Number(templateId) : null, note: text || null },
                "Đã từ chối yêu cầu.",
              );
              if (ok) setDeclining(false);
            }}
          >
            {error ? <Alert tone="danger" title={error} /> : null}
            {reasons.data && reasons.data.length > 0 ? (
              <div className="space-y-1.5">
                <Label htmlFor="after-sale-reject-template">Mẫu lý do</Label>
                <Select
                  id="after-sale-reject-template"
                  value={templateId}
                  onChange={(e) => setTemplateId(e.target.value)}
                >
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
              <Label htmlFor="after-sale-reject-note">Lý do (khách sẽ thấy)</Label>
              <Textarea
                id="after-sale-reject-note"
                maxLength={NOTE_MAX}
                value={note}
                onChange={(e) => setNote(e.target.value)}
              />
            </div>
            <div className="flex gap-2">
              <Button type="submit" variant="danger" loading={pending}>
                Từ chối yêu cầu
              </Button>
              <Button type="button" variant="ghost" onClick={() => setDeclining(false)}>
                Thôi
              </Button>
            </div>
          </form>
        )}
      </CardContent>
    </Card>
  );
}

export function Info({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="text-right">{value}</dd>
    </div>
  );
}

function addressText(address: AfterSaleAddress): string {
  if (!address) return "—";
  return `${address.receiverName} · ${address.phoneNumber} · ${address.addressDetail}, ${address.wardName}, ${address.provinceName}`;
}

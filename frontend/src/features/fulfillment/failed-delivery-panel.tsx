"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime, formatUserName } from "@/lib/format";
import {
  FAILED_ACTION_LABEL,
  FailedAction,
  Fault,
  PARCEL_STATUS_LABEL,
  defaultReceipt,
  resolveBlocker,
  setDamaged,
  shipmentActions,
  type FailedDelivery,
  type FailedShipment,
} from "./failed-delivery-rules";

// Khối "Giao không thành công" trong màn đóng gói của đơn: theo từng lô có kiện thất bại / hoàn —
// yêu cầu hãng giao lại hoặc cho hoàn (qua API của hãng; hãng chưa hỗ trợ → làm ở cổng hãng), nhận lại hàng hoàn (đếm tốt / hỏng:
// tốt nhập lại kho, hỏng ghi nhận), rồi Admin chốt lỗi của ai để tạo khoản hoàn. Mọi thao tác ghi nhật ký.
const key = (orderId: number) => ["failed-delivery", orderId] as const;

export function FailedDeliveryPanel({ orderId, warehouseId }: { orderId: number; warehouseId: number }) {
  const queryClient = useQueryClient();
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const data = useQuery({
    queryKey: key(orderId),
    queryFn: async () =>
      (await api.GET("/api/warehouse/orders/{orderId}/failed-delivery", { params: { path: { orderId } } }))
        .data as unknown as FailedDelivery,
  });
  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: key(orderId) }),
      queryClient.invalidateQueries({ queryKey: ["packing", orderId] }),
      queryClient.invalidateQueries({ queryKey: ["warehouse-queue"] }),
    ]);
  const resolve = useMutation({
    mutationFn: async (input: { fault: number; note: string }) =>
      (
        await api.POST("/api/warehouse/orders/{orderId}/failed-delivery/resolve", {
          params: { path: { orderId } },
          body: { fault: input.fault as 0, note: input.note.trim() || undefined },
        })
      ).data,
    onSettled: refresh,
  });
  const [fault, setFault] = useState<number>(Fault.Customer);
  const [note, setNote] = useState("");

  if (data.isPending) return <Skeleton className="h-40" />;
  if (data.isError) return <Alert tone="danger" title={errorMessage(data.error)} />;
  const failed = data.data.shipments.filter((s) => s.warehouseId === warehouseId && shipmentActions(s).hasFailure);
  if (failed.length === 0 && !data.data.resolved && data.data.actions.length === 0) return null;
  const blocker = resolveBlocker(data.data);

  return (
    <Card className="border-danger/40">
      <CardHeader>
        <CardTitle>Giao không thành công</CardTitle>
        <CardDescription>
          Yêu cầu hãng giao lại hoặc cho hoàn; hàng về thì đếm tốt / hỏng; sau đó quản trị viên chốt lỗi của ai để hoàn
          tiền cho khách.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-5 text-sm">
        {data.data.lastCarrierResults.length > 0 ? (
          <Alert title="Kết quả từ hãng">
            <ul>
              {data.data.lastCarrierResults.map((r) => (
                <li key={r.trackingCode}>
                  {r.trackingCode}: {r.accepted ? "đã nhận yêu cầu" : "từ chối"}
                  {r.message ? ` (${r.message})` : ""}
                </li>
              ))}
            </ul>
          </Alert>
        ) : null}

        {failed.map((shipment) => (
          <ShipmentFailure key={shipment.shipmentId} orderId={orderId} shipment={shipment} onDone={refresh} />
        ))}

        <section className="space-y-2 rounded-xl bg-muted p-4">
          <p className="font-semibold">Chốt xử lý tiền (quản trị viên)</p>
          {data.data.resolved ? (
            <p>Đã chốt. Khoản hoàn nằm ở màn Hoàn tiền.</p>
          ) : !isAdmin ? (
            <p className="text-muted-foreground">Quản trị viên chốt sau khi kho nhận lại hàng.</p>
          ) : blocker ? (
            <p className="text-warning">{blocker}</p>
          ) : (
            <div className="space-y-2">
              <Select aria-label="Lỗi thuộc về" value={fault} onChange={(e) => setFault(Number(e.target.value))}>
                <option value={Fault.Customer}>
                  Khách (từ chối nhận / không liên lạc được): hoàn tiền hàng, giữ phí ship, trừ phí hoàn
                </option>
                <option value={Fault.ShopOrCarrier}>Shop / hãng vận chuyển: hoàn tiền hàng + phí ship</option>
              </Select>
              <Textarea
                aria-label="Ghi chú chốt"
                placeholder="Ghi chú"
                maxLength={500}
                value={note}
                onChange={(e) => setNote(e.target.value)}
              />
              <ConfirmButton
                loading={resolve.isPending}
                confirmLabel="Xác nhận chốt"
                onConfirm={() => resolve.mutate({ fault, note })}
              >
                Chốt và tạo khoản hoàn
              </ConfirmButton>
              {resolve.isError ? <Alert tone="danger" title={errorMessage(resolve.error)} /> : null}
            </div>
          )}
        </section>

        {data.data.actions.length > 0 ? (
          <section className="space-y-1">
            <p className="font-semibold">Nhật ký</p>
            <ol className="space-y-1 border-l border-border pl-3 text-xs">
              {data.data.actions.map((a, i) => (
                <li key={`${a.at}-${i}`}>
                  <span className="font-medium">{FAILED_ACTION_LABEL[a.action] ?? a.action}</span>
                  {a.shipmentId ? ` · lô #${a.shipmentId}` : ""} · {formatDateTime(a.at)} ·{" "}
                  {formatUserName(a.userName, a.userId)}
                  {a.reason ? <span className="block text-muted-foreground">{a.reason}</span> : null}
                </li>
              ))}
            </ol>
          </section>
        ) : null}
      </CardContent>
    </Card>
  );
}

function ShipmentFailure({
  orderId,
  shipment,
  onDone,
}: {
  orderId: number;
  shipment: FailedShipment;
  onDone: () => Promise<unknown>;
}) {
  const can = shipmentActions(shipment);
  const [reason, setReason] = useState("");
  const [receiving, setReceiving] = useState(false);
  const [lines, setLines] = useState(() => defaultReceipt(shipment));
  const [receiptNote, setReceiptNote] = useState("");
  const action = useMutation({
    mutationFn: async (input: { kind: "carrier"; action: number } | { kind: "receive" }) => {
      const path = { orderId, shipmentId: shipment.shipmentId };
      if (input.kind === "carrier")
        await api.POST("/api/warehouse/orders/{orderId}/failed-delivery/shipments/{shipmentId}/carrier-action", {
          params: { path },
          body: { action: input.action as 0, reason: reason.trim() },
        });
      else
        await api.POST("/api/warehouse/orders/{orderId}/failed-delivery/shipments/{shipmentId}/receive", {
          params: { path },
          body: {
            lines: lines.map(({ orderItemId, good, damaged }) => ({ orderItemId, good, damaged })),
            note: receiptNote.trim() || undefined,
          },
        });
    },
    onSettled: onDone,
  });

  return (
    <section className="space-y-3 rounded-xl border border-border p-4">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-semibold">Lô #{shipment.shipmentId}</span>
        {shipment.providerCode ? <Badge>{shipment.providerCode}</Badge> : null}
        {shipment.receivedBack ? <Badge tone="success">Đã nhận lại hàng</Badge> : null}
      </div>
      <ul className="space-y-1">
        {shipment.parcels.map((p) => (
          <li key={p.parcelId}>
            Kiện #{p.parcelId} {p.trackingCode ? `· ${p.trackingCode}` : ""} ·{" "}
            <span className={p.status === 6 ? "font-semibold text-danger" : ""}>{PARCEL_STATUS_LABEL[p.status]}</span>
          </li>
        ))}
      </ul>

      {can.canRedeliver || can.canReturn ? (
        <div className="space-y-2">
          <Input
            aria-label="Lý do gửi hãng"
            placeholder="Lý do (vd. khách hẹn giao lại chiều mai)"
            maxLength={500}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          <div className="flex flex-wrap gap-2">
            {can.canRedeliver ? (
              <Button
                size="sm"
                disabled={!reason.trim()}
                loading={action.isPending}
                onClick={() => action.mutate({ kind: "carrier", action: FailedAction.Redeliver })}
              >
                Yêu cầu giao lại
              </Button>
            ) : null}
            {can.canReturn ? (
              <ConfirmButton
                disabled={!reason.trim()}
                loading={action.isPending}
                confirmLabel="Xác nhận cho hoàn"
                onConfirm={() => action.mutate({ kind: "carrier", action: FailedAction.ReturnToSender })}
              >
                Cho hoàn về shop
              </ConfirmButton>
            ) : null}
          </div>
        </div>
      ) : null}

      {can.canReceive ? (
        receiving ? (
          <div className="space-y-2 rounded-lg bg-muted p-3">
            <p className="font-medium">Đếm hàng hoàn về (tốt nhập lại kho, hỏng không bán lại)</p>
            <table className="w-full">
              <thead className="text-left text-xs text-muted-foreground">
                <tr>
                  <th className="py-1 font-medium">Hàng</th>
                  <th className="py-1 text-right font-medium">Tốt</th>
                  <th className="py-1 text-right font-medium">Hỏng</th>
                </tr>
              </thead>
              <tbody>
                {lines.map((line) => (
                  <tr key={line.orderItemId}>
                    <td className="py-1 pr-2">
                      {line.productName ?? `Dòng #${line.orderItemId}`}
                      {line.sku ? (
                        <span className="block font-mono text-xs text-muted-foreground">{line.sku}</span>
                      ) : null}
                    </td>
                    <td className="py-1 text-right tabular-nums">{line.good}</td>
                    <td className="py-1 text-right">
                      <Input
                        aria-label={`Số hỏng ${line.productName ?? line.orderItemId}`}
                        inputMode="numeric"
                        className="ml-auto w-20 text-right"
                        value={line.damaged}
                        onChange={(e) =>
                          setLines((current) => setDamaged(current, line.orderItemId, Number(e.target.value)))
                        }
                      />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            <Textarea
              aria-label="Ghi chú nhận hàng"
              placeholder="Ghi chú (tình trạng hộp, ảnh đã chụp…)"
              maxLength={500}
              value={receiptNote}
              onChange={(e) => setReceiptNote(e.target.value)}
            />
            <ConfirmButton
              loading={action.isPending}
              confirmLabel="Xác nhận đã nhận"
              onConfirm={() => action.mutate({ kind: "receive" })}
            >
              Ghi nhận hàng hoàn
            </ConfirmButton>
          </div>
        ) : (
          <Button size="sm" variant="outline" onClick={() => setReceiving(true)}>
            Hàng đã về kho: đếm và nhận lại
          </Button>
        )
      ) : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </section>
  );
}

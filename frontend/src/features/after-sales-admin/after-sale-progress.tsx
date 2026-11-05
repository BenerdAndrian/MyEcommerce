"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert } from "@/components/ui/feedback";
import { Input, Label, Select, Textarea } from "@/components/ui/input";
import { useMyWarehouses, warehouseLabel } from "@/features/warehouses/warehouse-api";
import { formatDateTime } from "@/lib/format";
import type { AfterSaleRun } from "./admin-after-sale-detail";
import {
  noteLabel,
  HANDOVER_EXTRA_DAYS_MAX,
  INSPECTION_REJECT_REASONS,
  NOTE_MAX,
  NOTE_MIN,
  type adminAfterSaleActions,
} from "./after-sale-admin-rules";
import type { AdminAfterSaleLogistics } from "./after-sales-admin-api";

type Actions = ReturnType<typeof adminAfterSaleActions>;
type Form = "extend" | "handover" | "receive" | "close" | "pass" | "fail" | null;

// Tiến trình hàng trả: hạn bàn giao → khách bàn giao → kho nhận → kiểm hàng. Ngoại lệ của Admin: gia hạn bàn giao,
// ghi nhận bàn giao tay (có ghi chú), đóng yêu cầu khi không nhận được hàng.
export function ProgressSection({
  logistics,
  actions,
  pending,
  run,
}: {
  logistics: AdminAfterSaleLogistics;
  actions: Actions;
  pending: boolean;
  run: AfterSaleRun;
}) {
  const [form, setForm] = useState<Form>(null);
  const warehouses = useMyWarehouses();
  const anyAction =
    actions.prepareReturnShipment || actions.handover || actions.receive || actions.closeNotReturned || actions.inspect;
  const steps = [
    { label: "Hạn bàn giao hàng trả", value: logistics.returnHandoverDeadline },
    { label: "Quá hạn bàn giao", value: logistics.handoverOverdueAt },
    { label: "Khách đã bàn giao", value: logistics.returnHandedOverAt },
    { label: "Kho đã nhận", value: logistics.returnReceivedAt },
    { label: "Đã nhập lại kho", value: logistics.restockedAt },
    { label: "Hoàn tất", value: logistics.completedAt },
  ].filter((step) => step.value);

  if (steps.length === 0 && !anyAction && !logistics.selfShipTrackingCode) return null;
  const done = (ok: boolean) => ok && setForm(null);

  return (
    <Card>
      <CardHeader>
        <CardTitle>Hàng trả</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4 text-sm">
        {steps.length > 0 ? (
          <dl className="grid gap-2 sm:grid-cols-2">
            {steps.map((step) => (
              <div key={step.label} className="flex justify-between gap-4">
                <dt className="text-muted-foreground">{step.label}</dt>
                <dd>{formatDateTime(step.value)}</dd>
              </div>
            ))}
          </dl>
        ) : null}
        {logistics.selfShipTrackingCode ? (
          <p>
            Khách tự gửi: {logistics.selfShipCarrier} · mã{" "}
            <span className="font-mono">{logistics.selfShipTrackingCode}</span>
          </p>
        ) : null}
        {logistics.receivingWarehouseId ? (
          <p>Kho nhận hàng trả: {warehouseLabel(warehouses.data, logistics.receivingWarehouseId)}</p>
        ) : null}

        <div className="flex flex-wrap gap-2">
          {actions.prepareReturnShipment ? (
            <Button
              disabled={pending}
              onClick={() =>
                run({ kind: "returnShipment" }, "Đã tạo vận đơn trả hàng. Lấy giá và mua nhãn ở mục Vận đơn.")
              }
            >
              Tạo vận đơn trả hàng
            </Button>
          ) : null}
          {actions.receive ? <Button onClick={() => setForm("receive")}>Đã nhận hàng trả</Button> : null}
          {actions.inspect ? (
            <>
              <Button onClick={() => setForm("pass")}>Kiểm hàng đạt</Button>
              <Button variant="outline" onClick={() => setForm("fail")}>
                Kiểm hàng không đạt
              </Button>
            </>
          ) : null}
          {actions.handover ? (
            <>
              <Button variant="outline" onClick={() => setForm("handover")}>
                Ghi nhận đã bàn giao
              </Button>
              <Button variant="outline" onClick={() => setForm("extend")}>
                Gia hạn bàn giao
              </Button>
            </>
          ) : null}
          {actions.closeNotReturned ? (
            <Button variant="ghost" onClick={() => setForm("close")}>
              Đóng — không nhận được hàng
            </Button>
          ) : null}
        </div>

        {form === "receive" ? (
          <NoteForm
            title="Xác nhận kho đã nhận hàng trả"
            submit="Xác nhận đã nhận"
            minLength={0}
            customerVisible
            pending={pending}
            onCancel={() => setForm(null)}
            onSubmit={async (note) =>
              done(await run({ kind: "receive", note: note || null }, "Đã ghi nhận kho nhận hàng."))
            }
          />
        ) : null}
        {form === "pass" ? (
          <NoteForm
            title="Kiểm hàng đạt (trả hàng → tạo khoản hoàn; đổi hàng → xử lý chênh lệch, gửi hàng đổi)"
            submit="Ghi kiểm hàng đạt"
            minLength={0}
            customerVisible
            pending={pending}
            onCancel={() => setForm(null)}
            onSubmit={async (note) =>
              done(await run({ kind: "inspectApprove", note: note || null }, "Đã ghi kiểm hàng đạt."))
            }
          />
        ) : null}
        {form === "fail" ? (
          <InspectionFailForm pending={pending} onCancel={() => setForm(null)} run={run} onDone={() => setForm(null)} />
        ) : null}
        {form === "handover" ? (
          <HandoverForm pending={pending} onCancel={() => setForm(null)} run={run} onDone={() => setForm(null)} />
        ) : null}
        {form === "extend" ? (
          <ExtendForm pending={pending} onCancel={() => setForm(null)} run={run} onDone={() => setForm(null)} />
        ) : null}
        {form === "close" ? (
          <NoteForm
            title="Đóng yêu cầu vì không nhận được hàng. Nếu đã mua nhãn trả hàng, hủy nhãn trước để hoàn phần khách trả trước."
            submit="Đóng yêu cầu"
            danger
            minLength={NOTE_MIN}
            customerVisible
            pending={pending}
            onCancel={() => setForm(null)}
            onSubmit={async (note) => done(await run({ kind: "closeNotReturned", note }, "Đã đóng yêu cầu."))}
          />
        ) : null}
      </CardContent>
    </Card>
  );
}

function NoteForm({
  title,
  submit,
  minLength,
  customerVisible,
  danger,
  pending,
  onSubmit,
  onCancel,
}: {
  title: string;
  submit: string;
  minLength: number;
  // Ghi chú hiện cho khách (ghi chú xử lý / kiểm hàng): ghi rõ trên nhãn để kho không viết ghi chú nội bộ vào đây
  customerVisible?: boolean;
  danger?: boolean;
  pending: boolean;
  onSubmit: (note: string) => Promise<unknown>;
  onCancel: () => void;
}) {
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        const text = note.trim();
        if (text.length < minLength) return setError(`Ghi chú cần ít nhất ${minLength} ký tự.`);
        setError(null);
        await onSubmit(text);
      }}
    >
      <p className="font-medium">{title}</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor="after-sale-note">
          {noteLabel({ customerVisible: customerVisible ?? false, optional: minLength === 0 })}
        </Label>
        <Textarea id="after-sale-note" maxLength={NOTE_MAX} value={note} onChange={(e) => setNote(e.target.value)} />
      </div>
      <FormButtons submit={submit} danger={danger} pending={pending} onCancel={onCancel} />
    </form>
  );
}

function InspectionFailForm({
  pending,
  run,
  onCancel,
  onDone,
}: {
  pending: boolean;
  run: AfterSaleRun;
  onCancel: () => void;
  onDone: () => void;
}) {
  const [reason, setReason] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        if (!reason) return setError("Hãy chọn lý do không đạt (khách sẽ thấy).");
        setError(null);
        const ok = await run(
          { kind: "inspectReject", reason: Number(reason), note: note.trim() || null },
          "Đã ghi kiểm hàng không đạt. Hệ thống báo phí gửi trả lại hàng cho khách.",
        );
        if (ok) onDone();
      }}
    >
      <p className="font-medium">Kiểm hàng không đạt (hàng gửi trả lại khách sau khi khách trả phí gửi)</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor="inspection-reason">Lý do</Label>
        <Select id="inspection-reason" value={reason} onChange={(e) => setReason(e.target.value)}>
          <option value="">— Chọn lý do —</option>
          {INSPECTION_REJECT_REASONS.map((item) => (
            <option key={item.value} value={item.value}>
              {item.label}
            </option>
          ))}
        </Select>
      </div>
      <div className="space-y-1.5">
        <Label htmlFor="inspection-note">Ghi chú (khách thấy)</Label>
        <Textarea id="inspection-note" maxLength={NOTE_MAX} value={note} onChange={(e) => setNote(e.target.value)} />
      </div>
      <FormButtons submit="Ghi không đạt" danger pending={pending} onCancel={onCancel} />
    </form>
  );
}

function HandoverForm({
  pending,
  run,
  onCancel,
  onDone,
}: {
  pending: boolean;
  run: AfterSaleRun;
  onCancel: () => void;
  onDone: () => void;
}) {
  const [at, setAt] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        const text = note.trim();
        if (!at) return setError("Hãy chọn thời điểm khách bàn giao.");
        if (text.length < NOTE_MIN) return setError(`Ghi chú cần ít nhất ${NOTE_MIN} ký tự (căn cứ ghi nhận).`);
        setError(null);
        // Giờ trình duyệt → UTC
        const ok = await run(
          { kind: "confirmHandover", handedOverAt: new Date(at).toISOString(), note: text },
          "Đã ghi nhận khách bàn giao hàng trả.",
        );
        if (ok) onDone();
      }}
    >
      <p className="font-medium">Ghi nhận khách đã bàn giao hàng trả (khi hãng không báo về)</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor="handover-at">Thời điểm bàn giao</Label>
        <Input id="handover-at" type="datetime-local" value={at} onChange={(e) => setAt(e.target.value)} />
      </div>
      <div className="space-y-1.5">
        <Label htmlFor="handover-note">Ghi chú (căn cứ)</Label>
        <Textarea id="handover-note" maxLength={NOTE_MAX} value={note} onChange={(e) => setNote(e.target.value)} />
      </div>
      <FormButtons submit="Ghi nhận" pending={pending} onCancel={onCancel} />
    </form>
  );
}

function ExtendForm({
  pending,
  run,
  onCancel,
  onDone,
}: {
  pending: boolean;
  run: AfterSaleRun;
  onCancel: () => void;
  onDone: () => void;
}) {
  const [days, setDays] = useState("3");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        const extra = Number(days);
        const text = note.trim();
        if (!Number.isInteger(extra) || extra < 1 || extra > HANDOVER_EXTRA_DAYS_MAX)
          return setError(`Số ngày từ 1 đến ${HANDOVER_EXTRA_DAYS_MAX}.`);
        if (text.length < NOTE_MIN) return setError(`Ghi chú cần ít nhất ${NOTE_MIN} ký tự.`);
        setError(null);
        const ok = await run(
          { kind: "extendHandover", extraDays: extra, note: text },
          `Đã gia hạn bàn giao ${extra} ngày.`,
        );
        if (ok) onDone();
      }}
    >
      <p className="font-medium">Gia hạn bàn giao hàng trả</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor="extend-days">Thêm số ngày</Label>
        <Input
          id="extend-days"
          type="number"
          min={1}
          max={HANDOVER_EXTRA_DAYS_MAX}
          className="w-32"
          value={days}
          onChange={(e) => setDays(e.target.value)}
        />
      </div>
      <div className="space-y-1.5">
        <Label htmlFor="extend-note">Lý do gia hạn</Label>
        <Textarea id="extend-note" maxLength={NOTE_MAX} value={note} onChange={(e) => setNote(e.target.value)} />
      </div>
      <FormButtons submit="Gia hạn" pending={pending} onCancel={onCancel} />
    </form>
  );
}

function FormButtons({
  submit,
  danger,
  pending,
  onCancel,
}: {
  submit: string;
  danger?: boolean;
  pending: boolean;
  onCancel: () => void;
}) {
  return (
    <div className="flex gap-2">
      <Button type="submit" variant={danger ? "danger" : "primary"} loading={pending}>
        {submit}
      </Button>
      <Button type="button" variant="ghost" onClick={onCancel}>
        Thôi
      </Button>
    </div>
  );
}

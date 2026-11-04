"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney } from "@/lib/format";
import type { AfterSaleRun } from "./admin-after-sale-detail";
import { ADDON_REFUND_REASON_MAX } from "./after-sale-admin-rules";
import { REASON_PURPOSE, useAddOnRefundOptions, useReasonTemplates } from "./after-sales-admin-api";

// Hoàn phí dịch vụ kèm theo (add-on) của dòng đổi / trả: không tự động — Admin chọn từng add-on, số tiền (trống = tối đa),
// lý do bắt buộc (mẫu và / hoặc tự nhập). Kết quả là khoản hoàn chờ duyệt ở mục Hoàn tiền.
export function AddOnRefundSection({
  afterSaleId,
  currency,
  pending,
  run,
}: {
  afterSaleId: number;
  currency: string;
  pending: boolean;
  run: AfterSaleRun;
}) {
  const options = useAddOnRefundOptions(afterSaleId);
  const reasons = useReasonTemplates(REASON_PURPOSE.AddOnRefund);
  const [picked, setPicked] = useState<Record<number, string>>({});
  const [templateId, setTemplateId] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  if (options.isPending) return <Skeleton className="h-24" />;
  if (options.isError) return <Alert tone="danger" title={errorMessage(options.error)} />;
  if (options.data.length === 0) return null;

  const toggle = (id: number, on: boolean) =>
    setPicked((current) => {
      const next = { ...current };
      if (on) next[id] = "";
      else delete next[id];
      return next;
    });

  return (
    <Card>
      <CardHeader>
        <CardTitle>Hoàn phí dịch vụ kèm theo</CardTitle>
      </CardHeader>
      <CardContent>
        <form
          className="space-y-4 text-sm"
          onSubmit={async (event) => {
            event.preventDefault();
            const ids = Object.keys(picked).map(Number);
            const text = reason.trim();
            if (ids.length === 0) return setError("Chọn ít nhất một dịch vụ để hoàn.");
            if (!templateId && !text) return setError("Hãy chọn hoặc nhập lý do hoàn.");
            const items = ids.map((id) => ({ orderItemAddOnId: id, amount: picked[id] ? Number(picked[id]) : null }));
            if (items.some((item) => item.amount !== null && !(item.amount > 0)))
              return setError("Số tiền hoàn phải lớn hơn 0 (để trống = hoàn tối đa).");
            setError(null);
            const ok = await run(
              { kind: "addOnRefunds", items, reasonTemplateId: templateId ? Number(templateId) : null, reason: text || null },
              "Đã tạo khoản hoàn phí dịch vụ (chờ duyệt ở mục Hoàn tiền).",
            );
            if (ok) setPicked({});
          }}
        >
          {error ? <Alert tone="danger" title={error} /> : null}
          <ul className="space-y-2">
            {options.data.map((option) => {
              const on = option.orderItemAddOnId in picked;
              const allowed = option.notAllowedReason === null && option.maxRefundable > 0;
              return (
                <li key={option.orderItemAddOnId} className="space-y-2 rounded-xl border border-border p-3">
                  <label className="flex items-start gap-2">
                    <input
                      type="checkbox"
                      className="mt-1"
                      disabled={!allowed}
                      checked={on}
                      onChange={(e) => toggle(option.orderItemAddOnId, e.target.checked)}
                    />
                    <span>
                      <span className="font-medium">{option.name}</span>
                      {option.choiceLabel ? ` · ${option.choiceLabel}` : ""}
                      {option.text ? ` · “${option.text}”` : ""}
                      <span className="block text-muted-foreground">
                        Đã trả {formatMoney(option.paidAmount, currency)} · đã hoàn {formatMoney(option.refundedAmount, currency)} ·
                        tối đa {formatMoney(option.maxRefundable, currency)}
                      </span>
                      {option.notAllowedReason ? <span className="block text-danger">{option.notAllowedReason}</span> : null}
                    </span>
                  </label>
                  {on ? (
                    <div className="flex items-center gap-2 pl-6">
                      <Label htmlFor={`addon-amount-${option.orderItemAddOnId}`}>Số tiền</Label>
                      <Input
                        id={`addon-amount-${option.orderItemAddOnId}`}
                        type="number"
                        min={1}
                        max={option.maxRefundable}
                        placeholder={`Tối đa ${option.maxRefundable}`}
                        className="w-44"
                        value={picked[option.orderItemAddOnId]}
                        onChange={(e) => setPicked((c) => ({ ...c, [option.orderItemAddOnId]: e.target.value }))}
                      />
                    </div>
                  ) : null}
                </li>
              );
            })}
          </ul>
          {reasons.data && reasons.data.length > 0 ? (
            <div className="space-y-1.5">
              <Label htmlFor="addon-refund-template">Mẫu lý do</Label>
              <Select id="addon-refund-template" value={templateId} onChange={(e) => setTemplateId(e.target.value)}>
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
            <Label htmlFor="addon-refund-reason">Lý do</Label>
            <Textarea id="addon-refund-reason" maxLength={ADDON_REFUND_REASON_MAX} value={reason} onChange={(e) => setReason(e.target.value)} />
          </div>
          <Button type="submit" loading={pending}>
            Tạo khoản hoàn
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}

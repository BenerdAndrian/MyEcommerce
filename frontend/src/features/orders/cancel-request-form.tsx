"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Label, Select, Textarea } from "@/components/ui/input";
import { CANCEL_REASONS, OTHER_CANCEL_REASON } from "./order-status";

// Form gửi yêu cầu hủy: chọn lý do; lý do "Khác" bắt buộc ghi nội dung (backend kiểm lại, tối đa 500 ký tự)
export function CancelRequestForm({
  busy,
  onSubmit,
  onCancel,
}: {
  busy: boolean;
  onSubmit: (input: { reason: number; content?: string }) => void;
  onCancel: () => void;
}) {
  const [reason, setReason] = useState<number>(CANCEL_REASONS[0].value);
  const [content, setContent] = useState("");
  const needsContent = reason === OTHER_CANCEL_REASON;
  const invalid = needsContent && content.trim().length === 0;

  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-5"
      onSubmit={(event) => {
        event.preventDefault();
        if (!invalid) onSubmit({ reason, content: content.trim() || undefined });
      }}
    >
      <div className="space-y-1.5">
        <Label htmlFor="cancel-reason">Lý do hủy</Label>
        <Select id="cancel-reason" value={reason} onChange={(event) => setReason(Number(event.target.value))}>
          {CANCEL_REASONS.map((item) => (
            <option key={item.value} value={item.value}>
              {item.label}
            </option>
          ))}
        </Select>
      </div>
      <div className="space-y-1.5">
        <Label htmlFor="cancel-content">Ghi chú {needsContent ? "(bắt buộc)" : "(không bắt buộc)"}</Label>
        <Textarea
          id="cancel-content"
          maxLength={500}
          value={content}
          onChange={(event) => setContent(event.target.value)}
          aria-invalid={invalid || undefined}
        />
      </div>
      <div className="flex gap-2">
        <Button type="submit" variant="danger" loading={busy} disabled={invalid}>
          Gửi yêu cầu hủy
        </Button>
        <Button type="button" variant="ghost" onClick={onCancel}>
          Đóng
        </Button>
      </div>
    </form>
  );
}

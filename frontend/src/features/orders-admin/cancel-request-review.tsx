"use client";

import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Label, Select, Textarea } from "@/components/ui/input";
import { CANCEL_REASONS, CANCEL_REQUEST_STATUS } from "@/features/orders/order-status";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import {
  useCancelRejectReasons,
  useCancelRequestAction,
  useCancelRequests,
  type AdminCancelRequest,
  type VoidResult,
} from "./admin-orders-api";

// CancellationRequestStates của backend
const PENDING = 0;
const NEEDS_RESOLUTION = 3;
const REASON_MAX = 500;

const TABS = [
  {
    key: "open",
    label: "Cần xử lý",
    match: (r: AdminCancelRequest) => [PENDING, NEEDS_RESOLUTION].includes(r.cancellationRequestState),
  },
  { key: "all", label: "Tất cả", match: () => true },
] as const;

// Yêu cầu hủy đơn của khách (Admin). Yêu cầu tự hủy được khi kho chưa mua vận đơn; còn lại chờ ở đây:
// đã có vận đơn → "Hủy vận đơn" (gọi hãng) trước, rồi Duyệt (hủy đơn + hoàn tiền) hoặc Từ chối (bắt buộc lý do, khách thấy).
export function CancelRequestReview() {
  const requests = useCancelRequests();
  const [tab, setTab] = useState<(typeof TABS)[number]["key"]>("open");

  if (requests.isPending) return <Skeleton className="h-64" />;
  if (requests.isError) return <Alert tone="danger" title={errorMessage(requests.error)} />;

  const current = TABS.find((item) => item.key === tab) ?? TABS[0];
  const rows = requests.data.filter(current.match);
  return (
    <div className="space-y-4">
      <div className="flex gap-2" role="tablist" aria-label="Lọc yêu cầu hủy">
        {TABS.map((item) => (
          <button
            key={item.key}
            type="button"
            role="tab"
            aria-selected={tab === item.key}
            onClick={() => setTab(item.key)}
            className={cn(
              "rounded-full px-4 py-2 text-sm font-medium",
              tab === item.key ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary",
            )}
          >
            {item.label} <span className="opacity-60">({requests.data.filter(item.match).length})</span>
          </button>
        ))}
      </div>
      {rows.length === 0 ? <p className="text-sm text-muted-foreground">Không có yêu cầu nào.</p> : null}
      <ul className="space-y-3">
        {rows.map((request) => (
          <li key={request.cancellationRequestId}>
            <RequestCard request={request} />
          </li>
        ))}
      </ul>
    </div>
  );
}

function RequestCard({ request }: { request: AdminCancelRequest }) {
  const action = useCancelRequestAction();
  const reasons = useCancelRejectReasons();
  const [declining, setDeclining] = useState(false);
  const [templateId, setTemplateId] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [voidResult, setVoidResult] = useState<VoidResult | null>(null);
  const open = request.cancellationRequestState === PENDING || request.cancellationRequestState === NEEDS_RESOLUTION;
  const reasonLabel = CANCEL_REASONS.find((item) => item.value === request.reason)?.label ?? `Lý do ${request.reason}`;

  const run = async (input: Parameters<typeof action.mutateAsync>[0]) => {
    setError(null);
    try {
      const result = await action.mutateAsync(input);
      if (result) setVoidResult(result);
      return true;
    } catch (e) {
      setError(errorMessage(e));
      return false;
    }
  };

  return (
    <Card>
      <CardContent className="space-y-3 pt-5">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <p className="font-medium">
              Yêu cầu #{request.cancellationRequestId} ·{" "}
              <Link href={`/admin/orders/${request.orderId}`} className="underline">
                Đơn #{request.orderId}
              </Link>
            </p>
            <p className="text-xs text-muted-foreground">Gửi lúc {formatDateTime(request.requestedAt)}</p>
          </div>
          <StatusBadge value={request.cancellationRequestState} map={CANCEL_REQUEST_STATUS} />
        </div>
        <p className="text-sm">
          <span className="font-medium">{reasonLabel}</span>
          {request.content ? ` — ${request.content}` : ""}
        </p>
        {request.rejectReason ? <p className="text-sm text-danger">Đã từ chối: {request.rejectReason}</p> : null}
        {error ? <Alert tone="danger" title={error} /> : null}
        {voidResult ? (
          <Alert
            tone={voidResult.success ? "success" : "warning"}
            title={voidResult.success ? "Đã hủy vận đơn." : "Chưa hủy hết vận đơn."}
          >
            {voidResult.results
              .filter((item) => !item.success)
              .map((item) => `Kiện ${item.shipmentId}: ${item.errorMessage ?? "hãng từ chối"}`)
              .join("; ")}
          </Alert>
        ) : null}

        {open && !declining ? (
          <div className="flex flex-wrap gap-2">
            <ConfirmButton
              size="md"
              confirmLabel="Duyệt hủy đơn"
              loading={action.isPending}
              onConfirm={async () => void (await run({ kind: "approve", requestId: request.cancellationRequestId }))}
            >
              Duyệt
            </ConfirmButton>
            <ConfirmButton
              size="md"
              confirmLabel="Gọi hãng hủy vận đơn"
              loading={action.isPending}
              onConfirm={async () =>
                void (await run({ kind: "voidShipping", requestId: request.cancellationRequestId }))
              }
            >
              Hủy vận đơn
            </ConfirmButton>
            <Button variant="outline" onClick={() => setDeclining(true)}>
              Từ chối
            </Button>
          </div>
        ) : null}

        {open && declining ? (
          <form
            className="space-y-3 rounded-xl bg-muted/50 p-3"
            onSubmit={async (event) => {
              event.preventDefault();
              const text = reason.trim();
              if (!templateId && !text) return setError("Hãy chọn hoặc nhập lý do từ chối (khách sẽ thấy).");
              const ok = await run({
                kind: "decline",
                requestId: request.cancellationRequestId,
                reasonTemplateId: templateId ? Number(templateId) : null,
                reason: text || null,
              });
              if (ok) setDeclining(false);
            }}
          >
            {reasons.data && reasons.data.length > 0 ? (
              <div className="space-y-1.5">
                <Label htmlFor={`decline-template-${request.cancellationRequestId}`}>Mẫu lý do</Label>
                <Select
                  id={`decline-template-${request.cancellationRequestId}`}
                  value={templateId}
                  onChange={(event) => setTemplateId(event.target.value)}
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
              <Label htmlFor={`decline-reason-${request.cancellationRequestId}`}>Lý do (khách sẽ thấy)</Label>
              <Textarea
                id={`decline-reason-${request.cancellationRequestId}`}
                maxLength={REASON_MAX}
                value={reason}
                onChange={(event) => setReason(event.target.value)}
              />
            </div>
            <div className="flex gap-2">
              <Button type="submit" variant="danger" loading={action.isPending}>
                Từ chối yêu cầu
              </Button>
              <Button type="button" variant="ghost" onClick={() => setDeclining(false)}>
                Thôi
              </Button>
            </div>
          </form>
        ) : null}
      </CardContent>
    </Card>
  );
}

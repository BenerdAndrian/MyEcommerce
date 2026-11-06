"use client";

import Link from "next/link";
import { useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  COD_STATES,
  codConfirmBlocker,
  useCodCustomer,
  useCodParcels,
  useConfirmCod,
  useReopenCod,
  type CodParcel,
  type CodState,
} from "./cod-api";

// Màn "Thu hộ (COD)": theo dõi tiền hãng chuyển về theo từng kiện + mở lại COD cho khách bị tắt vì không nhận hàng.
export function CodParcels() {
  const [state, setState] = useState<CodState>(0);
  const parcels = useCodParcels(state);

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap gap-2" role="tablist">
        {COD_STATES.map((s) => (
          <button
            key={s.value}
            role="tab"
            aria-selected={state === s.value}
            onClick={() => setState(s.value)}
            className={cn("rounded-full px-4 py-2 text-sm font-medium", state === s.value ? "bg-ink text-ink-foreground" : "bg-muted")}
          >
            {s.label}
          </button>
        ))}
      </div>

      {parcels.isPending ? (
        <Skeleton className="h-32" />
      ) : parcels.isError ? (
        <Alert tone="danger" title={errorMessage(parcels.error)} />
      ) : !parcels.data?.length ? (
        <EmptyState title="Không có kiện nào ở đây" />
      ) : (
        <ul className="space-y-3">
          {parcels.data.map((p) => (
            <li key={p.parcelId}>
              <CodParcelCard parcel={p} canConfirm={state !== 2} />
            </li>
          ))}
        </ul>
      )}

      <CodCustomerBox />
    </div>
  );
}

function CodParcelCard({ parcel, canConfirm }: { parcel: CodParcel; canConfirm: boolean }) {
  const [open, setOpen] = useState(false);
  return (
    <Card>
      <CardContent className="space-y-2 p-4 text-sm">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div className="space-y-1">
            <p className="font-semibold">
              <Link href={`/admin/orders/${parcel.orderId}`} className="hover:underline">
                Đơn #{parcel.orderId}
              </Link>{" "}
              · {parcel.providerCode ?? "—"} <span className="font-mono">{parcel.trackingNumber ?? ""}</span>
            </p>
            <p>
              Cần thu <strong>{formatMoney(parcel.codAmount)}</strong>
              {parcel.transferredAmount != null ? ` · đã nhận ${formatMoney(parcel.transferredAmount)}` : ""}
            </p>
            <p className="text-xs text-muted-foreground">
              {parcel.collectedAt ? `Hãng đã thu ${formatDateTime(parcel.collectedAt)}` : "Hãng chưa báo đã thu"}
              {parcel.transferredAt ? ` · tiền về ${formatDateTime(parcel.transferredAt)}` : ""}
            </p>
          </div>
          {parcel.reviewReason ? <Badge tone="warning">Cần kiểm tra</Badge> : null}
        </div>
        {parcel.reviewReason ? <Alert tone="warning" title={parcel.reviewReason} /> : null}
        {canConfirm ? (
          open ? (
            <ConfirmForm parcel={parcel} onDone={() => setOpen(false)} />
          ) : (
            <Button variant="outline" size="sm" onClick={() => setOpen(true)}>
              Xác nhận tay đã nhận tiền
            </Button>
          )
        ) : null}
      </CardContent>
    </Card>
  );
}

function ConfirmForm({ parcel, onDone }: { parcel: CodParcel; onDone: () => void }) {
  const confirm = useConfirmCod();
  const [input, setInput] = useState({ amount: String(parcel.codAmount), reference: "", reason: "" });
  const [error, setError] = useState<string | null>(null);
  const id = `cod-${parcel.parcelId}`;
  return (
    <form
      className="space-y-2 rounded-lg bg-muted/50 p-3"
      onSubmit={async (e) => {
        e.preventDefault();
        const blocker = codConfirmBlocker(input);
        setError(blocker);
        if (blocker) return;
        try {
          await confirm.mutateAsync({ parcelId: parcel.parcelId, input });
          onDone();
        } catch (err) {
          setError(errorMessage(err));
        }
      }}
    >
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="grid gap-2 sm:grid-cols-2">
        <div className="space-y-1">
          <Label htmlFor={`${id}-amount`}>Số tiền thực nhận</Label>
          <Input id={`${id}-amount`} type="number" min={1} value={input.amount} onChange={(e) => setInput({ ...input, amount: e.target.value })} />
        </div>
        <div className="space-y-1">
          <Label htmlFor={`${id}-ref`}>Mã phiên chuyển tiền / chứng từ</Label>
          <Input id={`${id}-ref`} value={input.reference} onChange={(e) => setInput({ ...input, reference: e.target.value })} />
        </div>
      </div>
      <div className="space-y-1">
        <Label htmlFor={`${id}-reason`}>Lý do</Label>
        <Textarea id={`${id}-reason`} maxLength={500} value={input.reason} onChange={(e) => setInput({ ...input, reason: e.target.value })} />
      </div>
      <div className="flex gap-2">
        <Button type="submit" size="sm" loading={confirm.isPending}>
          Xác nhận
        </Button>
        <Button type="button" variant="ghost" size="sm" onClick={onDone}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

// Tra khách theo mã tài khoản: số lần không nhận hàng đang tính; bị tắt COD thì mở lại (lý do bắt buộc)
function CodCustomerBox() {
  const [idText, setIdText] = useState("");
  const [userId, setUserId] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const status = useCodCustomer(userId);
  const reopen = useReopenCod();

  return (
    <Card>
      <CardContent className="space-y-3 p-4 text-sm">
        <p className="font-semibold">COD của khách</p>
        <form
          className="flex flex-wrap gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            const id = Number(idText);
            setUserId(Number.isInteger(id) && id > 0 ? id : null);
          }}
        >
          <Input aria-label="Mã tài khoản khách" placeholder="Mã tài khoản khách" inputMode="numeric" className="w-56" value={idText} onChange={(e) => setIdText(e.target.value)} />
          <Button type="submit" size="sm" variant="outline">
            Xem
          </Button>
        </form>
        {status.isError ? <Alert tone="danger" title={errorMessage(status.error)} /> : null}
        {status.data ? (
          <div className="space-y-2">
            <p>
              Không nhận hàng {status.data.refusals} lần (giới hạn {status.data.refusalLimit || "không chặn"}) ·{" "}
              {status.data.blocked ? <Badge tone="warning">Đang tắt COD</Badge> : <Badge tone="success">Được dùng COD</Badge>}
            </p>
            {status.data.blocked ? (
              <form
                className="space-y-2"
                onSubmit={async (e) => {
                  e.preventDefault();
                  setError(null);
                  if (reason.trim().length < 5) return setError("Nhập lý do mở lại (ít nhất 5 ký tự).");
                  try {
                    await reopen.mutateAsync({ userId: status.data.userId, reason });
                    setReason("");
                  } catch (err) {
                    setError(errorMessage(err));
                  }
                }}
              >
                {error ? <Alert tone="danger" title={error} /> : null}
                <Textarea aria-label="Lý do mở lại COD" maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
                <Button type="submit" size="sm" loading={reopen.isPending}>
                  Mở lại COD
                </Button>
              </form>
            ) : null}
          </div>
        ) : null}
      </CardContent>
    </Card>
  );
}

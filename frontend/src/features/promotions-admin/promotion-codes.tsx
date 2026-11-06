"use client";

import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { claimSummary, codeDates, codeFormErrors, type CodeForm } from "./code-rules";
import { toLocalInput } from "./promotion-rules";
import {
  useCouponMutations,
  usePromotionCoupons,
  usePromotionVouchers,
  useVoucherHolders,
  useVoucherMutations,
  type Coupon,
  type Voucher,
} from "./promotions-api";

// Mã của một khuyến mãi "khách nhập mã":
// - Voucher: cấp cho từng tài khoản (ví voucher của khách), mỗi người dùng một lần.
// - Coupon: mã công khai, ai có mã cũng nhập được, giới hạn tổng lượt.
// promotionEnd: ngày kết thúc của khuyến mãi (datetime-local), null = không giới hạn
export function PromotionCodes({ promotionId, promotionEnd }: { promotionId: number; promotionEnd: string | null }) {
  const vouchers = usePromotionVouchers(promotionId);
  const coupons = usePromotionCoupons(promotionId);
  return (
    <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
      <Card>
        <CardHeader>
          <CardTitle>Voucher (cấp cho từng khách)</CardTitle>
          <CardDescription>Khách thấy trong Ví voucher; mỗi tài khoản dùng một lần.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {vouchers.isPending ? <Skeleton className="h-16" /> : null}
          {vouchers.isError ? <Alert tone="danger" title={errorMessage(vouchers.error)} /> : null}
          {(vouchers.data ?? []).map((v) => (
            <VoucherRow key={v.promotionVoucherId} voucher={v} />
          ))}
          <CodeCreateForm kind="voucher" promotionId={promotionId} promotionEnd={promotionEnd} />
        </CardContent>
      </Card>
      <Card>
        <CardHeader>
          <CardTitle>Coupon (mã công khai)</CardTitle>
          <CardDescription>Ai có mã cũng nhập được ở giỏ hàng; giới hạn tổng lượt dùng.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {coupons.isPending ? <Skeleton className="h-16" /> : null}
          {coupons.isError ? <Alert tone="danger" title={errorMessage(coupons.error)} /> : null}
          {(coupons.data ?? []).map((c) => (
            <CouponRow key={c.promotionCouponId} coupon={c} />
          ))}
          <CodeCreateForm kind="coupon" promotionId={promotionId} promotionEnd={promotionEnd} />
        </CardContent>
      </Card>
    </div>
  );
}

function VoucherRow({ voucher }: { voucher: Voucher }) {
  const { remove, assign, unassign, update } = useVoucherMutations();
  // Bật / tắt cho khách tự lưu, giữ nguyên các trường khác (PATCH cần đủ trường)
  const toggleClaim = () =>
    update.mutateAsync({
      id: voucher.promotionVoucherId,
      body: {
        voucherName: voucher.voucherName,
        voucherCode: voucher.voucherCode,
        description: voucher.description,
        startedAt: voucher.startedAt,
        endedAt: voucher.endedAt,
        validTimeDays: voucher.validTimeDays,
        isActive: voucher.isActive,
        isClaimable: !voucher.isClaimable,
        claimLimit: voucher.claimLimit,
      },
    });
  const [open, setOpen] = useState(false);
  const holders = useVoucherHolders(voucher.promotionVoucherId, open);
  const [userId, setUserId] = useState("");
  const [error, setError] = useState<string | null>(null);

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-medium">
            {voucher.voucherName} · <span className="font-mono">{voucher.voucherCode}</span>
          </p>
          <p className="text-xs text-muted-foreground">
            Đã cấp {voucher.assignedCount} · đã dùng {voucher.usedCount} · {formatDateTime(voucher.startedAt)} →{" "}
            {voucher.endedAt ? formatDateTime(voucher.endedAt) : "không hạn"}
          </p>
          <p className="text-xs">{claimSummary(voucher)}</p>
        </div>
        <Badge tone={voucher.isActive ? "success" : "neutral"}>{voucher.isActive ? "Đang bật" : "Đã tắt"}</Badge>
      </div>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" size="sm" loading={update.isPending} onClick={() => run(toggleClaim)}>
          {voucher.isClaimable ? "Tắt khách tự lưu" : "Cho khách tự lưu"}
        </Button>
        <Button variant="outline" size="sm" onClick={() => setOpen((v) => !v)}>
          {open ? "Ẩn người được cấp" : "Người được cấp"}
        </Button>
        <ConfirmButton
          confirmLabel="Xóa voucher"
          loading={remove.isPending}
          onConfirm={() => run(() => remove.mutateAsync(voucher.promotionVoucherId))}
        >
          Xóa
        </ConfirmButton>
      </div>
      {open ? (
        <div className="space-y-2 rounded-lg bg-muted/50 p-2">
          <form
            className="flex flex-wrap gap-2"
            onSubmit={(e) => {
              e.preventDefault();
              const id = Number(userId);
              if (!Number.isInteger(id) || id <= 0) return setError("Nhập mã tài khoản (số) của khách.");
              void run(async () => {
                await assign.mutateAsync({ userId: id, voucherId: voucher.promotionVoucherId });
                setUserId("");
              });
            }}
          >
            <Input
              aria-label="Mã tài khoản khách"
              placeholder="Mã tài khoản khách (xem ở Người dùng)"
              inputMode="numeric"
              className="w-64"
              value={userId}
              onChange={(e) => setUserId(e.target.value)}
            />
            <Button type="submit" size="sm" loading={assign.isPending}>
              Cấp voucher
            </Button>
          </form>
          {holders.isPending ? <Skeleton className="h-10" /> : null}
          <ul className="space-y-1">
            {(holders.data ?? []).map((h) => (
              <li key={h.userVoucherId} className="flex flex-wrap items-center justify-between gap-2">
                <span>
                  {h.username} (#{h.userId}) · cấp {formatDateTime(h.issuedAt)}
                  {h.isUsed ? ` · đã dùng ${formatDateTime(h.usedAt)}` : ""}
                </span>
                {!h.isUsed ? (
                  <ConfirmButton
                    confirmLabel="Thu hồi"
                    onConfirm={() =>
                      run(() => unassign.mutateAsync({ userId: h.userId, voucherId: voucher.promotionVoucherId }))
                    }
                  >
                    Thu hồi
                  </ConfirmButton>
                ) : null}
              </li>
            ))}
            {holders.data && holders.data.length === 0 ? <li className="text-muted-foreground">Chưa cấp cho ai.</li> : null}
          </ul>
        </div>
      ) : null}
    </div>
  );
}

function CouponRow({ coupon }: { coupon: Coupon }) {
  const { toggle, remove } = useCouponMutations();
  const [error, setError] = useState<string | null>(null);
  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(errorMessage(e));
    }
  };
  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-mono font-medium">{coupon.code}</p>
          <p className="text-xs text-muted-foreground">
            Đã dùng {coupon.usedCount}
            {coupon.usageLimit ? ` / ${coupon.usageLimit}` : ""} · {formatDateTime(coupon.startedAt)} →{" "}
            {coupon.endedAt ? formatDateTime(coupon.endedAt) : "không hạn"}
          </p>
          {coupon.description ? <p className="text-xs">{coupon.description}</p> : null}
        </div>
        <Badge tone={coupon.isActive ? "success" : "neutral"}>{coupon.isActive ? "Đang bật" : "Đã tắt"}</Badge>
      </div>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="flex flex-wrap gap-2">
        <Button
          variant="outline"
          size="sm"
          loading={toggle.isPending}
          onClick={() => run(() => toggle.mutateAsync({ id: coupon.promotionCouponId, active: !coupon.isActive }))}
        >
          {coupon.isActive ? "Tắt" : "Bật"}
        </Button>
        <ConfirmButton confirmLabel="Xóa coupon" onConfirm={() => run(() => remove.mutateAsync(coupon.promotionCouponId))}>
          Xóa
        </ConfirmButton>
      </div>
    </div>
  );
}

const EMPTY: CodeForm = {
  name: "",
  code: "",
  description: "",
  startedAt: "",
  endedAt: "",
  usageLimit: "",
  validDays: "",
  claimable: false,
  claimLimit: "",
};

function CodeCreateForm({
  kind,
  promotionId,
  promotionEnd,
}: {
  kind: "voucher" | "coupon";
  promotionId: number;
  promotionEnd: string | null;
}) {
  const vouchers = useVoucherMutations();
  const coupons = useCouponMutations();
  const [open, setOpen] = useState(false);
  const fresh = (): CodeForm => ({ ...EMPTY, startedAt: toLocalInput(new Date().toISOString()), endedAt: promotionEnd ?? "" });
  const [form, setForm] = useState<CodeForm>(fresh);
  const [errors, setErrors] = useState<string[]>([]);
  const set = (patch: Partial<CodeForm>) => setForm((f) => ({ ...f, ...patch }));
  const pending = vouchers.create.isPending || coupons.create.isPending;

  if (!open) {
    return (
      <Button variant="outline" onClick={() => setOpen(true)}>
        {kind === "voucher" ? "Thêm voucher" : "Thêm coupon"}
      </Button>
    );
  }
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (e) => {
        e.preventDefault();
        const problems = codeFormErrors(kind, form, promotionEnd);
        setErrors(problems);
        if (problems.length > 0) return;
        const { startedAt, endedAt, validTimeDays } = codeDates(kind, form, promotionEnd);
        try {
          if (kind === "voucher") {
            await vouchers.create.mutateAsync({
              promotionId,
              voucherName: form.name.trim(),
              voucherCode: form.code.trim(),
              description: form.description.trim() || null,
              startedAt,
              endedAt,
              validTimeDays,
              isActive: true,
              usageLimit: form.usageLimit ? Number(form.usageLimit) : 0,
              isClaimable: form.claimable,
              claimLimit: form.claimable && form.claimLimit ? Number(form.claimLimit) : 0,
            });
          } else {
            await coupons.create.mutateAsync({
              promotionId,
              code: form.code.trim(),
              usageLimit: form.usageLimit ? Number(form.usageLimit) : null,
              description: form.description.trim() || null,
              startedAt,
              endedAt,
              isActive: true,
            });
          }
          setOpen(false);
          setForm(fresh());
        } catch (error) {
          setErrors([errorMessage(error)]);
        }
      }}
    >
      {errors.length > 0 ? <Alert tone="danger" title={errors.join(" ")} /> : null}
      {kind === "voucher" ? (
        <Labeled id={`${kind}-name`} label="Tên voucher">
          <Input id={`${kind}-name`} maxLength={100} value={form.name} onChange={(e) => set({ name: e.target.value })} />
        </Labeled>
      ) : null}
      <Labeled id={`${kind}-code`} label="Mã">
        <Input
          id={`${kind}-code`}
          maxLength={kind === "voucher" ? 100 : 50}
          value={form.code}
          onChange={(e) => set({ code: e.target.value.toUpperCase() })}
        />
      </Labeled>
      <Labeled id={`${kind}-desc`} label="Mô tả (không bắt buộc)">
        <Textarea id={`${kind}-desc`} maxLength={500} value={form.description} onChange={(e) => set({ description: e.target.value })} />
      </Labeled>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Labeled id={`${kind}-start`} label="Bắt đầu">
          <Input id={`${kind}-start`} type="datetime-local" value={form.startedAt} onChange={(e) => set({ startedAt: e.target.value })} />
        </Labeled>
        {kind === "voucher" && promotionEnd === null ? null : (
          <Labeled id={`${kind}-end`} label={promotionEnd === null ? "Kết thúc (không bắt buộc)" : "Kết thúc (≤ ngày kết thúc khuyến mãi)"}>
            <Input id={`${kind}-end`} type="datetime-local" value={form.endedAt} onChange={(e) => set({ endedAt: e.target.value })} />
          </Labeled>
        )}
        <Labeled id={`${kind}-limit`} label={kind === "voucher" ? "Số voucher tối đa (trống = không giới hạn)" : "Tổng lượt dùng (trống = không giới hạn)"}>
          <Input id={`${kind}-limit`} type="number" min={1} value={form.usageLimit} onChange={(e) => set({ usageLimit: e.target.value })} />
        </Labeled>
        {kind === "voucher" && promotionEnd === null ? (
          <Labeled id={`${kind}-days`} label="Hiệu lực sau khi cấp (ngày)">
            <Input id={`${kind}-days`} type="number" min={1} value={form.validDays} onChange={(e) => set({ validDays: e.target.value })} />
          </Labeled>
        ) : null}
      </div>
      {kind === "voucher" ? (
        <div className="space-y-2 rounded-lg border border-border p-3">
          <label className="flex items-center gap-2 text-sm font-medium">
            <input type="checkbox" checked={form.claimable} onChange={(e) => set({ claimable: e.target.checked })} />
            Cho khách tự lưu ở trang ưu đãi (không cần cấp từng người)
          </label>
          {form.claimable ? (
            <Labeled id={`${kind}-claim`} label="Số lượt lưu tối đa, mỗi khách 1 lần (trống = không giới hạn)">
              <Input id={`${kind}-claim`} type="number" min={1} value={form.claimLimit} onChange={(e) => set({ claimLimit: e.target.value })} />
            </Labeled>
          ) : null}
        </div>
      ) : null}
      <div className="flex gap-2">
        <Button type="submit" loading={pending}>
          Tạo
        </Button>
        <Button type="button" variant="ghost" onClick={() => setOpen(false)}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

function Labeled({ id, label, children }: { id: string; label: string; children: React.ReactNode }) {
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      {children}
    </div>
  );
}

"use client";

import { useQuery } from "@tanstack/react-query";
import { Check, Copy, Ticket } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { ClaimableVouchers } from "./claimable-vouchers";

// Ví voucher của khách (GET /api/vouchers/me): mã, hạn, dùng được không + lý do (VoucherUsabilityRules của backend).
// Dùng: chép mã rồi nhập ở bước thanh toán.
export type MyVoucher = {
  userVoucherId: number;
  voucherId: number;
  voucherCode: string;
  voucherName: string;
  description: string;
  promotionName: string | null;
  startedAt: string | null;
  endedAt: string | null;
  expiredAt: string | null;
  issuedAt: string;
  isUsed: boolean;
  usedAt: string | null;
  isUsable: boolean;
  unusableReason: string | null;
};

export function useMyVouchers() {
  return useQuery({
    queryKey: ["my-vouchers"],
    queryFn: async () => ((await api.GET("/api/vouchers/me")).data ?? []) as unknown as MyVoucher[],
  });
}

// Hạn hiển thị: hạn riêng của khách (nếu có) sớm hơn hạn của voucher
export function voucherDeadline(v: Pick<MyVoucher, "expiredAt" | "endedAt">): string | null {
  const dates = [v.expiredAt, v.endedAt].filter((d): d is string => !!d).sort();
  return dates[0] ?? null;
}

export function VoucherWallet() {
  const vouchers = useMyVouchers();
  const [tab, setTab] = useState<"usable" | "other">("usable");

  const usable = vouchers.data?.filter((v) => v.isUsable) ?? [];
  const other = vouchers.data?.filter((v) => !v.isUsable) ?? [];
  const list = tab === "usable" ? usable : other;

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Ví voucher</h1>
        <p className="text-sm text-muted-foreground">Voucher trong ví được gợi ý ở bước thanh toán; bạn chỉ cần chọn.</p>
      </header>

      <ClaimableVouchers title="Lưu thêm voucher đang phát" />

      <div className="flex gap-2" role="tablist">
        {[
          { key: "usable" as const, label: `Dùng được (${usable.length})` },
          { key: "other" as const, label: `Đã dùng / hết hạn (${other.length})` },
        ].map((t) => (
          <button
            key={t.key}
            role="tab"
            aria-selected={tab === t.key}
            onClick={() => setTab(t.key)}
            className={cn("rounded-full px-4 py-2 text-sm font-medium", tab === t.key ? "bg-ink text-ink-foreground" : "bg-muted")}
          >
            {t.label}
          </button>
        ))}
      </div>

      {vouchers.isPending ? (
        <Skeleton className="h-40" />
      ) : vouchers.isError ? (
        <Alert tone="danger" title={errorMessage(vouchers.error)} />
      ) : list.length === 0 ? (
        <EmptyState
          icon={Ticket}
          title={tab === "usable" ? "Chưa có voucher dùng được" : "Chưa có voucher nào ở đây"}
          action={
            <Button asChild variant="outline">
              <Link href="/products">Mua sắm</Link>
            </Button>
          }
        />
      ) : (
        <ul className="grid gap-3 md:grid-cols-2">
          {list.map((v) => (
            <li key={v.userVoucherId}>
              <VoucherCard voucher={v} />
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function VoucherCard({ voucher }: { voucher: MyVoucher }) {
  const [copied, setCopied] = useState(false);
  const deadline = voucherDeadline(voucher);

  return (
    <article
      className={cn(
        "flex h-full gap-4 rounded-2xl border border-border bg-card p-4",
        !voucher.isUsable && "opacity-70",
      )}
    >
      <span className="flex size-12 shrink-0 items-center justify-center rounded-xl bg-accent text-accent-foreground">
        <Ticket className="size-5" />
      </span>
      <div className="min-w-0 flex-1 space-y-1 text-sm">
        <p className="font-semibold">{voucher.voucherName}</p>
        {voucher.description ? <p className="text-muted-foreground">{voucher.description}</p> : null}
        <p className="font-mono text-xs tracking-wider">{voucher.voucherCode}</p>
        <p className="text-xs text-muted-foreground">
          {voucher.isUsed && voucher.usedAt
            ? `Đã dùng ${formatDateTime(voucher.usedAt)}`
            : deadline
              ? `Hạn ${formatDateTime(deadline)}`
              : "Không giới hạn thời gian"}
        </p>
        {!voucher.isUsable && voucher.unusableReason ? <Badge tone="neutral">{voucher.unusableReason}</Badge> : null}
      </div>
      {voucher.isUsable ? (
        <Button
          variant="outline"
          size="sm"
          className="self-start"
          onClick={async () => {
            try {
              await navigator.clipboard.writeText(voucher.voucherCode);
              setCopied(true);
              setTimeout(() => setCopied(false), 2000);
            } catch {
              // Trình duyệt chặn clipboard: khách vẫn đọc được mã trên thẻ
            }
          }}
        >
          {copied ? <Check /> : <Copy />} {copied ? "Đã chép" : "Chép mã"}
        </Button>
      ) : null}
    </article>
  );
}

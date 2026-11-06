"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Check, Ticket } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { useRequireLogin } from "@/features/auth/login-required";
import { useSession } from "@/features/auth/session-context";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import type { components } from "@/lib/api/schema";
import { formatDateTime, formatNumber } from "@/lib/format";

// Voucher shop đang phát cho khách tự lưu (GET /api/vouchers/claimable): khách bấm "Lưu" → vào ví (POST …/claim),
// mỗi người một lần, hết lượt thì thôi. Voucher đã lưu dùng ở bước thanh toán (chọn từ ví).
export type ClaimableVoucher = components["schemas"]["ClaimableVoucherDto"];

const CLAIMABLE_KEY = ["claimable-vouchers"] as const;

// Dòng phụ của thẻ: còn bao nhiêu lượt / hạn dùng
export function claimableNote(v: Pick<ClaimableVoucher, "remaining" | "endedAt" | "validTimeDays">): string {
  const parts: string[] = [];
  if (v.remaining !== null && v.remaining !== undefined) parts.push(`Còn ${formatNumber(v.remaining)} lượt`);
  if (v.endedAt) parts.push(`HSD ${formatDateTime(v.endedAt)}`);
  else if (v.validTimeDays) parts.push(`Dùng trong ${parseInt(v.validTimeDays, 10)} ngày sau khi lưu`);
  return parts.join(" · ");
}

export function ClaimableVouchers({ title = "Voucher đang phát" }: { title?: string }) {
  const { user } = useSession();
  const requireLogin = useRequireLogin();
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const isCustomer = user !== null && hasRole(user.roles, "Customer");

  const list = useQuery({
    // Khóa theo người xem: cờ "đã lưu" khác nhau giữa khách
    queryKey: [...CLAIMABLE_KEY, user?.id ?? "guest"],
    queryFn: async () => ((await api.GET("/api/vouchers/claimable")).data ?? []) as ClaimableVoucher[],
  });

  const claim = useMutation({
    mutationFn: async (id: number) => {
      const { error } = await api.POST("/api/vouchers/{id}/claim", { params: { path: { id } } });
      if (error) throw error;
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: CLAIMABLE_KEY }),
        queryClient.invalidateQueries({ queryKey: ["my-vouchers"] }),
      ]),
    onError: (e) => setError(errorMessage(e)),
  });

  if (list.isPending) return <Skeleton className="h-24" />;
  if (list.isError) return <Alert tone="danger" title={errorMessage(list.error)} />;
  if (!list.data?.length) return null;

  return (
    <section className="space-y-3" aria-label={title}>
      <h2 className="text-lg font-semibold">{title}</h2>
      {error ? <Alert tone="danger" title={error} /> : null}
      <ul className="grid gap-3 md:grid-cols-2">
        {list.data.map((v) => (
          <li key={v.voucherId} className="flex gap-4 rounded-2xl border border-border bg-card p-4 text-sm">
            <span className="flex size-12 shrink-0 items-center justify-center rounded-xl bg-accent text-accent-foreground">
              <Ticket className="size-5" />
            </span>
            <div className="min-w-0 flex-1 space-y-1">
              <p className="font-semibold">{v.voucherName}</p>
              {v.description ? <p className="text-muted-foreground">{v.description}</p> : null}
              <p className="text-xs text-muted-foreground">{claimableNote(v)}</p>
            </div>
            {v.isClaimed ? (
              <Badge tone="success" className="self-start">
                <Check className="size-3" /> Đã lưu
              </Badge>
            ) : user !== null && !isCustomer ? null : (
              <Button
                size="sm"
                className="self-start"
                loading={claim.isPending && claim.variables === v.voucherId}
                onClick={() => {
                  setError(null);
                  if (user === null) {
                    requireLogin("Đăng nhập để lưu voucher vào ví.");
                    return;
                  }
                  claim.mutate(v.voucherId!);
                }}
              >
                Lưu
              </Button>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}

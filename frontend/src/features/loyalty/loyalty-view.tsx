"use client";

import { useQuery } from "@tanstack/react-query";
import { Crown } from "lucide-react";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDate, formatDateTime, formatMoney, formatNumber } from "@/lib/format";

// Hạng thành viên + điểm (GET /api/users/{id}/loyalty, chỉ chủ tài khoản / Admin) và bậc hạng (GET /api/ranks)
export type LoyaltyStatus = {
  userId: number;
  rankId: number | null;
  rankName: string | null;
  points: number;
  validUntil: string | null;
  nextRankId: number | null;
  nextRankName: string | null;
  pointsToNextRank: number | null;
  moneyPerPoint: number;
  spendablePoints: number;
  recentEntries: {
    kind: number;
    orderId: number | null;
    points: number;
    occurredAt: string;
    expiresAt: string | null;
    note: string | null;
  }[];
};

type Rank = { rankId: number; rankName: string; requiredPoints: number; isActive: boolean };

// LoyaltyEntryKind của backend
export const LOYALTY_ENTRY: Record<number, string> = {
  0: "Tích điểm đơn hàng",
  1: "Trừ điểm do hoàn tiền",
  2: "Điều chỉnh của shop",
  3: "Dùng điểm giảm giá",
  4: "Trả lại điểm đã dùng",
  5: "Điểm hết hạn",
  6: "Trả lại điểm đã dùng",
};

// Tiến độ lên hạng kế tiếp (0–100)
export function rankProgress(points: number, pointsToNextRank: number | null): number {
  if (pointsToNextRank === null) return 100;
  const total = points + pointsToNextRank;
  return total <= 0 ? 0 : Math.min(100, Math.round((points / total) * 100));
}

export function LoyaltyView() {
  const { user } = useSession();
  const status = useQuery({
    queryKey: ["loyalty", user?.id],
    enabled: !!user,
    queryFn: async () =>
      (await api.GET("/api/users/{userId}/loyalty", { params: { path: { userId: user!.id } } })).data as unknown as LoyaltyStatus,
  });
  const ranks = useQuery({
    queryKey: ["ranks"],
    queryFn: async () => ((await api.GET("/api/ranks")).data ?? []) as unknown as Rank[],
  });

  if (!user || status.isPending) return <Skeleton className="h-64" />;
  if (status.isError) return <Alert tone="danger" title={errorMessage(status.error)} />;
  const s = status.data;

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Thành viên</h1>
      </header>

      <section className="space-y-4 rounded-2xl bg-ink p-6 text-ink-foreground">
        <div className="flex items-center gap-3">
          <span className="flex size-12 items-center justify-center rounded-full bg-accent text-accent-foreground">
            <Crown className="size-6" />
          </span>
          <div>
            <p className="text-xs uppercase tracking-wider text-ink-foreground/60">Hạng hiện tại</p>
            <p className="display text-3xl">{s.rankName ?? "Chưa có hạng"}</p>
          </div>
        </div>
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <p className="text-xs text-ink-foreground/60">Điểm xét hạng</p>
            <p className="text-2xl font-bold tabular-nums">{formatNumber(s.points)}</p>
            {s.validUntil ? <p className="text-xs text-ink-foreground/60">Tính tới {formatDate(s.validUntil)}</p> : null}
          </div>
          <div>
            <p className="text-xs text-ink-foreground/60">Điểm dùng được</p>
            <p className="text-2xl font-bold tabular-nums">{formatNumber(s.spendablePoints)}</p>
            <p className="text-xs text-ink-foreground/60">Dùng để giảm giá ở bước thanh toán</p>
          </div>
        </div>
        {s.nextRankName ? (
          <div className="space-y-1">
            <div className="h-2 overflow-hidden rounded-full bg-ink-foreground/15">
              <div className="h-full bg-accent" style={{ width: `${rankProgress(s.points, s.pointsToNextRank)}%` }} />
            </div>
            <p className="text-xs text-ink-foreground/70">
              {(s.pointsToNextRank ?? 0) > 0
                ? `Còn ${formatNumber(s.pointsToNextRank)} điểm để lên ${s.nextRankName}`
                : `Đủ điểm lên ${s.nextRankName} — hạng được cập nhật trong ít phút`}
            </p>
          </div>
        ) : null}
        {s.moneyPerPoint > 0 ? (
          <p className="text-xs text-ink-foreground/60">Mỗi {formatMoney(s.moneyPerPoint)} tiền hàng = 1 điểm</p>
        ) : null}
      </section>

      {ranks.data && ranks.data.length > 0 ? (
        <section className="space-y-3">
          <h2 className="text-lg font-semibold">Các hạng</h2>
          <ul className="grid gap-2 sm:grid-cols-3">
            {ranks.data
              .filter((r) => r.isActive)
              .sort((a, b) => a.requiredPoints - b.requiredPoints)
              .map((r) => (
                <li
                  key={r.rankId}
                  className={cn("rounded-xl border p-3 text-sm", r.rankId === s.rankId ? "border-ink bg-accent/30" : "border-border bg-card")}
                >
                  <p className="font-semibold">{r.rankName}</p>
                  <p className="text-muted-foreground">Từ {formatNumber(r.requiredPoints)} điểm</p>
                </li>
              ))}
          </ul>
        </section>
      ) : null}

      <section className="space-y-3">
        <h2 className="text-lg font-semibold">Lịch sử điểm</h2>
        {s.recentEntries.length === 0 ? (
          <p className="text-sm text-muted-foreground">Chưa có điểm. Điểm được cộng khi đơn hàng hoàn tất.</p>
        ) : (
          <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
            {s.recentEntries.map((e, i) => (
              <li key={i} className="flex flex-wrap items-center justify-between gap-2 p-4 text-sm">
                <span>
                  <span className="block font-semibold">
                    {LOYALTY_ENTRY[e.kind] ?? "Điểm"}
                    {e.orderId ? ` · Đơn #${e.orderId}` : ""}
                  </span>
                  <span className="block text-muted-foreground">
                    {formatDateTime(e.occurredAt)}
                    {e.expiresAt ? ` · hết hạn ${formatDate(e.expiresAt)}` : ""}
                    {e.note ? ` · ${e.note}` : ""}
                  </span>
                </span>
                <span className={cn("font-bold tabular-nums", e.points < 0 ? "text-danger" : "text-success")}>
                  {e.points > 0 ? "+" : ""}
                  {formatNumber(e.points)}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}

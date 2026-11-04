"use client";

import { Pencil } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatNumber } from "@/lib/format";
import { useAdminRanks, useRankMutations, type Rank } from "./promotions-api";

// Hạng thành viên: khách lên hạng khi điểm xét hạng ≥ mức yêu cầu; khuyến mãi dùng điều kiện "Hạng thành viên".
export function RankManager() {
  const ranks = useAdminRanks();
  const { save, toggle, remove } = useRankMutations();
  const [editing, setEditing] = useState<Rank | null>(null);
  const [name, setName] = useState("");
  const [points, setPoints] = useState("");
  const [days, setDays] = useState("");
  const [error, setError] = useState<string | null>(null);

  const startEdit = (rank: Rank | null) => {
    setEditing(rank);
    setName(rank?.rankName ?? "");
    setPoints(rank ? String(rank.requiredPoints) : "");
    setDays(rank?.expirationDays ? String(rank.expirationDays) : "");
    setError(null);
  };
  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
      return true;
    } catch (e) {
      setError(errorMessage(e));
      return false;
    }
  };

  const columns: Column<Rank>[] = [
    { key: "name", header: "Hạng", cell: (r) => <span className="font-medium">{r.rankName}</span> },
    { key: "points", header: "Điểm cần", align: "right", cell: (r) => formatNumber(r.requiredPoints) },
    { key: "days", header: "Giữ hạng", align: "right", cell: (r) => (r.expirationDays ? `${r.expirationDays} ngày` : "Vĩnh viễn") },
    { key: "state", header: "Trạng thái", cell: (r) => <Badge tone={r.isActive ? "success" : "neutral"}>{r.isActive ? "Đang dùng" : "Đã tắt"}</Badge> },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      cell: (r) => (
        <div className="flex justify-end gap-1">
          <Button variant="ghost" size="icon" aria-label={`Sửa ${r.rankName}`} onClick={() => startEdit(r)}>
            <Pencil />
          </Button>
          <Button size="sm" variant="outline" onClick={() => run(() => toggle.mutateAsync({ id: r.rankId, active: !r.isActive }))}>
            {r.isActive ? "Tắt" : "Bật"}
          </Button>
          <ConfirmButton confirmLabel="Xóa hạng" onConfirm={() => void run(() => remove.mutateAsync(r.rankId))}>
            Xóa
          </ConfirmButton>
        </div>
      ),
    },
  ];

  return (
    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[1fr_360px]">
      <div className="space-y-3">
        {error ? <Alert tone="danger" title={error} /> : null}
        {ranks.isError ? <Alert tone="danger" title={errorMessage(ranks.error)} /> : null}
        <DataTable
          columns={columns}
          rows={ranks.data ? [...ranks.data].sort((a, b) => a.requiredPoints - b.requiredPoints) : undefined}
          rowKey={(r) => r.rankId}
          isLoading={ranks.isPending}
          emptyTitle="Chưa có hạng thành viên"
        />
      </div>
      <Card>
        <CardHeader>
          <CardTitle>{editing ? `Sửa hạng ${editing.rankName}` : "Thêm hạng"}</CardTitle>
        </CardHeader>
        <CardContent>
          <form
            className="space-y-3"
            onSubmit={async (e) => {
              e.preventDefault();
              const required = Number(points);
              const expiry = days.trim() === "" ? null : Number(days);
              if (!name.trim()) return setError("Nhập tên hạng.");
              if (!Number.isInteger(required) || required < 0) return setError("Điểm cần là số nguyên ≥ 0.");
              if (expiry !== null && (!Number.isInteger(expiry) || expiry < 1)) return setError("Số ngày giữ hạng là số nguyên ≥ 1 (trống = vĩnh viễn).");
              const ok = await run(() =>
                save.mutateAsync({
                  id: editing?.rankId ?? null,
                  body: { rankName: name.trim(), requiredPoints: required, expirationDays: expiry },
                }),
              );
              if (ok) startEdit(null);
            }}
          >
            <div className="space-y-1.5">
              <Label htmlFor="rank-name">Tên hạng</Label>
              <Input id="rank-name" maxLength={100} value={name} onChange={(e) => setName(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rank-points">Điểm xét hạng cần đạt</Label>
              <Input id="rank-points" type="number" min={0} value={points} onChange={(e) => setPoints(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rank-days">Giữ hạng (ngày, trống = vĩnh viễn)</Label>
              <Input id="rank-days" type="number" min={1} value={days} onChange={(e) => setDays(e.target.value)} />
            </div>
            <div className="flex gap-2">
              <Button type="submit" loading={save.isPending}>
                {editing ? "Lưu" : "Thêm"}
              </Button>
              {editing ? (
                <Button type="button" variant="ghost" onClick={() => startEdit(null)}>
                  Thôi
                </Button>
              ) : null}
            </div>
          </form>
        </CardContent>
      </Card>
    </div>
  );
}

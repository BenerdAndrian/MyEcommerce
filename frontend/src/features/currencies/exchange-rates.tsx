"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatUserName } from "@/lib/format";
import { parseRateForm, type ExchangeRate } from "./exchange-rate-rules";

// Tỷ giá (Admin): lịch sử theo cặp tiền + thêm tỷ giá mới (không sửa / xóa: tỷ giá đã dùng được chụp lại trên phí ship
// của đơn, lịch sử giữ nguyên để đối chiếu). Dùng để quy đổi báo giá vận chuyển quốc tế (vd. USD) sang VND.
const KEY = ["exchange-rates"] as const;

export function ExchangeRates() {
  const queryClient = useQueryClient();
  const [pair, setPair] = useState({ from: "", to: "" });
  const history = useQuery({
    queryKey: [...KEY, pair],
    queryFn: async () =>
      (
        await api.GET("/api/admin/exchange-rates", {
          params: { query: { fromCurrency: pair.from || undefined, toCurrency: pair.to || undefined, take: 100 } },
        })
      ).data as unknown as ExchangeRate[],
  });
  const create = useMutation({
    mutationFn: async (body: ReturnType<typeof parseRateForm> & object) => {
      await api.POST("/api/admin/exchange-rates", { body });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });

  const [form, setForm] = useState({ from: "USD", to: "VND", rate: "", source: "", effectiveAt: "", note: "" });
  const [error, setError] = useState<string | null>(null);

  const columns: Column<ExchangeRate>[] = [
    {
      key: "pair",
      header: "Cặp tiền",
      cell: (r) => (
        <span className="font-mono">
          {r.fromCurrency} → {r.toCurrency}
        </span>
      ),
    },
    {
      key: "rate",
      header: "Tỷ giá",
      align: "right",
      cell: (r) => (
        <span className="font-semibold tabular-nums">
          1 {r.fromCurrency} = {r.rate.toLocaleString("vi-VN", { maximumFractionDigits: 6 })} {r.toCurrency}
        </span>
      ),
    },
    { key: "source", header: "Nguồn", cell: (r) => r.source },
    { key: "effective", header: "Hiệu lực từ", cell: (r) => formatDateTime(r.effectiveAt) },
    {
      key: "note",
      header: "Ghi chú",
      cell: (r) => (
        <span className="text-xs text-muted-foreground">
          {r.note ?? "—"}
          {r.createdByUserId ? ` · người tạo ${formatUserName(r.createdByUserName, r.createdByUserId)}` : ""}
        </span>
      ),
    },
  ];

  return (
    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[1fr_380px]">
      <div className="space-y-4">
        <form
          className="flex flex-wrap items-end gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            const data = new FormData(e.currentTarget);
            setPair({
              from: String(data.get("from") ?? "")
                .trim()
                .toUpperCase(),
              to: String(data.get("to") ?? "")
                .trim()
                .toUpperCase(),
            });
          }}
        >
          <Input
            name="from"
            aria-label="Lọc tiền gốc"
            placeholder="Từ (vd. USD)"
            maxLength={3}
            className="w-32 uppercase"
          />
          <Input
            name="to"
            aria-label="Lọc tiền đích"
            placeholder="Sang (vd. VND)"
            maxLength={3}
            className="w-32 uppercase"
          />
          <Button type="submit" variant="outline">
            Lọc
          </Button>
        </form>
        {history.isError ? <Alert tone="danger" title={errorMessage(history.error)} /> : null}
        <DataTable
          columns={columns}
          rows={history.data}
          rowKey={(r) => r.id}
          isLoading={history.isPending}
          emptyTitle="Chưa có tỷ giá nào"
        />
      </div>

      <form
        className="space-y-3 rounded-2xl border border-border bg-card p-5"
        onSubmit={async (e) => {
          e.preventDefault();
          setError(null);
          const parsed = parseRateForm(form);
          if ("error" in parsed) return setError(parsed.error);
          try {
            await create.mutateAsync(parsed);
            setForm((f) => ({ ...f, rate: "", note: "", effectiveAt: "" }));
          } catch (ex) {
            setError(errorMessage(ex));
          }
        }}
      >
        <p className="font-semibold">Thêm tỷ giá</p>
        <div className="grid grid-cols-2 gap-2">
          <Field label="Từ">
            <Input
              value={form.from}
              maxLength={3}
              className="uppercase"
              onChange={(e) => setForm({ ...form, from: e.target.value })}
            />
          </Field>
          <Field label="Sang">
            <Input
              value={form.to}
              maxLength={3}
              className="uppercase"
              onChange={(e) => setForm({ ...form, to: e.target.value })}
            />
          </Field>
        </div>
        <Field label={`Tỷ giá (1 ${form.from.toUpperCase() || "…"} = ? ${form.to.toUpperCase() || "…"})`}>
          <Input
            inputMode="decimal"
            placeholder="vd. 25350"
            value={form.rate}
            onChange={(e) => setForm({ ...form, rate: e.target.value })}
          />
        </Field>
        <Field label="Nguồn">
          <Input
            placeholder="vd. Vietcombank bán ra 05/11"
            maxLength={100}
            value={form.source}
            onChange={(e) => setForm({ ...form, source: e.target.value })}
          />
        </Field>
        <Field label="Hiệu lực từ (bỏ trống = ngay)">
          <Input
            type="datetime-local"
            value={form.effectiveAt}
            onChange={(e) => setForm({ ...form, effectiveAt: e.target.value })}
          />
        </Field>
        <Field label="Ghi chú">
          <Input maxLength={500} value={form.note} onChange={(e) => setForm({ ...form, note: e.target.value })} />
        </Field>
        {error ? (
          <p role="alert" className="text-sm text-danger">
            {error}
          </p>
        ) : null}
        {create.isSuccess ? <Alert tone="success" title="Đã thêm tỷ giá." /> : null}
        <Button type="submit" className="w-full" loading={create.isPending}>
          Lưu tỷ giá
        </Button>
      </form>
    </div>
  );
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <label className="block space-y-1 text-sm">
      <span className="block font-medium">{label}</span>
      {children}
    </label>
  );
}

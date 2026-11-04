"use client";

import { Plus } from "lucide-react";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { useAdminCategories } from "@/features/catalog-admin/taxonomy-api";
import { useAdminWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime, formatMoney } from "@/lib/format";
import { lookupVariant, useMyStock, warehousesFromStock } from "./inventory-api";
import { useStocktakeAction, useStocktakes, useVarianceReport } from "./stocktake-api";
import { STOCKTAKE_STATUS, type Stocktake } from "./stocktake-rules";

// Kiểm kê: chọn kho → danh sách phiếu, lập phiếu (mọi hàng có tồn / một danh mục / quét từng hàng), báo cáo hao hụt theo kỳ.
export function StocktakeList() {
  const router = useRouter();
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const adminWarehouses = useAdminWarehouses(isAdmin);
  const myStock = useMyStock(user !== null && !isAdmin);
  const warehouses = isAdmin
    ? (adminWarehouses.data ?? []).map((w) => ({ id: w.warehouseID, name: w.warehouseName }))
    : warehousesFromStock(myStock.data ?? []);
  const [warehouseId, setWarehouseId] = useState<number | null>(null);
  const selected = warehouseId ?? warehouses[0]?.id ?? null;
  const [status, setStatus] = useState<number | undefined>(undefined);
  const sheets = useStocktakes(selected, status);
  const [creating, setCreating] = useState(false);

  const columns: Column<Stocktake>[] = [
    { key: "code", header: "Phiếu", cell: (s) => <span className="font-mono font-medium">{s.code}</span> },
    { key: "status", header: "Trạng thái", cell: (s) => <StatusBadge value={s.status} map={STOCKTAKE_STATUS} /> },
    {
      key: "progress",
      header: "Đã đếm",
      align: "right",
      cell: (s) => (
        <span className="tabular-nums">
          {s.countedLines}/{s.totalLines}
        </span>
      ),
    },
    {
      key: "variance",
      header: "Chênh lệch",
      align: "right",
      cell: (s) =>
        s.varianceValue === null ? "—" : <span className="tabular-nums">{formatMoney(s.varianceValue)}</span>,
    },
    { key: "at", header: "Lập lúc", cell: (s) => <span className="text-xs">{formatDateTime(s.createdAt)}</span> },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <Select
          aria-label="Kho"
          className="w-60"
          value={selected ?? ""}
          onChange={(e) => setWarehouseId(Number(e.target.value))}
        >
          {warehouses.map((w) => (
            <option key={w.id} value={w.id}>
              {w.name}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Trạng thái phiếu"
          className="w-auto"
          value={status ?? ""}
          onChange={(e) => setStatus(e.target.value === "" ? undefined : Number(e.target.value))}
        >
          <option value="">Mọi trạng thái</option>
          {Object.entries(STOCKTAKE_STATUS).map(([value, s]) => (
            <option key={value} value={value}>
              {s.label}
            </option>
          ))}
        </Select>
        <Button className="ml-auto" disabled={selected === null} onClick={() => setCreating(!creating)}>
          <Plus /> Lập phiếu kiểm kê
        </Button>
      </div>
      {creating && selected !== null ? (
        <CreateStocktake warehouseId={selected} onCreated={(id) => router.push(`/admin/stocktakes/${id}`)} />
      ) : null}
      {sheets.isError ? <Alert tone="danger" title={errorMessage(sheets.error)} /> : null}
      <DataTable
        columns={columns}
        rows={sheets.data}
        rowKey={(s) => s.stocktakeId}
        isLoading={sheets.isPending && selected !== null}
        emptyTitle="Chưa có phiếu kiểm kê"
        onRowClick={(s) => router.push(`/admin/stocktakes/${s.stocktakeId}`)}
      />
      {selected !== null ? <VarianceReport warehouseId={selected} /> : null}
    </div>
  );
}

function CreateStocktake({ warehouseId, onCreated }: { warehouseId: number; onCreated: (id: number) => void }) {
  const action = useStocktakeAction();
  const categories = useAdminCategories();
  const [scope, setScope] = useState<"all" | "category" | "variants">("all");
  const [categoryId, setCategoryId] = useState<number | null>(null);
  const [variants, setVariants] = useState<{ id: number; label: string }[]>([]);
  const [code, setCode] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  // Một khóa cho mỗi lần mở form: bấm lại / mạng chập chờn không lập hai phiếu
  const [idempotencyKey] = useState(() => crypto.randomUUID());

  const add = async () => {
    if (!code.trim()) return;
    try {
      const v = await lookupVariant(code.trim());
      setVariants((list) =>
        list.some((x) => x.id === v.productVariantId)
          ? list
          : [...list, { id: v.productVariantId, label: `${v.productName} · ${v.sku}` }],
      );
      setCode("");
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-5 text-sm"
      onSubmit={async (e) => {
        e.preventDefault();
        if (scope === "category" && !categoryId) return setError("Chọn danh mục.");
        if (scope === "variants" && variants.length === 0) return setError("Quét ít nhất một hàng.");
        try {
          const created = await action.mutateAsync({
            kind: "create",
            warehouseId,
            scope,
            categoryId: categoryId ?? undefined,
            productVariantIds: variants.map((v) => v.id),
            note,
            idempotencyKey,
          });
          onCreated(created.stocktakeId);
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <p className="font-semibold">Phiếu kiểm kê mới</p>
      <div className="flex flex-wrap gap-4" role="radiogroup" aria-label="Phạm vi kiểm kê">
        {(
          [
            ["all", "Mọi hàng đang có tồn"],
            ["category", "Một danh mục"],
            ["variants", "Chọn từng hàng"],
          ] as const
        ).map(([value, label]) => (
          <label key={value} className="flex items-center gap-2">
            <input
              type="radio"
              name="scope"
              checked={scope === value}
              onChange={() => setScope(value)}
              className="accent-[var(--ink)]"
            />
            {label}
          </label>
        ))}
      </div>
      {scope === "category" ? (
        <Select
          aria-label="Danh mục"
          value={categoryId ?? ""}
          onChange={(e) => setCategoryId(Number(e.target.value) || null)}
        >
          <option value="">Chọn danh mục</option>
          {categories.data?.map((c) => (
            <option key={c.categoryID} value={c.categoryID}>
              {c.categoryName}
            </option>
          ))}
        </Select>
      ) : null}
      {scope === "variants" ? (
        <div className="space-y-2">
          <Input
            aria-label="Mã vạch / SKU"
            placeholder="Quét mã vạch hoặc nhập SKU rồi Enter"
            value={code}
            onChange={(e) => setCode(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") {
                e.preventDefault();
                void add();
              }
            }}
          />
          <ul className="text-muted-foreground">
            {variants.map((v) => (
              <li key={v.id}>{v.label}</li>
            ))}
          </ul>
        </div>
      ) : null}
      <Input
        aria-label="Ghi chú phiếu"
        placeholder="Ghi chú (vd. kiểm kê cuối tháng)"
        maxLength={500}
        value={note}
        onChange={(e) => setNote(e.target.value)}
      />
      <p className="text-xs text-muted-foreground">
        Người đếm không thấy số trên sổ (đếm mù); người duyệt mới thấy chênh lệch.
      </p>
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      <Button type="submit" loading={action.isPending}>
        Lập phiếu
      </Button>
    </form>
  );
}

function VarianceReport({ warehouseId }: { warehouseId: number }) {
  const today = new Date().toISOString().slice(0, 10);
  const [from, setFrom] = useState(() => {
    const d = new Date();
    d.setDate(1);
    return d.toISOString().slice(0, 10);
  });
  const [to, setTo] = useState(today);
  const report = useVarianceReport(warehouseId, from, to);
  const total = (report.data ?? []).reduce((sum, r) => sum + r.netLossValue, 0);
  return (
    <section className="space-y-3 rounded-2xl border border-border bg-card p-5 text-sm">
      <div className="flex flex-wrap items-end gap-3">
        <h3 className="mr-auto text-lg font-semibold">Hao hụt theo kỳ</h3>
        <Input
          type="date"
          aria-label="Từ ngày"
          value={from}
          onChange={(e) => setFrom(e.target.value)}
          className="w-40"
        />
        <Input type="date" aria-label="Đến ngày" value={to} onChange={(e) => setTo(e.target.value)} className="w-40" />
      </div>
      {report.isError ? <Alert tone="danger" title={errorMessage(report.error)} /> : null}
      {report.data?.length === 0 ? (
        <p className="text-muted-foreground">Không có thiếu / thừa / hủy hàng trong kỳ.</p>
      ) : null}
      {report.data && report.data.length > 0 ? (
        <div className="overflow-x-auto">
          <table className="w-full">
            <thead className="text-left text-xs text-muted-foreground">
              <tr>
                <th className="py-1 pr-3 font-medium">Hàng</th>
                <th className="py-1 pr-3 text-right font-medium">Thiếu</th>
                <th className="py-1 pr-3 text-right font-medium">Thừa</th>
                <th className="py-1 pr-3 text-right font-medium">Hủy</th>
                <th className="py-1 text-right font-medium">Hao hụt ròng</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border tabular-nums">
              {report.data.map((r) => (
                <tr key={r.productVariantId}>
                  <td className="py-1.5 pr-3">
                    {r.productName} <span className="font-mono text-xs text-muted-foreground">{r.sku}</span>
                  </td>
                  <td className="py-1.5 pr-3 text-right">
                    {r.lossQuantity} · {formatMoney(r.lossValue)}
                  </td>
                  <td className="py-1.5 pr-3 text-right">
                    {r.gainQuantity} · {formatMoney(r.gainValue)}
                  </td>
                  <td className="py-1.5 pr-3 text-right">
                    {r.writeOffQuantity} · {formatMoney(r.writeOffValue)}
                  </td>
                  <td className="py-1.5 text-right font-semibold">{formatMoney(r.netLossValue)}</td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr>
                <td colSpan={4} className="pt-2 text-right font-semibold">
                  Tổng hao hụt ròng
                </td>
                <td className="pt-2 text-right font-semibold tabular-nums">{formatMoney(total)}</td>
              </tr>
            </tfoot>
          </table>
        </div>
      ) : null}
    </section>
  );
}

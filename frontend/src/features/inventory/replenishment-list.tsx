"use client";

import { Plus, Sparkles, Trash2 } from "lucide-react";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { lookupVariant } from "./inventory-api";
import { useReplenishmentAction, useReplenishments, useSuggestions } from "./replenishment-api";
import {
  FULFILLMENT,
  NOTE_MAX,
  REPLENISHMENT_REASONS,
  REPLENISHMENT_REASON_LABEL,
  REPLENISHMENT_STATUS,
  requestBlocker,
  suggestionDraft,
  type Replenishment,
} from "./replenishment-rules";

// Danh sách yêu cầu bổ sung hàng (nhân viên kho: kho mình — backend lọc) + tạo yêu cầu (lấy gợi ý từ hàng dưới ngưỡng
// hoặc quét từng hàng). ?new=1&warehouseId= mở sẵn form (từ màn Hàng sắp hết).
export function ReplenishmentList() {
  const router = useRouter();
  const params = useSearchParams();
  const [status, setStatus] = useState<number | undefined>(undefined);
  const requests = useReplenishments({ status });
  const [creating, setCreating] = useState(params.get("new") === "1");
  const presetWarehouse = Number(params.get("warehouseId")) || null;

  const columns: Column<Replenishment>[] = [
    { key: "id", header: "Yêu cầu", cell: (r) => <span className="font-mono font-medium">#{r.requestId}</span> },
    { key: "warehouse", header: "Kho xin", cell: (r) => r.warehouseName },
    { key: "reason", header: "Lý do", cell: (r) => REPLENISHMENT_REASON_LABEL[r.reason] ?? "—" },
    {
      key: "qty",
      header: "Số lượng",
      align: "right",
      cell: (r) => <span className="tabular-nums">{r.lines.reduce((sum, l) => sum + l.quantity, 0)}</span>,
    },
    {
      key: "status",
      header: "Trạng thái",
      cell: (r) => (
        <div className="flex flex-col items-start gap-1">
          <StatusBadge value={r.status} map={REPLENISHMENT_STATUS} />
          {r.status === 1 || r.status === 4 ? <StatusBadge value={r.fulfillment} map={FULFILLMENT} /> : null}
        </div>
      ),
    },
    { key: "at", header: "Gửi lúc", cell: (r) => <span className="text-xs">{formatDateTime(r.requestedAt)}</span> },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <Select
          aria-label="Trạng thái yêu cầu"
          className="w-auto"
          value={status ?? ""}
          onChange={(e) => setStatus(e.target.value === "" ? undefined : Number(e.target.value))}
        >
          <option value="">Mọi trạng thái</option>
          {Object.entries(REPLENISHMENT_STATUS).map(([value, s]) => (
            <option key={value} value={value}>
              {s.label}
            </option>
          ))}
        </Select>
        <Button className="ml-auto" onClick={() => setCreating(!creating)}>
          <Plus /> Xin bổ sung hàng
        </Button>
      </div>
      {creating ? (
        <CreateRequest
          presetWarehouse={presetWarehouse}
          onCreated={(id) => router.push(`/admin/replenishment/${id}`)}
        />
      ) : null}
      {requests.isError ? <Alert tone="danger" title={errorMessage(requests.error)} /> : null}
      <DataTable
        columns={columns}
        rows={requests.data}
        rowKey={(r) => r.requestId}
        isLoading={requests.isPending}
        emptyTitle="Chưa có yêu cầu bổ sung hàng"
        onRowClick={(r) => router.push(`/admin/replenishment/${r.requestId}`)}
      />
    </div>
  );
}

type DraftLine = { productVariantId: number; label: string; quantity: number; detail?: string };

function CreateRequest({
  presetWarehouse,
  onCreated,
}: {
  presetWarehouse: number | null;
  onCreated: (id: number) => void;
}) {
  const warehouses = useMyWarehouses();
  const action = useReplenishmentAction();
  const [warehouseId, setWarehouseId] = useState<number | null>(presetWarehouse);
  const selected = warehouseId ?? (warehouses.data?.length === 1 ? warehouses.data[0].warehouseId : null);
  const suggestions = useSuggestions(selected);
  const [reason, setReason] = useState(1);
  const [note, setNote] = useState("");
  const [lines, setLines] = useState<DraftLine[]>([]);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [looking, setLooking] = useState(false);

  const addByCode = async () => {
    if (!code.trim()) return;
    setLooking(true);
    setError(null);
    try {
      const variant = await lookupVariant(code.trim());
      setLines((current) =>
        current.some((l) => l.productVariantId === variant.productVariantId)
          ? current.map((l) =>
              l.productVariantId === variant.productVariantId ? { ...l, quantity: l.quantity + 1 } : l,
            )
          : [
              ...current,
              {
                productVariantId: variant.productVariantId,
                label: `${variant.productName} · ${variant.sku}`,
                quantity: 1,
              },
            ],
      );
      setCode("");
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setLooking(false);
    }
  };

  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-5 text-sm"
      onSubmit={async (e) => {
        e.preventDefault();
        const blocker = requestBlocker({ warehouseId: selected, reason, note, lines });
        setError(blocker);
        if (blocker) return;
        try {
          const created = await action.mutateAsync({
            kind: "create",
            warehouseId: selected!,
            reason,
            note,
            lines: lines.map(({ productVariantId, quantity }) => ({ productVariantId, quantity })),
          });
          onCreated(created.requestId);
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <p className="font-semibold">Yêu cầu bổ sung hàng mới</p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="space-y-1">
          <span className="block font-medium">Kho cần hàng</span>
          <Select
            value={selected ?? ""}
            onChange={(e) => {
              setWarehouseId(Number(e.target.value) || null);
              setLines([]);
            }}
          >
            <option value="">Chọn kho</option>
            {warehouses.data?.map((w) => (
              <option key={w.warehouseId} value={w.warehouseId}>
                {w.warehouseName}
              </option>
            ))}
          </Select>
        </label>
        <label className="space-y-1">
          <span className="block font-medium">Lý do</span>
          <Select value={reason} onChange={(e) => setReason(Number(e.target.value))}>
            {REPLENISHMENT_REASONS.map((r) => (
              <option key={r.value} value={r.value}>
                {r.label}
              </option>
            ))}
          </Select>
        </label>
      </div>

      {selected && suggestions.data && suggestions.data.length > 0 ? (
        <div className="flex flex-wrap items-center gap-2 rounded-xl bg-muted/50 p-3">
          <span>{suggestions.data.length} mặt hàng đang dưới ngưỡng tồn của kho này.</span>
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => setLines(suggestionDraft(suggestions.data ?? []))}
          >
            <Sparkles /> Điền theo gợi ý
          </Button>
        </div>
      ) : null}

      <div className="flex gap-2">
        <Input
          aria-label="Mã vạch / SKU"
          placeholder="Quét mã vạch hoặc nhập SKU rồi Enter"
          value={code}
          onChange={(e) => setCode(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              void addByCode();
            }
          }}
        />
        <Button type="button" variant="outline" loading={looking} onClick={addByCode}>
          Thêm
        </Button>
      </div>
      {lines.length > 0 ? (
        <ul className="divide-y divide-border">
          {lines.map((line) => (
            <li key={line.productVariantId} className="flex items-center gap-2 py-2">
              <span className="min-w-0 flex-1">
                <span className="block truncate">{line.label}</span>
                {line.detail ? <span className="text-xs text-muted-foreground">{line.detail}</span> : null}
              </span>
              <Input
                aria-label={`Số lượng ${line.label}`}
                inputMode="numeric"
                className="w-24 text-right"
                value={line.quantity}
                onChange={(e) =>
                  setLines((current) =>
                    current.map((l) =>
                      l.productVariantId === line.productVariantId
                        ? { ...l, quantity: Number(e.target.value.replace(/\D/g, "")) }
                        : l,
                    ),
                  )
                }
              />
              <Button
                type="button"
                variant="ghost"
                size="icon"
                aria-label={`Bỏ ${line.label}`}
                onClick={() =>
                  setLines((current) => current.filter((l) => l.productVariantId !== line.productVariantId))
                }
              >
                <Trash2 />
              </Button>
            </li>
          ))}
        </ul>
      ) : null}
      <Textarea
        aria-label="Ghi chú"
        placeholder={reason === 3 ? "Ghi rõ lý do (bắt buộc)" : "Ghi chú cho quản trị viên (không bắt buộc)"}
        maxLength={NOTE_MAX}
        value={note}
        onChange={(e) => setNote(e.target.value)}
      />
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      <Button type="submit" loading={action.isPending}>
        Gửi yêu cầu (chờ duyệt)
      </Button>
    </form>
  );
}

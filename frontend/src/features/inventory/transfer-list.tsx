"use client";

import { Plus, Trash2 } from "lucide-react";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { useAdminWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime } from "@/lib/format";
import { lookupVariant } from "./inventory-api";
import { useTransferAction, useTransfers } from "./transfer-api";
import { TRANSFER_STATUS, createBlocker, type StockTransfer } from "./transfer-rules";

// Danh sách phiếu điều chuyển (nhân viên kho chỉ thấy phiếu đi / về kho mình — backend lọc) + tạo phiếu (Admin).
export function TransferList() {
  const router = useRouter();
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const [status, setStatus] = useState<number | undefined>(undefined);
  const transfers = useTransfers({ status });
  const [creating, setCreating] = useState(false);

  const columns: Column<StockTransfer>[] = [
    { key: "code", header: "Phiếu", cell: (t) => <span className="font-mono font-medium">{t.code}</span> },
    {
      key: "route",
      header: "Từ → đến",
      cell: (t) => (
        <span>
          {t.fromWarehouseName} → {t.toWarehouseName}
        </span>
      ),
    },
    {
      key: "qty",
      header: "Số lượng",
      align: "right",
      cell: (t) => <span className="tabular-nums">{t.lines.reduce((sum, l) => sum + l.quantity, 0)}</span>,
    },
    { key: "status", header: "Trạng thái", cell: (t) => <StatusBadge value={t.status} map={TRANSFER_STATUS} /> },
    { key: "at", header: "Đề xuất lúc", cell: (t) => <span className="text-xs">{formatDateTime(t.requestedAt)}</span> },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <Select
          aria-label="Trạng thái phiếu"
          className="w-auto"
          value={status ?? ""}
          onChange={(e) => setStatus(e.target.value === "" ? undefined : Number(e.target.value))}
        >
          <option value="">Mọi trạng thái</option>
          {Object.entries(TRANSFER_STATUS).map(([value, s]) => (
            <option key={value} value={value}>
              {s.label}
            </option>
          ))}
        </Select>
        {isAdmin ? (
          <Button className="ml-auto" onClick={() => setCreating(!creating)}>
            <Plus /> Tạo phiếu điều chuyển
          </Button>
        ) : null}
      </div>
      {creating ? <CreateTransfer onCreated={(id) => router.push(`/admin/transfers/${id}`)} /> : null}
      {transfers.isError ? <Alert tone="danger" title={errorMessage(transfers.error)} /> : null}
      <DataTable
        columns={columns}
        rows={transfers.data}
        rowKey={(t) => t.transferId}
        isLoading={transfers.isPending}
        emptyTitle="Chưa có phiếu điều chuyển"
        onRowClick={(t) => router.push(`/admin/transfers/${t.transferId}`)}
      />
    </div>
  );
}

type DraftLine = { productVariantId: number; label: string; quantity: number };

function CreateTransfer({ onCreated }: { onCreated: (id: number) => void }) {
  const warehouses = useAdminWarehouses();
  const action = useTransferAction();
  const [from, setFrom] = useState<number | null>(null);
  const [to, setTo] = useState<number | null>(null);
  const [reason, setReason] = useState("");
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
        const blocker = createBlocker({ fromWarehouseId: from, toWarehouseId: to, lines });
        setError(blocker);
        if (blocker) return;
        try {
          const created = await action.mutateAsync({
            kind: "create",
            fromWarehouseId: from!,
            toWarehouseId: to!,
            reason,
            lines: lines.map(({ productVariantId, quantity }) => ({ productVariantId, quantity })),
          });
          onCreated(created.transferId);
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <p className="font-semibold">Phiếu điều chuyển mới</p>
      <div className="grid gap-3 sm:grid-cols-2">
        {(["Kho đi", "Kho đến"] as const).map((label, index) => (
          <label key={label} className="space-y-1">
            <span className="block font-medium">{label}</span>
            <Select
              value={(index === 0 ? from : to) ?? ""}
              onChange={(e) => (index === 0 ? setFrom : setTo)(Number(e.target.value) || null)}
            >
              <option value="">Chọn kho</option>
              {warehouses.data?.map((w) => (
                <option key={w.warehouseID} value={w.warehouseID}>
                  {w.warehouseName}
                </option>
              ))}
            </Select>
          </label>
        ))}
      </div>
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
              <span className="min-w-0 flex-1 truncate">{line.label}</span>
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
      <Input
        aria-label="Lý do điều chuyển"
        placeholder="Lý do (vd. kho HCM sắp hết)"
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      <Button type="submit" loading={action.isPending}>
        Tạo phiếu (chờ duyệt)
      </Button>
    </form>
  );
}

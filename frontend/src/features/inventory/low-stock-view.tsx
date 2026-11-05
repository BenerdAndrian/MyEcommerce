"use client";

import { BellOff, BellRing, PackagePlus, Pencil, Trash2 } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime } from "@/lib/format";
import { lookupVariant } from "./inventory-api";
import {
  useLowStock,
  useMyLowStockAlerts,
  useReorderPointAction,
  useReorderPoints,
  useSetMyLowStockAlerts,
} from "./replenishment-api";
import {
  MIN_SOURCE_LABEL,
  canEditReorderPoint,
  reorderPointBlocker,
  type LowStockItem,
  type ReorderPoint,
} from "./replenishment-rules";

// Hàng sắp hết của một kho (còn bán được ≤ ngưỡng) + ngưỡng tồn tối thiểu (riêng kho / mọi kho, theo phiên bản /
// sản phẩm) + công tắc nhắc hàng chạm ngưỡng của chính mình. Nhân viên kho đặt ngưỡng riêng kho mình; mọi kho chỉ Admin.
export function LowStockView() {
  const { user } = useSession();
  const isAdmin = user ? hasRole(user.roles, "Admin") : false;
  const warehouses = useMyWarehouses(user !== null);
  const [warehouseId, setWarehouseId] = useState<number | null>(null);
  const selected = warehouseId ?? warehouses.data?.[0]?.warehouseId ?? null;
  const low = useLowStock(selected);
  const points = useReorderPoints(selected);
  const pointAction = useReorderPointAction();
  const [editing, setEditing] = useState<LowStockItem | null>(null);
  const myWarehouseIds = (warehouses.data ?? []).map((w) => w.warehouseId);

  const columns: Column<LowStockItem>[] = [
    {
      key: "product",
      header: "Hàng",
      cell: (row) => (
        <div>
          <p className="font-medium">{row.productName}</p>
          <p className="font-mono text-xs text-muted-foreground">{row.sku}</p>
        </div>
      ),
    },
    {
      key: "available",
      header: "Còn bán",
      align: "right",
      cell: (row) => (
        <span className={row.available <= 0 ? "font-semibold text-danger tabular-nums" : "tabular-nums"}>
          {row.available}
        </span>
      ),
    },
    { key: "onHand", header: "Có / giữ", align: "right", cell: (row) => `${row.onHand} / ${row.reserved}` },
    { key: "incoming", header: "Đang về", align: "right", cell: (row) => row.incomingQuantity || "—" },
    {
      key: "min",
      header: "Ngưỡng",
      cell: (row) => (
        <div>
          <p className="tabular-nums">{row.minQuantity}</p>
          <p className="text-xs text-muted-foreground">{MIN_SOURCE_LABEL[row.minSource] ?? row.minSource}</p>
        </div>
      ),
    },
    {
      key: "actions",
      header: "",
      align: "right",
      cell: (row) => (
        <Button variant="ghost" size="sm" onClick={() => setEditing(row)}>
          <Pencil /> Đặt ngưỡng
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-end gap-3">
        {(warehouses.data?.length ?? 0) > 1 ? (
          <Select
            aria-label="Kho"
            className="w-56"
            value={selected ?? ""}
            onChange={(e) => setWarehouseId(Number(e.target.value) || null)}
          >
            {warehouses.data?.map((w) => (
              <option key={w.warehouseId} value={w.warehouseId}>
                {w.warehouseName}
              </option>
            ))}
          </Select>
        ) : null}
        {selected ? (
          <Button asChild className="ml-auto">
            <Link href={`/admin/replenishment?new=1&warehouseId=${selected}`}>
              <PackagePlus /> Xin bổ sung hàng
            </Link>
          </Button>
        ) : null}
      </div>
      {warehouses.data?.length === 0 ? <Alert tone="warning" title="Bạn chưa được phân công kho nào" /> : null}
      <AlertToggle />

      <section className="space-y-3">
        <h2 className="text-lg font-semibold">Hàng sắp hết</h2>
        {low.isError ? <Alert tone="danger" title={errorMessage(low.error)} /> : null}
        <DataTable
          columns={columns}
          rows={low.data}
          rowKey={(row) => `${row.warehouseId}-${row.productVariantId}`}
          isLoading={low.isPending && selected !== null}
          emptyTitle="Không có hàng nào dưới ngưỡng tồn"
        />
        {editing && selected ? (
          <ThresholdForm
            key={editing.productVariantId}
            title={`${editing.productName} · ${editing.sku}`}
            initial={editing.minQuantity}
            isAdmin={isAdmin}
            pending={pointAction.isPending}
            onCancel={() => setEditing(null)}
            onSave={async (minQuantity, allWarehouses) => {
              await pointAction.mutateAsync({
                kind: "upsert",
                warehouseId: allWarehouses ? null : selected,
                productVariantId: editing.productVariantId,
                minQuantity,
              });
              setEditing(null);
            }}
          />
        ) : null}
      </section>

      <section className="space-y-3">
        <h2 className="text-lg font-semibold">Ngưỡng tồn đã đặt</h2>
        <p className="text-sm text-muted-foreground">
          Thứ tự áp dụng: riêng kho theo phiên bản → mọi kho theo phiên bản → riêng kho theo sản phẩm → mọi kho theo sản
          phẩm → mặc định hệ thống. Ngưỡng 0 = không nhắc mục này.
        </p>
        {selected ? (
          <AddThreshold
            isAdmin={isAdmin}
            pending={pointAction.isPending}
            onSave={(input) =>
              pointAction.mutateAsync({ kind: "upsert", ...input, warehouseId: input.allWarehouses ? null : selected })
            }
          />
        ) : null}
        {points.isError ? <Alert tone="danger" title={errorMessage(points.error)} /> : null}
        <PointsTable
          points={points.data ?? []}
          canEdit={(p) => canEditReorderPoint(p, { isAdmin, warehouseIds: myWarehouseIds })}
          pending={pointAction.isPending}
          onDelete={(id) => pointAction.mutateAsync({ kind: "delete", id })}
        />
      </section>
    </div>
  );
}

function AlertToggle() {
  const alerts = useMyLowStockAlerts();
  const setAlerts = useSetMyLowStockAlerts();
  if (!alerts.data) return null;
  const { enabled, systemEnabled } = alerts.data;
  return (
    <div className="flex flex-wrap items-center gap-3 rounded-2xl border border-border bg-card p-4 text-sm">
      {enabled ? <BellRing className="size-4" /> : <BellOff className="size-4" />}
      <span className="flex-1">
        {systemEnabled
          ? enabled
            ? "Bạn đang nhận thông báo mỗi ngày khi kho có hàng chạm ngưỡng."
            : "Bạn đã tắt thông báo hàng chạm ngưỡng."
          : "Hệ thống đang tắt thông báo hàng chạm ngưỡng (quản trị viên bật ở Cài đặt kinh doanh)."}
      </span>
      <Button variant="outline" size="sm" loading={setAlerts.isPending} onClick={() => setAlerts.mutate(!enabled)}>
        {enabled ? "Tắt thông báo cho tôi" : "Bật thông báo cho tôi"}
      </Button>
    </div>
  );
}

function ThresholdForm({
  title,
  initial,
  isAdmin,
  pending,
  onSave,
  onCancel,
}: {
  title: string;
  initial: number;
  isAdmin: boolean;
  pending: boolean;
  onSave: (minQuantity: number, allWarehouses: boolean) => Promise<unknown>;
  onCancel?: () => void;
}) {
  const [value, setValue] = useState(String(initial));
  const [allWarehouses, setAllWarehouses] = useState(false);
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-4 text-sm"
      onSubmit={async (e) => {
        e.preventDefault();
        const minQuantity = Number(value);
        const blocker = reorderPointBlocker({ minQuantity, allWarehouses, isAdmin });
        setError(blocker);
        if (blocker) return;
        try {
          await onSave(minQuantity, allWarehouses);
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <p className="font-medium">Ngưỡng tồn tối thiểu · {title}</p>
      <div className="flex flex-wrap items-center gap-3">
        <Input
          aria-label="Ngưỡng tồn tối thiểu"
          inputMode="numeric"
          className="w-32 text-right"
          value={value}
          onChange={(e) => setValue(e.target.value.replace(/\D/g, ""))}
        />
        {isAdmin ? (
          <label className="flex items-center gap-2">
            <input type="checkbox" checked={allWarehouses} onChange={(e) => setAllWarehouses(e.target.checked)} />
            Áp cho mọi kho
          </label>
        ) : null}
      </div>
      {error ? (
        <p role="alert" className="text-danger">
          {error}
        </p>
      ) : null}
      <div className="flex gap-2">
        <Button type="submit" loading={pending}>
          Lưu ngưỡng
        </Button>
        {onCancel ? (
          <Button type="button" variant="ghost" onClick={onCancel}>
            Thôi
          </Button>
        ) : null}
      </div>
    </form>
  );
}

// Thêm ngưỡng cho hàng chưa dưới ngưỡng: quét mã → theo phiên bản hoặc cả sản phẩm
function AddThreshold({
  isAdmin,
  pending,
  onSave,
}: {
  isAdmin: boolean;
  pending: boolean;
  onSave: (input: {
    productVariantId?: number;
    productId?: number;
    minQuantity: number;
    allWarehouses: boolean;
  }) => Promise<unknown>;
}) {
  const [code, setCode] = useState("");
  const [found, setFound] = useState<{ variantId: number; productId: number; label: string } | null>(null);
  const [byProduct, setByProduct] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (found)
    return (
      <div className="space-y-2">
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={byProduct} onChange={(e) => setByProduct(e.target.checked)} />
          Áp cho mọi phiên bản của sản phẩm này
        </label>
        <ThresholdForm
          title={found.label}
          initial={0}
          isAdmin={isAdmin}
          pending={pending}
          onCancel={() => setFound(null)}
          onSave={async (minQuantity, allWarehouses) => {
            await onSave({
              ...(byProduct ? { productId: found.productId } : { productVariantId: found.variantId }),
              minQuantity,
              allWarehouses,
            });
            setFound(null);
            setCode("");
          }}
        />
      </div>
    );

  return (
    <form
      className="flex flex-wrap gap-2"
      onSubmit={async (e) => {
        e.preventDefault();
        if (!code.trim()) return;
        setError(null);
        try {
          const v = await lookupVariant(code.trim());
          setFound({ variantId: v.productVariantId, productId: v.productId, label: `${v.productName} · ${v.sku}` });
        } catch (ex) {
          setError(errorMessage(ex));
        }
      }}
    >
      <Input
        aria-label="Mã vạch / SKU để đặt ngưỡng"
        placeholder="Quét mã / nhập SKU để đặt ngưỡng"
        className="max-w-xs"
        value={code}
        onChange={(e) => setCode(e.target.value)}
      />
      <Button type="submit" variant="outline">
        Đặt ngưỡng
      </Button>
      {error ? (
        <p role="alert" className="w-full text-sm text-danger">
          {error}
        </p>
      ) : null}
    </form>
  );
}

function PointsTable({
  points,
  canEdit,
  pending,
  onDelete,
}: {
  points: ReorderPoint[];
  canEdit: (p: ReorderPoint) => boolean;
  pending: boolean;
  onDelete: (id: number) => Promise<unknown>;
}) {
  if (points.length === 0) return <p className="text-sm text-muted-foreground">Chưa đặt ngưỡng riêng nào.</p>;
  return (
    <ul className="divide-y divide-border rounded-2xl border border-border bg-card text-sm">
      {points.map((p) => (
        <li key={p.reorderPointId} className="flex flex-wrap items-center gap-3 p-3">
          <div className="min-w-0 flex-1">
            <p className="font-medium">
              {p.productName ?? "—"}
              {p.sku ? <span className="ml-2 font-mono text-xs text-muted-foreground">{p.sku}</span> : null}
            </p>
            <p className="text-xs text-muted-foreground">
              {p.warehouseId === null ? "Mọi kho" : (p.warehouseName ?? `Kho #${p.warehouseId}`)} ·{" "}
              {p.productVariantId !== null ? "theo phiên bản" : "theo sản phẩm"} · sửa {formatDateTime(p.updatedAt)}
            </p>
          </div>
          {p.minQuantity === 0 ? <Badge tone="neutral">Không nhắc</Badge> : null}
          <span className="font-semibold tabular-nums">{p.minQuantity}</span>
          {canEdit(p) ? (
            <ConfirmButton
              loading={pending}
              confirmLabel="Xóa ngưỡng (về ngưỡng cấp trên)"
              onConfirm={() => void onDelete(p.reorderPointId)}
            >
              <Trash2 />
            </ConfirmButton>
          ) : null}
        </li>
      ))}
    </ul>
  );
}

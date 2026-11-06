"use client";

import { PackagePlus, ScanLine } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Label, Select, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { hasRole } from "@/lib/auth/roles";
import { errorMessage } from "@/lib/api/errors";
import { formatNumber } from "@/lib/format";
import {
  ADJUST_REASON_MAX,
  MANUAL_SOURCES,
  OTHER_SOURCE,
  lookupVariant,
  useAdjustReasons,
  useMyStock,
  useStockAction,
  useWarehouseStock,
  type StockRow,
  type VariantLookup,
} from "./inventory-api";

// Tồn kho: chọn kho → bảng tồn (có / giữ cho đơn / còn bán / hết hạn), lọc theo SKU / tên.
// Admin: mọi kho, nhập hàng tay theo mã quét, điều chỉnh từng dòng (bắt buộc lý do). Hàng theo PO nhập ở màn mua hàng.
// Nhân viên kho: chỉ xem kho được phân công (backend tự lọc), không nhập / điều chỉnh.
export function InventoryView() {
  const { user } = useSession();
  const isAdmin = user !== null && hasRole(user.roles, "Admin");
  // Kho chọn được: Admin mọi kho, nhân viên kho được phân công (kể cả kho chưa có dòng tồn nào)
  const myWarehouses = useMyWarehouses(user !== null);
  const myStock = useMyStock(user !== null && !isAdmin);
  const warehouseOptions = (myWarehouses.data ?? []).map((w) => ({ id: w.warehouseId, name: w.warehouseName }));
  const [warehouseId, setWarehouseId] = useState<number | null>(null);
  const selected = warehouseId ?? warehouseOptions[0]?.id ?? null;
  const adminStock = useWarehouseStock(isAdmin ? selected : null);
  const stock = isAdmin
    ? adminStock
    : { ...myStock, data: myStock.data?.filter((row) => row.warehouseID === selected) };
  const [filter, setFilter] = useState("");
  const [adjusting, setAdjusting] = useState<StockRow | null>(null);
  const [receiving, setReceiving] = useState(false);

  const text = filter.trim().toLowerCase();
  const rows = (stock.data ?? []).filter(
    (row) =>
      !text ||
      row.productVariantName.toLowerCase().includes(text) ||
      row.productName.toLowerCase().includes(text) ||
      (row.variantLabel ?? "").toLowerCase().includes(text),
  );

  const allColumns: Column<StockRow>[] = [
    {
      key: "product",
      header: "Hàng",
      cell: (row) => (
        <div className="min-w-48">
          {/* Mở chi tiết tồn của đúng phiên bản trong kho này (lịch sử nhập / xuất), không phải trang sản phẩm */}
          <Link href={`/admin/inventory/${row.stockID}`} className="font-medium hover:underline">
            {row.productName || "—"}
          </Link>
          {row.variantLabel ? <p className="text-sm">{row.variantLabel}</p> : null}
          <p className="font-mono text-xs text-muted-foreground">{row.productVariantName}</p>
        </div>
      ),
    },
    { key: "onHand", header: "Có trong kho", align: "right", cell: (row) => formatNumber(row.onHand) },
    { key: "reserved", header: "Giữ cho đơn", align: "right", cell: (row) => formatNumber(row.reservedQuantity) },
    {
      key: "available",
      header: "Còn bán",
      align: "right",
      cell: (row) => (
        <span className={row.usableAvailable <= 0 ? "font-semibold text-danger" : "font-semibold"}>
          {formatNumber(row.usableAvailable)}
        </span>
      ),
    },
    {
      key: "expired",
      header: "Hết hạn",
      align: "right",
      cell: (row) => (row.expired > 0 ? <Badge tone="warning">{formatNumber(row.expired)}</Badge> : "—"),
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      cell: (row) => (
        <Button
          variant="outline"
          size="sm"
          onClick={() => {
            setReceiving(false);
            setAdjusting(row);
          }}
        >
          Điều chỉnh
        </Button>
      ),
    },
  ];

  const columns = isAdmin ? allColumns : allColumns.filter((column) => column.key !== "actions");

  return (
    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[1fr_400px]">
      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <Select
            aria-label="Kho"
            className="w-60"
            value={selected ?? ""}
            onChange={(event) => {
              setWarehouseId(Number(event.target.value));
              setAdjusting(null);
            }}
          >
            {warehouseOptions.map((warehouse) => (
              <option key={warehouse.id} value={warehouse.id}>
                {warehouse.name}
              </option>
            ))}
          </Select>
          <Input
            aria-label="Lọc theo SKU hoặc tên"
            placeholder="Lọc theo SKU hoặc tên"
            className="max-w-xs"
            value={filter}
            onChange={(event) => setFilter(event.target.value)}
          />
          {isAdmin ? (
            <Button
              onClick={() => {
                setAdjusting(null);
                setReceiving(true);
              }}
            >
              <PackagePlus /> Nhập hàng
            </Button>
          ) : null}
        </div>
        {stock.isError ? <Alert tone="danger" title={errorMessage(stock.error)} /> : null}
        <DataTable
          columns={columns}
          rows={stock.data ? rows : undefined}
          rowKey={(row) => row.stockID}
          isLoading={stock.isPending && selected !== null}
          emptyTitle="Kho chưa có hàng"
        />
      </div>
      {selected !== null && receiving ? (
        <ReceiveForm key={`receive-${selected}`} warehouseId={selected} onDone={() => setReceiving(false)} />
      ) : null}
      {selected !== null && adjusting ? (
        <AdjustForm key={adjusting.stockID} warehouseId={selected} row={adjusting} onDone={() => setAdjusting(null)} />
      ) : null}
    </div>
  );
}

function ReceiveForm({ warehouseId, onDone }: { warehouseId: number; onDone: () => void }) {
  const action = useStockAction(warehouseId);
  const [code, setCode] = useState("");
  const [variant, setVariant] = useState<VariantLookup | null>(null);
  const [quantity, setQuantity] = useState("");
  const [source, setSource] = useState<number>(MANUAL_SOURCES[0].value);
  const [note, setNote] = useState("");
  const [unitCost, setUnitCost] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [looking, setLooking] = useState(false);
  const [done, setDone] = useState<string | null>(null);

  return (
    <Card className="xl:sticky xl:top-6">
      <CardHeader>
        <CardTitle>Nhập hàng</CardTitle>
        <CardDescription>
          Quét / nhập mã vạch hoặc SKU. Giá nhập (không VAT) cập nhật giá vốn bình quân.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {error ? <Alert tone="danger" title={error} /> : null}
        {done ? <Alert tone="success" title={done} /> : null}
        <form
          className="flex gap-2"
          onSubmit={async (event) => {
            event.preventDefault();
            if (!code.trim()) return;
            setError(null);
            setLooking(true);
            try {
              setVariant(await lookupVariant(code.trim()));
            } catch (e) {
              setVariant(null);
              setError(errorMessage(e));
            } finally {
              setLooking(false);
            }
          }}
        >
          <Input
            aria-label="Mã hàng"
            placeholder="Mã vạch / SKU"
            value={code}
            onChange={(e) => setCode(e.target.value)}
            autoFocus
          />
          <Button type="submit" variant="outline" loading={looking}>
            <ScanLine /> Tìm
          </Button>
        </form>
        {variant ? (
          <form
            className="space-y-3"
            noValidate
            onSubmit={async (event) => {
              event.preventDefault();
              setError(null);
              setDone(null);
              const qty = Number(quantity);
              if (!Number.isInteger(qty) || qty < 1) return setError("Số lượng nhập là số nguyên ≥ 1.");
              if (source === OTHER_SOURCE && !note.trim()) return setError("Nguồn “Khác” cần ghi chú.");
              const cost = unitCost.trim() === "" ? null : Number(unitCost);
              if (cost !== null && !(cost >= 0)) return setError("Giá nhập không được âm.");
              try {
                await action.mutateAsync({
                  kind: "receive",
                  variantId: variant.productVariantId,
                  quantity: qty,
                  sourceType: source,
                  note: note.trim() || null,
                  unitCost: cost,
                });
                setDone(`Đã nhập ${qty} × ${variant.sku}.`);
                setVariant(null);
                setCode("");
                setQuantity("");
                setNote("");
                setUnitCost("");
              } catch (e) {
                setError(errorMessage(e));
              }
            }}
          >
            <div className="rounded-xl bg-muted/50 p-3 text-sm">
              <p className="font-medium">{variant.productName}</p>
              <p className="text-muted-foreground">
                {variant.sku}
                {variant.optionValues.length
                  ? ` · ${variant.optionValues.map((v) => v.optionValueName).join(" / ")}`
                  : ""}
              </p>
              {variant.isActive ? null : <Badge tone="warning">Đang ngừng bán</Badge>}
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1.5">
                <Label htmlFor="rcv-qty">Số lượng</Label>
                <Input
                  id="rcv-qty"
                  type="number"
                  min={1}
                  value={quantity}
                  onChange={(e) => setQuantity(e.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="rcv-cost">Giá nhập / cái</Label>
                <Input
                  id="rcv-cost"
                  type="number"
                  min={0}
                  value={unitCost}
                  onChange={(e) => setUnitCost(e.target.value)}
                />
              </div>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rcv-source">Nguồn hàng</Label>
              <Select id="rcv-source" value={source} onChange={(e) => setSource(Number(e.target.value))}>
                {MANUAL_SOURCES.map((item) => (
                  <option key={item.value} value={item.value}>
                    {item.label}
                  </option>
                ))}
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rcv-note">Ghi chú</Label>
              <Textarea id="rcv-note" maxLength={255} value={note} onChange={(e) => setNote(e.target.value)} />
            </div>
            <Button type="submit" loading={action.isPending}>
              Nhập kho
            </Button>
          </form>
        ) : null}
        <Button variant="ghost" onClick={onDone}>
          Đóng
        </Button>
      </CardContent>
    </Card>
  );
}

function AdjustForm({ warehouseId, row, onDone }: { warehouseId: number; row: StockRow; onDone: () => void }) {
  const action = useStockAction(warehouseId);
  const reasons = useAdjustReasons();
  const [delta, setDelta] = useState("");
  const [templateId, setTemplateId] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const change = Number(delta);
  const next = Number.isInteger(change) ? row.onHand + change : null;

  return (
    <Card className="xl:sticky xl:top-6">
      <CardHeader>
        <CardTitle>
          Điều chỉnh {row.variantLabel ? `${row.productName} — ${row.variantLabel}` : row.productVariantName}
        </CardTitle>
        <CardDescription>
          Số dương = thêm, số âm = bớt (hỏng, mất, kiểm kê lệch). Không được thấp hơn số đang giữ cho đơn (
          {formatNumber(row.reservedQuantity)}).
        </CardDescription>
      </CardHeader>
      <CardContent>
        <form
          className="space-y-3"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            setError(null);
            if (!Number.isInteger(change) || change === 0) return setError("Nhập số nguyên khác 0.");
            if (next !== null && next < row.reservedQuantity)
              return setError("Không thể giảm thấp hơn số đang giữ cho đơn.");
            if (!templateId && !reason.trim()) return setError("Chọn hoặc nhập lý do điều chỉnh.");
            try {
              await action.mutateAsync({
                kind: "adjust",
                variantId: row.productVariantID,
                delta: change,
                reasonTemplateId: templateId ? Number(templateId) : null,
                reason: reason.trim() || null,
              });
              onDone();
            } catch (e) {
              setError(errorMessage(e));
            }
          }}
        >
          {error ? <Alert tone="danger" title={error} /> : null}
          <div className="space-y-1.5">
            <Label htmlFor="adj-delta">Thay đổi</Label>
            <Input id="adj-delta" type="number" value={delta} onChange={(e) => setDelta(e.target.value)} />
            <p className="text-xs text-muted-foreground">
              Có trong kho: {formatNumber(row.onHand)}
              {next !== null && delta.trim() !== "" ? ` → ${formatNumber(next)}` : ""}
            </p>
          </div>
          {reasons.data && reasons.data.length > 0 ? (
            <div className="space-y-1.5">
              <Label htmlFor="adj-template">Mẫu lý do</Label>
              <Select id="adj-template" value={templateId} onChange={(e) => setTemplateId(e.target.value)}>
                <option value="">— Không dùng mẫu —</option>
                {reasons.data.map((item) => (
                  <option key={item.reasonTemplateId} value={item.reasonTemplateId}>
                    {item.title}
                  </option>
                ))}
              </Select>
            </div>
          ) : null}
          <div className="space-y-1.5">
            <Label htmlFor="adj-reason">Lý do</Label>
            <Input
              id="adj-reason"
              maxLength={ADJUST_REASON_MAX}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          </div>
          <div className="flex gap-2">
            <Button type="submit" loading={action.isPending}>
              Lưu điều chỉnh
            </Button>
            <Button type="button" variant="ghost" onClick={onDone}>
              Hủy
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  );
}

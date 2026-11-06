"use client";

import { ArrowLeft } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";
import { hasRole } from "@/lib/auth/roles";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney, formatNumber } from "@/lib/format";
import { useStock, useStockMovements, useVariantStocks, type StockMovement, type StockRow } from "./inventory-api";
import { MOVEMENT_TYPE_LABEL, SOURCE_LABEL, formatDelta, movementEffect, stockTitle } from "./stock-movement-rules";

const PAGE = 50;

// Chi tiết một dòng tồn (một phiên bản trong một kho): số tồn, cùng phiên bản ở các kho khác, lịch sử nhập / xuất.
// Nhân viên kho chỉ mở được dòng của kho mình (backend 403); Admin thêm link sang trang sửa sản phẩm.
export function StockDetail({ stockId }: { stockId: number }) {
  const { user } = useSession();
  const isAdmin = user !== null && hasRole(user.roles, "Admin");
  const stock = useStock(stockId);
  const [take, setTake] = useState(PAGE);
  const movements = useStockMovements(stockId, take);
  const others = useVariantStocks(stock.data?.productVariantID ?? null);

  if (stock.isPending) return <Skeleton className="h-96" />;
  if (stock.isError) return <Alert tone="danger" title={errorMessage(stock.error)} />;
  const row = stock.data;

  const columns: Column<StockMovement>[] = [
    {
      key: "at",
      header: "Thời gian",
      cell: (m) => <span className="whitespace-nowrap">{formatDateTime(m.createdAt)}</span>,
    },
    { key: "type", header: "Loại", cell: (m) => MOVEMENT_TYPE_LABEL[m.type] ?? `Loại ${m.type}` },
    {
      key: "qty",
      header: "Thay đổi",
      align: "right",
      cell: (m) => {
        const effect = movementEffect(m.type, m.quantity);
        return (
          <span
            className={cn("font-semibold tabular-nums", effect.delta < 0 && effect.field === "onHand" && "text-danger")}
          >
            {formatDelta(effect.delta)}
            {effect.field === "reserved" ? <span className="font-normal text-muted-foreground"> giữ</span> : null}
          </span>
        );
      },
    },
    {
      key: "detail",
      header: "Chi tiết",
      cell: (m) => (
        <div className="space-y-0.5 text-sm">
          {m.reason ? <p>{m.reason}</p> : null}
          <p className="text-xs text-muted-foreground">
            {[
              m.sourceType > 0 && m.type === 0 ? SOURCE_LABEL[m.sourceType] : null,
              m.unitCost !== null ? `giá vốn ${formatMoney(m.unitCost)}` : null,
            ]
              .filter(Boolean)
              .join(" · ")}
          </p>
          <MovementLinks movement={m} isAdmin={isAdmin} />
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <Button asChild variant="ghost" size="sm">
        <Link href="/admin/inventory">
          <ArrowLeft /> Tồn kho
        </Link>
      </Button>

      <Card>
        <CardHeader>
          <CardTitle>{stockTitle(row)}</CardTitle>
          <CardDescription>
            SKU <span className="font-mono">{row.productVariantName}</span> · {row.warehouseName}
            {isAdmin ? (
              <>
                {" · "}
                <Link href={`/admin/products/${row.productId}`} className="underline underline-offset-4">
                  Sửa sản phẩm
                </Link>
              </>
            ) : null}
          </CardDescription>
        </CardHeader>
        <CardContent className="grid grid-cols-2 gap-4 sm:grid-cols-4">
          <Figure label="Có trong kho" value={row.onHand} />
          <Figure label="Giữ cho đơn" value={row.reservedQuantity} />
          <Figure label="Còn bán" value={row.usableAvailable} strong />
          <Figure label="Hết hạn" value={row.expired} />
        </CardContent>
      </Card>

      <OtherWarehouses current={row} rows={others.data ?? []} />

      <Card>
        <CardHeader>
          <CardTitle>Lịch sử nhập / xuất</CardTitle>
          <CardDescription>Mới nhất trước. Mỗi thay đổi tồn đều được ghi lại.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {movements.isError ? <Alert tone="danger" title={errorMessage(movements.error)} /> : null}
          <DataTable
            columns={columns}
            rows={movements.data}
            rowKey={(m) => m.id}
            isLoading={movements.isPending}
            emptyTitle="Chưa có thay đổi nào"
          />
          {movements.data && movements.data.length >= take && take < 200 ? (
            <Button variant="outline" size="sm" onClick={() => setTake((current) => Math.min(current + PAGE * 3, 200))}>
              Xem thêm
            </Button>
          ) : null}
        </CardContent>
      </Card>
    </div>
  );
}

function Figure({ label, value, strong }: { label: string; value: number; strong?: boolean }) {
  return (
    <div className="space-y-1">
      <p className="text-xs text-muted-foreground">{label}</p>
      <p className={cn("text-2xl tabular-nums", strong && "font-semibold", strong && value <= 0 && "text-danger")}>
        {formatNumber(value)}
      </p>
    </div>
  );
}

// Cùng phiên bản ở các kho khác (Admin thấy mọi kho, nhân viên chỉ kho được phân công)
function OtherWarehouses({ current, rows }: { current: StockRow; rows: StockRow[] }) {
  const others = rows.filter((item) => item.stockID !== current.stockID);
  if (others.length === 0) return null;
  return (
    <Card>
      <CardHeader>
        <CardTitle>Phiên bản này ở kho khác</CardTitle>
      </CardHeader>
      <CardContent>
        <ul className="divide-y divide-border">
          {others.map((item) => (
            <li key={item.stockID} className="flex items-center justify-between gap-3 py-2 text-sm">
              <Link href={`/admin/inventory/${item.stockID}`} className="font-medium hover:underline">
                {item.warehouseName}
              </Link>
              <span className="tabular-nums text-muted-foreground">
                Có {formatNumber(item.onHand)} · Giữ {formatNumber(item.reservedQuantity)} ·{" "}
                <span className={item.usableAvailable <= 0 ? "text-danger" : "font-semibold text-foreground"}>
                  Còn bán {formatNumber(item.usableAvailable)}
                </span>
              </span>
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  );
}

// Chứng từ gốc của dòng: đơn hàng / phiếu điều chuyển / phiếu kiểm kê (mở được trên màn quản trị)
function MovementLinks({ movement, isAdmin }: { movement: StockMovement; isAdmin: boolean }) {
  const links = [
    movement.orderId && isAdmin
      ? { href: `/admin/orders/${movement.orderId}`, label: `Đơn #${movement.orderId}` }
      : null,
    movement.stockTransferId
      ? { href: `/admin/transfers/${movement.stockTransferId}`, label: `Phiếu chuyển #${movement.stockTransferId}` }
      : null,
    movement.stocktakeId
      ? { href: `/admin/stocktakes/${movement.stocktakeId}`, label: `Phiếu kiểm kê #${movement.stocktakeId}` }
      : null,
  ].filter((item): item is { href: string; label: string } => item !== null);
  if (links.length === 0) return movement.orderId ? <Badge>Đơn #{movement.orderId}</Badge> : null;
  return (
    <p className="flex flex-wrap gap-2 text-xs">
      {links.map((link) => (
        <Link key={link.href} href={link.href} className="underline underline-offset-4">
          {link.label}
        </Link>
      ))}
    </p>
  );
}

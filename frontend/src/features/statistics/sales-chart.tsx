"use client";

import { useState } from "react";
import { cn } from "@/lib/cn";
import { formatMoney } from "@/lib/format";
import type { SalesSeries } from "./statistics-api";
import { compactMoney, niceScale, periodLabel } from "./statistics-rules";

// Biểu đồ cột doanh thu thuần theo kỳ (một chuỗi → một màu, không cần chú giải; tiêu đề nêu tên chuỗi).
// Cột mảnh, đầu cột bo 4px, khe 2px giữa các cột, lưới mờ; rê chuột / chạm vào cột → hộp số liệu của kỳ đó;
// ngày hoàn tiền nhiều hơn thu (doanh thu thuần âm) vẽ xuống dưới đường 0. Có bảng số liệu thay thế.
const HEIGHT = 240;
const PAD = { top: 12, right: 8, bottom: 28, left: 56 };
const WIDTH = 720;

export function SalesChart({ series }: { series: SalesSeries }) {
  const [active, setActive] = useState<number | null>(null);
  const [asTable, setAsTable] = useState(false);
  const points = series.points;
  const scale = niceScale(points.map((p) => p.netRevenue));
  const plotW = WIDTH - PAD.left - PAD.right;
  const plotH = HEIGHT - PAD.top - PAD.bottom;
  const y = (v: number) => PAD.top + ((scale.max - v) / (scale.max - scale.min)) * plotH;
  const slot = plotW / Math.max(points.length, 1);
  const barW = Math.max(2, Math.min(28, slot - 2));
  const ticks: number[] = [];
  for (let v = scale.min; v <= scale.max + scale.step / 2; v += scale.step) ticks.push(v);
  // Nhãn kỳ thưa ra khi nhiều cột (tối đa ~10 nhãn)
  const labelEvery = Math.ceil(points.length / 10);
  const current = active === null ? null : points[active];

  return (
    <div className="space-y-3">
      <div className="flex items-center justify-between gap-3">
        <h2 className="text-lg font-semibold">
          Doanh thu thuần theo {series.groupBy === "day" ? "ngày" : series.groupBy === "week" ? "tuần" : "tháng"}
        </h2>
        <button
          type="button"
          onClick={() => setAsTable(!asTable)}
          className="text-xs font-semibold underline-offset-4 hover:underline"
        >
          {asTable ? "Xem biểu đồ" : "Xem dạng bảng"}
        </button>
      </div>

      {asTable ? (
        <div className="max-h-80 overflow-auto">
          <table className="w-full text-sm">
            <thead className="sticky top-0 bg-card text-left text-xs text-muted-foreground">
              <tr>
                <th className="py-2 pr-3 font-medium">Kỳ</th>
                <th className="py-2 pr-3 text-right font-medium">Đơn đã trả</th>
                <th className="py-2 pr-3 text-right font-medium">Doanh thu gộp</th>
                <th className="py-2 pr-3 text-right font-medium">Hoàn tiền</th>
                <th className="py-2 text-right font-medium">Thuần</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border tabular-nums">
              {points.map((p) => (
                <tr key={p.periodStart}>
                  <td className="py-1.5 pr-3">{periodLabel(p.periodStart, series.groupBy)}</td>
                  <td className="py-1.5 pr-3 text-right">{p.paidOrders}</td>
                  <td className="py-1.5 pr-3 text-right">{formatMoney(p.grossRevenue, series.currency)}</td>
                  <td className="py-1.5 pr-3 text-right">{formatMoney(p.refunds, series.currency)}</td>
                  <td className="py-1.5 text-right font-semibold">{formatMoney(p.netRevenue, series.currency)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <div className="relative">
          <svg
            viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
            className="h-auto w-full"
            role="img"
            aria-label={`Doanh thu thuần ${points.length} kỳ, cao nhất ${compactMoney(Math.max(0, ...points.map((p) => p.netRevenue)))}`}
            onMouseLeave={() => setActive(null)}
          >
            {ticks.map((t) => (
              <g key={t}>
                <line
                  x1={PAD.left}
                  x2={WIDTH - PAD.right}
                  y1={y(t)}
                  y2={y(t)}
                  className={t === 0 ? "stroke-foreground/40" : "stroke-border"}
                  strokeWidth={1}
                />
                <text
                  x={PAD.left - 8}
                  y={y(t)}
                  dy="0.32em"
                  textAnchor="end"
                  className="fill-muted-foreground text-[11px]"
                >
                  {compactMoney(t)}
                </text>
              </g>
            ))}
            {points.map((p, i) => {
              const cx = PAD.left + slot * i + slot / 2;
              const top = y(Math.max(0, p.netRevenue));
              const h = Math.max(p.netRevenue === 0 ? 0 : 1, Math.abs(y(p.netRevenue) - y(0)));
              const r = Math.min(4, barW / 2, h);
              const negative = p.netRevenue < 0;
              // Đầu cột (phía xa đường 0) bo tròn, chân cột vuông tại đường 0
              const x0 = cx - barW / 2;
              const path = negative
                ? `M${x0},${top} h${barW} v${h - r} q0,${r} ${-r},${r} h${-(barW - 2 * r)} q${-r},0 ${-r},${-r} Z`
                : `M${x0},${top + h} v${-(h - r)} q0,${-r} ${r},${-r} h${barW - 2 * r} q${r},0 ${r},${r} v${h - r} Z`;
              return (
                <g key={p.periodStart}>
                  {h > 0 ? (
                    <path
                      d={path}
                      className={cn("fill-ink transition-opacity", active !== null && active !== i && "opacity-40")}
                    />
                  ) : null}
                  {i % labelEvery === 0 ? (
                    <text x={cx} y={HEIGHT - 8} textAnchor="middle" className="fill-muted-foreground text-[11px]">
                      {periodLabel(p.periodStart, series.groupBy)}
                    </text>
                  ) : null}
                  {/* Vùng bắt chuột rộng hơn cột */}
                  <rect
                    x={PAD.left + slot * i}
                    y={PAD.top}
                    width={slot}
                    height={plotH}
                    fill="transparent"
                    onMouseEnter={() => setActive(i)}
                    onClick={() => setActive(i)}
                  />
                </g>
              );
            })}
          </svg>
          {current && active !== null ? (
            <div
              role="status"
              className="pointer-events-none absolute top-2 z-10 w-52 -translate-x-1/2 space-y-1 rounded-xl border border-border bg-card p-3 text-xs shadow-lg"
              style={{
                left: `${Math.min(85, Math.max(15, ((PAD.left + slot * active + slot / 2) / WIDTH) * 100))}%`,
              }}
            >
              <p className="font-semibold">{periodLabel(current.periodStart, series.groupBy)}</p>
              <Row label="Doanh thu thuần" value={formatMoney(current.netRevenue, series.currency)} strong />
              <Row label="Doanh thu gộp" value={formatMoney(current.grossRevenue, series.currency)} />
              <Row label="Hoàn tiền" value={formatMoney(current.refunds, series.currency)} />
              <Row
                label="Đơn đã trả / tạo / hủy"
                value={`${current.paidOrders} / ${current.orders} / ${current.cancelledOrders}`}
              />
            </div>
          ) : null}
        </div>
      )}
    </div>
  );
}

function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <p className="flex justify-between gap-3">
      <span className="text-muted-foreground">{label}</span>
      <span className={cn("tabular-nums", strong && "font-semibold")}>{value}</span>
    </p>
  );
}

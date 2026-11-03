"use client";

import { Minus, Plus } from "lucide-react";
import { cn } from "@/lib/cn";

// Bộ tăng / giảm số lượng dùng chung (thêm vào giỏ, dòng trong giỏ). Giới hạn [min, max], khóa khi `disabled`.
export function QuantityStepper({
  value,
  onChange,
  min = 1,
  max = 99,
  disabled,
  size = "md",
}: {
  value: number;
  onChange: (value: number) => void;
  min?: number;
  max?: number;
  disabled?: boolean;
  size?: "sm" | "md";
}) {
  const button = cn("flex items-center justify-center disabled:opacity-30", size === "sm" ? "size-8" : "size-12");
  return (
    <div className="inline-flex items-center rounded-full border border-border bg-card">
      <button
        type="button"
        aria-label="Giảm số lượng"
        className={button}
        disabled={disabled || value <= min}
        onClick={() => onChange(Math.max(min, value - 1))}
      >
        <Minus className="size-4" />
      </button>
      <span className="w-8 text-center text-sm font-semibold tabular-nums" aria-live="polite">
        {value}
      </span>
      <button
        type="button"
        aria-label="Tăng số lượng"
        className={button}
        disabled={disabled || value >= max}
        onClick={() => onChange(Math.min(max, value + 1))}
      >
        <Plus className="size-4" />
      </button>
    </div>
  );
}

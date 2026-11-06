"use client";

import { useState } from "react";
import { cn } from "@/lib/cn";
import { formatMoney } from "@/lib/format";
import { useSelectedVariant } from "./selected-variant";
import type { ProductOption, ProductSummary, ProductVariant } from "./types";
import { initialSelection, isValueAvailable, resolveVariant, selectValue, type Selection } from "./variant-selection";

// Khối mua hàng: giá theo phiên bản đang chọn + các nhóm tùy chọn dạng chip.
// `children(variant)` cho phép nơi dùng gắn hành động (vd. thêm vào giỏ) với đúng biến thể đã chọn.
export function PurchasePanel({
  product,
  variants,
  options,
  children,
}: {
  product: ProductSummary;
  variants: ProductVariant[];
  options: ProductOption[];
  children?: (variant: ProductVariant | null) => React.ReactNode;
}) {
  const [selection, setSelection] = useState<Selection>(() =>
    initialSelection(variants, options, product.defaultVariantId),
  );
  const variant = resolveVariant(variants, options, selection);
  const shared = useSelectedVariant();
  const hasRange = product.maxPrice > product.minPrice;

  return (
    <div className="space-y-6">
      <div className="flex items-baseline gap-3">
        <p className="display text-3xl tabular-nums">
          {variant
            ? formatMoney(variant.price)
            : hasRange
              ? `${formatMoney(product.minPrice)} – ${formatMoney(product.maxPrice)}`
              : formatMoney(product.minPrice)}
        </p>
        {variant ? <span className="text-xs text-muted-foreground">Mã: {variant.sku}</span> : null}
      </div>

      {options.map((option) => (
        <fieldset key={option.productOptionID} className="space-y-3">
          <legend className="text-sm">
            <span className="font-semibold">{option.name}:</span>{" "}
            <span className="text-muted-foreground">
              {option.values.find((value) => value.optionValueID === selection[option.productOptionID])?.value ??
                "Chưa chọn"}
            </span>
          </legend>
          <div className="flex flex-wrap gap-2">
            {[...option.values]
              .sort((a, b) => a.sortOrder - b.sortOrder)
              .map((value) => {
                const selected = selection[option.productOptionID] === value.optionValueID;
                const available = isValueAvailable(variants, selection, option.productOptionID, value.optionValueID);
                return (
                  <button
                    key={value.optionValueID}
                    type="button"
                    aria-pressed={selected}
                    onClick={() => {
                      const next = selectValue(
                        variants,
                        options,
                        selection,
                        option.productOptionID,
                        value.optionValueID,
                      );
                      setSelection(next);
                      // Bộ ảnh đổi theo phiên bản vừa chọn (SelectedVariantProvider của trang sản phẩm)
                      shared?.setVariantId(resolveVariant(variants, options, next)?.productVariantID ?? null);
                    }}
                    className={cn(
                      "min-w-12 rounded-xl border px-4 py-2 text-sm font-medium transition-colors",
                      selected ? "border-ink bg-ink text-ink-foreground" : "border-border bg-card hover:border-ink",
                      !available && !selected && "border-dashed text-muted-foreground",
                    )}
                  >
                    {value.value}
                  </button>
                );
              })}
          </div>
        </fieldset>
      ))}

      {!variant && options.length > 0 ? (
        <p className="text-sm text-danger">Phiên bản này hiện không bán. Vui lòng chọn tổ hợp khác.</p>
      ) : null}

      {children?.(variant)}
    </div>
  );
}

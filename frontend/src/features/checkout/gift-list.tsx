import { Gift } from "lucide-react";
import { ProductImage } from "@/features/catalog/product-image";
import { cn } from "@/lib/cn";
import type { GiftedItem } from "./types";

// Quà tặng ở checkout: thẻ nhỏ có ảnh, tên + phiên bản, số lượng, khuyến mại đã tặng, nhãn "Miễn phí".
// Quà hết hàng vẫn hiện (mờ) kèm lý do để khách biết vì sao không có quà, đơn vẫn đặt được.
export function GiftList({ gifts, compact }: { gifts: GiftedItem[]; compact?: boolean }) {
  if (gifts.length === 0) return null;
  return (
    <ul className={cn("space-y-2", compact && "pl-2")} aria-label="Quà tặng kèm">
      {gifts.map((gift, index) => (
        <li
          key={`${gift.promotionId}-${gift.productVariantId}-${index}`}
          className={cn(
            "flex items-center gap-3 rounded-xl border border-dashed p-2",
            gift.isAvailable ? "border-success/50 bg-success/5" : "border-border bg-muted/40 opacity-70",
          )}
        >
          <div className="relative shrink-0">
            <ProductImage
              src={gift.primaryImageUrl}
              alt={gift.productName ?? "Quà tặng"}
              sizes="48px"
              className={cn("rounded-lg", compact ? "size-10" : "size-12")}
            />
            <span className="absolute -right-1.5 -top-1.5 grid size-5 place-items-center rounded-full bg-success text-white">
              <Gift className="size-3" aria-hidden />
            </span>
          </div>
          <div className="min-w-0 flex-1 text-xs">
            <p className="line-clamp-1 text-sm font-semibold text-foreground">
              {gift.productName ?? "Quà tặng"}
              {gift.variantLabel ? <span className="font-normal text-muted-foreground"> · {gift.variantLabel}</span> : null}
            </p>
            {gift.isAvailable ? (
              <p className="text-muted-foreground">
                {gift.promotionName ? `Quà từ ${gift.promotionName}` : "Quà tặng kèm"}
              </p>
            ) : (
              <p className="text-danger">{gift.note ?? "Quà tặng đã hết hàng."}</p>
            )}
          </div>
          <div className="shrink-0 text-right text-xs">
            <p className="font-semibold tabular-nums">× {gift.quantity}</p>
            {gift.isAvailable ? <p className="font-semibold text-success">Miễn phí</p> : null}
          </div>
        </li>
      ))}
    </ul>
  );
}

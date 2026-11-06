"use client";

import { useState } from "react";
import { cn } from "@/lib/cn";
import { ProductImage } from "./product-image";
import { useSelectedVariant } from "./selected-variant";
import type { ProductImage as ProductImageData } from "./types";
import { imageIndexForVariant } from "./variant-selection";

// Bộ ảnh trang chi tiết: ảnh lớn + dải ảnh nhỏ (dọc trên màn rộng, ngang trên điện thoại).
// Khách chọn phiên bản có ảnh riêng → nhảy sang ảnh đó; phiên bản chỉ có ảnh chung → giữ ảnh đang xem.
export function ProductGallery({ images, name }: { images: ProductImageData[]; name: string }) {
  const variantId = useSelectedVariant()?.variantId ?? null;
  const [active, setActive] = useState(() => imageIndexForVariant(images, variantId) ?? 0);
  // Đổi phiên bản → chỉnh ảnh ngay trong lần vẽ (mẫu "state theo prop" của React, không cần effect)
  const [shownFor, setShownFor] = useState(variantId);
  if (shownFor !== variantId) {
    setShownFor(variantId);
    const index = imageIndexForVariant(images, variantId);
    if (index !== null) setActive(index);
  }
  const current = images[active];

  return (
    <div className="flex flex-col-reverse gap-3 md:flex-row">
      {images.length > 1 ? (
        <ul className="flex gap-2 overflow-x-auto [scrollbar-width:none] md:w-20 md:flex-col">
          {images.map((image, index) => (
            <li key={image.productImageId} className="shrink-0">
              <button
                type="button"
                onClick={() => setActive(index)}
                aria-label={`Ảnh ${index + 1}`}
                aria-current={index === active}
                className={cn(
                  "block overflow-hidden rounded-xl border-2",
                  index === active ? "border-ink" : "border-transparent opacity-70 hover:opacity-100",
                )}
              >
                <ProductImage src={image.url} alt="" sizes="80px" className="size-16 md:size-20" />
              </button>
            </li>
          ))}
        </ul>
      ) : null}
      <ProductImage
        src={current?.url}
        alt={name}
        sizes="(min-width: 1024px) 50vw, 100vw"
        priority
        className="aspect-square flex-1 rounded-3xl"
      />
    </div>
  );
}

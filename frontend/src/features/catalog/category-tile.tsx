import { ArrowUpRight } from "lucide-react";
import Link from "next/link";
import { ProductImage } from "./product-image";
import type { Category } from "./types";

// Ô danh mục: ảnh (hoặc ô thay thế) với lớp phủ tối, tên in hoa góc dưới, nút mũi tên xanh chanh.
export function CategoryTile({ category }: { category: Category }) {
  return (
    <Link
      href={`/products?category=${category.categoryID}`}
      className="group relative block overflow-hidden rounded-2xl bg-ink"
    >
      <ProductImage
        src={category.imageUrl}
        alt={category.categoryName}
        sizes="(min-width: 1024px) 25vw, 50vw"
        className="aspect-[4/5] bg-ink/90 opacity-80 transition-opacity group-hover:opacity-100"
      />
      <div className="absolute inset-0 bg-gradient-to-t from-ink/80 via-ink/10 to-transparent" aria-hidden />
      <div className="absolute inset-x-4 bottom-4 flex items-end justify-between gap-3 text-ink-foreground">
        <div className="space-y-1">
          <p className="display text-xl">{category.categoryName}</p>
          {category.categoryDescription ? (
            <p className="line-clamp-1 text-xs text-ink-foreground/70">{category.categoryDescription}</p>
          ) : null}
        </div>
        <span className="flex size-9 shrink-0 items-center justify-center rounded-full bg-accent text-accent-foreground transition-transform group-hover:rotate-45">
          <ArrowUpRight className="size-4" />
        </span>
      </div>
    </Link>
  );
}

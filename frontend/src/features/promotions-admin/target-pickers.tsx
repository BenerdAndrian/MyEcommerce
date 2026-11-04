"use client";

import { Search } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { useAdminProducts } from "@/features/catalog-admin/product-admin-api";
import { useAdminCategories, useAdminTags } from "@/features/catalog-admin/taxonomy-api";
import { useProductVariants } from "@/features/catalog-admin/variant-api";
import { formatMoney } from "@/lib/format";
import type { TargetKind } from "./promotion-rules";

export type Picked = { id: number; productId: number | null; label: string };

// Chọn đối tượng khuyến mãi / quà tặng theo loại. Sản phẩm + phiên bản tìm theo tên (danh sách catalog quản trị).
export function TargetPicker({ kind, onPick }: { kind: TargetKind; onPick: (picked: Picked) => void }) {
  if (kind === "category") return <CategoryPicker onPick={onPick} />;
  if (kind === "tag") return <TagPicker onPick={onPick} />;
  return <ProductPicker withVariant={kind === "variant"} onPick={onPick} />;
}

function CategoryPicker({ onPick }: { onPick: (picked: Picked) => void }) {
  const categories = useAdminCategories();
  return (
    <Select
      aria-label="Chọn danh mục"
      value=""
      onChange={(e) => {
        const c = categories.data?.find((x) => x.categoryID === Number(e.target.value));
        if (c) onPick({ id: c.categoryID, productId: null, label: c.categoryName });
      }}
    >
      <option value="">— Chọn danh mục —</option>
      {(categories.data ?? []).map((c) => (
        <option key={c.categoryID} value={c.categoryID}>
          {c.categoryName}
        </option>
      ))}
    </Select>
  );
}

function TagPicker({ onPick }: { onPick: (picked: Picked) => void }) {
  const tags = useAdminTags();
  return (
    <Select
      aria-label="Chọn tag"
      value=""
      onChange={(e) => {
        const t = tags.data?.find((x) => x.tagId === Number(e.target.value));
        if (t) onPick({ id: t.tagId, productId: null, label: t.title ?? t.tagCode });
      }}
    >
      <option value="">— Chọn tag —</option>
      {(tags.data ?? []).map((t) => (
        <option key={t.tagId} value={t.tagId}>
          {t.title ?? t.tagCode}
        </option>
      ))}
    </Select>
  );
}

// withVariant: chọn sản phẩm rồi chọn một phiên bản của nó (quà tặng / đối tượng "một phiên bản")
export function ProductPicker({ withVariant, onPick }: { withVariant: boolean; onPick: (picked: Picked) => void }) {
  const [text, setText] = useState("");
  const [search, setSearch] = useState<string | undefined>(undefined);
  const [product, setProduct] = useState<{ id: number; name: string } | null>(null);
  const products = useAdminProducts({ search, status: "all", page: 1 });

  if (withVariant && product) {
    return <VariantSelect product={product} onBack={() => setProduct(null)} onPick={onPick} />;
  }
  return (
    <div className="space-y-2">
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault();
          setSearch(text.trim() || undefined);
        }}
      >
        <Input aria-label="Tìm sản phẩm" placeholder="Tên sản phẩm" value={text} onChange={(e) => setText(e.target.value)} />
        <Button type="submit" variant="outline" size="icon" aria-label="Tìm sản phẩm">
          <Search />
        </Button>
      </form>
      <Select
        aria-label="Chọn sản phẩm"
        value=""
        onChange={(e) => {
          const p = products.data?.items.find((x) => x.productID === Number(e.target.value));
          if (!p) return;
          if (withVariant) setProduct({ id: p.productID, name: p.productName });
          else onPick({ id: p.productID, productId: p.productID, label: p.productName });
        }}
      >
        <option value="">— Chọn sản phẩm ({products.data?.totalItems ?? 0}) —</option>
        {(products.data?.items ?? []).map((p) => (
          <option key={p.productID} value={p.productID}>
            {p.productName}
            {p.isActive ? "" : " (ngừng bán)"}
          </option>
        ))}
      </Select>
    </div>
  );
}

function VariantSelect({
  product,
  onBack,
  onPick,
}: {
  product: { id: number; name: string };
  onBack: () => void;
  onPick: (picked: Picked) => void;
}) {
  const variants = useProductVariants(product.id);
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Select
        aria-label="Chọn phiên bản"
        className="min-w-56 flex-1"
        value=""
        onChange={(e) => {
          const v = variants.data?.find((x) => x.productVariantID === Number(e.target.value));
          if (v) onPick({ id: v.productVariantID, productId: product.id, label: `${product.name} (${v.sku})` });
        }}
      >
        <option value="">— Phiên bản của {product.name} —</option>
        {(variants.data ?? []).map((v) => (
          <option key={v.productVariantID} value={v.productVariantID}>
            {v.sku} · {formatMoney(v.price)}
            {v.isActive ? "" : " (ngừng bán)"}
          </option>
        ))}
      </Select>
      <Button type="button" variant="ghost" size="sm" onClick={onBack}>
        Chọn sản phẩm khác
      </Button>
    </div>
  );
}

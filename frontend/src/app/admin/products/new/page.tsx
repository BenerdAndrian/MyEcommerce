import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ProductForm } from "@/features/catalog-admin/product-form";

export const metadata: Metadata = { title: "Thêm sản phẩm" };

export default function AdminNewProductPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Thêm sản phẩm" />
      <ProductForm product={null} />
    </div>
  );
}

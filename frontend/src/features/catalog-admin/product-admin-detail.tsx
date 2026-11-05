"use client";

import { ArrowLeft, ExternalLink } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { PageHeader } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { errorMessage } from "@/lib/api/errors";
import { useAdminProduct, useProductMutations } from "./product-admin-api";
import { ProductAddOns } from "./addon-manager";
import { AddOnPackagingOverrides } from "./addon-packaging-overrides";
import { PackagingSpecEditor } from "./packaging-spec-editor";
import { ProductForm } from "./product-form";
import { ProductImageManager } from "./product-image-manager";
import { ProductSpecsEditor } from "./product-specs-editor";
import { ProductTags } from "./product-tags";
import { VariantManager } from "./variant-manager";
import { VariantSpecsEditor } from "./variant-specs-editor";

// Chi tiết sản phẩm (Admin): sửa thông tin chung, xóa (chỉ khi chưa có đơn / tồn / dữ liệu liên quan — nếu không thì ngừng bán).
export function ProductAdminDetail({ productId }: { productId: number }) {
  const router = useRouter();
  const product = useAdminProduct(productId);
  const { remove } = useProductMutations();
  const [deleteError, setDeleteError] = useState<string | null>(null);

  if (product.isPending) return <Skeleton className="h-96" />;
  if (product.isError) return <Alert tone="danger" title={errorMessage(product.error)} />;

  const data = product.data;
  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/products">
          <ArrowLeft /> Danh sách sản phẩm
        </Link>
      </Button>
      <PageHeader
        title={data.productName}
        description={`#${data.productID}`}
        actions={
          <>
            <Badge tone={data.isActive ? "success" : "neutral"}>{data.isActive ? "Đang bán" : "Ngừng bán"}</Badge>
            {data.isActive ? (
              <Button asChild variant="outline" size="sm">
                <Link href={`/products/${data.productID}`} target="_blank">
                  <ExternalLink /> Xem trên cửa hàng
                </Link>
              </Button>
            ) : null}
          </>
        }
      />

      <ProductForm key={data.productID} product={data} />
      <VariantManager productId={data.productID} categoryId={data.categoryID} />
      <ProductImageManager productId={data.productID} />
      <PackagingSpecEditor productId={data.productID} />
      <ProductTags productId={data.productID} />
      <ProductAddOns productId={data.productID} categoryId={data.categoryID} />
      <AddOnPackagingOverrides productId={data.productID} categoryId={data.categoryID} />

      <ProductSpecsEditor productId={data.productID} categoryId={data.categoryID} />
      <VariantSpecsEditor productId={data.productID} categoryId={data.categoryID} />

      <Card className="border-danger/40">
        <CardHeader>
          <CardTitle>Xóa sản phẩm</CardTitle>
          <CardDescription>
            Chỉ xóa được sản phẩm chưa có đơn hàng, tồn kho hay dữ liệu liên quan. Còn lại hãy ngừng bán.
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {deleteError ? <Alert tone="danger" title={deleteError} /> : null}
          <ConfirmButton
            size="md"
            confirmLabel="Xóa hẳn"
            loading={remove.isPending}
            onConfirm={async () => {
              setDeleteError(null);
              try {
                await remove.mutateAsync(data.productID);
                router.push("/admin/products");
              } catch (error) {
                setDeleteError(errorMessage(error));
              }
            }}
          >
            Xóa sản phẩm
          </ConfirmButton>
        </CardContent>
      </Card>
    </div>
  );
}

"use client";

import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { errorMessage } from "@/lib/api/errors";
import { useCategoryTemplates } from "./product-admin-api";
import { useAttributes, useProductAttributeAction, useProductAttributes } from "./spec-api";
import { SpecListEditor } from "./spec-list-editor";

// Thông số cấp sản phẩm (Admin): sửa / xóa giá trị đang có, thêm thông số từ thư viện.
// Thông số bắt buộc của danh mục được đánh dấu; thiếu thì không đổi được danh mục / tạo sản phẩm (backend kiểm).
export function ProductSpecsEditor({ productId, categoryId }: { productId: number; categoryId: number }) {
  const specs = useProductAttributes(productId);
  const library = useAttributes();
  const templates = useCategoryTemplates(categoryId);
  const action = useProductAttributeAction(productId);

  if (specs.isPending) return <Skeleton className="h-40" />;
  if (specs.isError) return <Alert tone="danger" title={errorMessage(specs.error)} />;

  const productLevel = (templates.data?.attributes ?? []).filter((item) => item.level === 0);
  const required = new Set(productLevel.filter((item) => item.isRequired).map((item) => item.attributeId));
  const missingRequired = productLevel.filter(
    (item) => item.isRequired && !specs.data.some((spec) => spec.attributeId === item.attributeId),
  );

  return (
    <Card>
      <CardHeader>
        <CardTitle>Thông số kỹ thuật</CardTitle>
        <CardDescription>Thông số cấp sản phẩm hiển thị trên trang sản phẩm.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {missingRequired.length > 0 ? (
          <Alert
            tone="warning"
            title={`Thiếu thông số bắt buộc của danh mục: ${missingRequired.map((item) => item.name).join(", ")}`}
          />
        ) : null}
        <SpecListEditor
          specs={specs.data.map((spec) => ({ ...spec, id: spec.productAttributeId }))}
          library={library.data ?? []}
          required={required}
          suggested={new Set(productLevel.map((item) => item.attributeId))}
          actions={{
            pending: action.isPending,
            add: (input) => action.mutateAsync({ kind: "add", input }),
            update: (id, input) => action.mutateAsync({ kind: "update", id, input }),
            remove: (id) => action.mutateAsync({ kind: "delete", id }),
          }}
        />
      </CardContent>
    </Card>
  );
}

"use client";

import { useState } from "react";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Label, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { useCategoryTemplates } from "./product-admin-api";
import { attributesOfLevel } from "./product-rules";
import { useAttributes, useVariantAttributeAction, useVariantAttributes } from "./spec-api";
import { SpecListEditor } from "./spec-list-editor";
import { useProductOptions, useProductVariants } from "./variant-api";
import { variantLabel } from "./variant-rules";

// Thông số cấp phiên bản (vd dung lượng pin theo cỡ, khối lượng theo màu): chọn phiên bản rồi sửa như thông số sản phẩm.
// Thông số danh mục khai cấp phiên bản được gợi ý đầu danh sách; loại bắt buộc không xóa được (backend chặn) và báo thiếu.
// Hiện khi có nhiều phiên bản, hoặc danh mục có thông số cấp phiên bản (phiên bản mặc định cũng cần).
export function VariantSpecsEditor({ productId, categoryId }: { productId: number; categoryId: number }) {
  const variants = useProductVariants(productId);
  const options = useProductOptions(productId);
  const library = useAttributes();
  const templates = useCategoryTemplates(categoryId);
  const [picked, setPicked] = useState<number | null>(null);
  const list = variants.data ?? [];
  const variantId = picked ?? list[0]?.productVariantID ?? null;
  const specs = useVariantAttributes(variantId);
  const action = useVariantAttributeAction(variantId);

  const variantLevel = attributesOfLevel(templates.data?.attributes ?? [], 1);
  if (variants.isPending || list.length === 0 || (list.length === 1 && variantLevel.length === 0)) return null;
  const suggested = new Set(variantLevel.map((item) => item.attributeId));
  const required = new Set(variantLevel.filter((item) => item.isRequired).map((item) => item.attributeId));
  const missing = variantLevel.filter(
    (item) => item.isRequired && specs.data && !specs.data.some((spec) => spec.attributeId === item.attributeId),
  );

  return (
    <Card>
      <CardHeader>
        <CardTitle>Thông số theo phiên bản</CardTitle>
        <CardDescription>
          Thông số khác nhau giữa các phiên bản (màu, cỡ…). Giống nhau thì nhập ở thông số sản phẩm.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <div className="max-w-sm space-y-1">
          <Label htmlFor="variant-spec-pick">Phiên bản</Label>
          <Select
            id="variant-spec-pick"
            value={variantId ?? ""}
            onChange={(event) => setPicked(Number(event.target.value))}
          >
            {list.map((variant) => (
              <option key={variant.productVariantID} value={variant.productVariantID}>
                {variantLabel(variant, options.data ?? [])}
              </option>
            ))}
          </Select>
        </div>
        {specs.isPending ? <Skeleton className="h-24" /> : null}
        {specs.isError ? <Alert tone="danger" title={errorMessage(specs.error)} /> : null}
        {missing.length > 0 ? (
          <Alert
            tone="warning"
            title={`Phiên bản này thiếu thông số bắt buộc của danh mục: ${missing.map((item) => item.name).join(", ")}`}
          />
        ) : null}
        {specs.data ? (
          <SpecListEditor
            key={variantId}
            specs={specs.data.map((spec) => ({ ...spec, id: spec.productVariantAttributeId }))}
            library={library.data ?? []}
            suggested={suggested}
            required={required}
            emptyText="Phiên bản này chưa có thông số riêng."
            actions={{
              pending: action.isPending,
              add: (input) => action.mutateAsync({ kind: "add", input }),
              update: (id, input) => action.mutateAsync({ kind: "update", id, input }),
              remove: (id) => action.mutateAsync({ kind: "delete", id }),
            }}
          />
        ) : null}
      </CardContent>
    </Card>
  );
}

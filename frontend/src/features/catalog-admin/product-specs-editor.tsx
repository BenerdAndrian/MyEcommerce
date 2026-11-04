"use client";

import { Plus } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { useCategoryTemplates } from "./product-admin-api";
import { attributeRawValue, toAttributeValue, type CategoryAttribute } from "./product-rules";
import { useAttributes, useProductAttributeAction, useProductAttributes, type ProductAttribute } from "./spec-api";

// Ô nhập theo kiểu thông số: có / không → ô chọn, số → ô số, còn lại ô chữ
function ValueInput({
  dataType,
  value,
  onChange,
  label,
}: {
  dataType: CategoryAttribute["dataType"];
  value: string;
  onChange: (value: string) => void;
  label: string;
}) {
  if (dataType === 2)
    return (
      <Select aria-label={label} value={value} onChange={(event) => onChange(event.target.value)}>
        <option value="">—</option>
        <option value="true">Có</option>
        <option value="false">Không</option>
      </Select>
    );
  return (
    <Input
      aria-label={label}
      type={dataType === 0 ? "text" : "number"}
      maxLength={dataType === 0 ? 500 : undefined}
      value={value}
      onChange={(event) => onChange(event.target.value)}
    />
  );
}

// Thông số cấp sản phẩm (Admin): sửa / xóa giá trị đang có, thêm thông số từ thư viện.
// Thông số bắt buộc của danh mục được đánh dấu; thiếu thì không đổi được danh mục / tạo sản phẩm (backend kiểm).
export function ProductSpecsEditor({ productId, categoryId }: { productId: number; categoryId: number }) {
  const specs = useProductAttributes(productId);
  const library = useAttributes();
  const templates = useCategoryTemplates(categoryId);
  const action = useProductAttributeAction(productId);
  const [drafts, setDrafts] = useState<Record<number, string>>({});
  const [adding, setAdding] = useState("");
  const [newValue, setNewValue] = useState("");
  const [error, setError] = useState<string | null>(null);

  if (specs.isPending) return <Skeleton className="h-40" />;
  if (specs.isError) return <Alert tone="danger" title={errorMessage(specs.error)} />;

  const required = new Set(
    (templates.data?.attributes ?? [])
      .filter((item) => item.level === 0 && item.isRequired)
      .map((item) => item.attributeId),
  );
  const missingRequired = (templates.data?.attributes ?? []).filter(
    (item) => item.level === 0 && item.isRequired && !specs.data.some((spec) => spec.attributeId === item.attributeId),
  );
  const available = (library.data ?? []).filter(
    (item) => !specs.data.some((spec) => spec.attributeId === item.attributeId),
  );
  const addingAttribute = available.find((item) => item.attributeId === Number(adding));

  const save = async (spec: ProductAttribute) => {
    setError(null);
    const raw = (drafts[spec.productAttributeId] ?? attributeRawValue(spec)).trim();
    if (!raw) return setError(`Nhập giá trị cho ${spec.attributeName}, hoặc xóa thông số.`);
    const typed = toAttributeValue(spec.dataType, raw);
    if ("error" in typed) return setError(`${spec.attributeName}: ${typed.error}`);
    await action
      .mutateAsync({ kind: "update", id: spec.productAttributeId, input: typed.value })
      .then(() =>
        setDrafts((current) => {
          const next = { ...current };
          delete next[spec.productAttributeId];
          return next;
        }),
      )
      .catch((e) => setError(errorMessage(e)));
  };

  return (
    <Card>
      <CardHeader>
        <CardTitle>Thông số kỹ thuật</CardTitle>
        <CardDescription>Thông số cấp sản phẩm hiển thị trên trang sản phẩm.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {error ? <Alert tone="danger" title={error} /> : null}
        {missingRequired.length > 0 ? (
          <Alert
            tone="warning"
            title={`Thiếu thông số bắt buộc của danh mục: ${missingRequired.map((item) => item.name).join(", ")}`}
          />
        ) : null}
        {specs.data.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có thông số.</p> : null}
        <ul className="space-y-2">
          {specs.data.map((spec) => {
            const draft = drafts[spec.productAttributeId];
            const value = draft ?? attributeRawValue(spec);
            return (
              <li key={spec.productAttributeId} className="flex flex-wrap items-center gap-3">
                <div className="min-w-40">
                  <p className="text-sm font-medium">
                    {spec.attributeName}
                    {spec.unit ? ` (${spec.unit})` : ""}
                  </p>
                  {required.has(spec.attributeId) ? <Badge tone="warning">Bắt buộc</Badge> : null}
                </div>
                <div className="min-w-48 flex-1">
                  <ValueInput
                    dataType={spec.dataType}
                    label={spec.attributeName}
                    value={value}
                    onChange={(next) => setDrafts((current) => ({ ...current, [spec.productAttributeId]: next }))}
                  />
                </div>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={draft === undefined || action.isPending}
                  onClick={() => save(spec)}
                >
                  Lưu
                </Button>
                {/* Thông số bắt buộc của danh mục không xóa được (backend cũng chặn), chỉ sửa giá trị */}
                <ConfirmButton
                  disabled={action.isPending || required.has(spec.attributeId)}
                  onConfirm={() =>
                    action
                      .mutateAsync({ kind: "delete", id: spec.productAttributeId })
                      .catch((e) => setError(errorMessage(e)))
                  }
                >
                  Xóa
                </ConfirmButton>
              </li>
            );
          })}
        </ul>

        {available.length > 0 ? (
          <form
            className="flex flex-wrap items-end gap-2 rounded-xl bg-muted/50 p-3"
            onSubmit={async (event) => {
              event.preventDefault();
              setError(null);
              if (!addingAttribute || !newValue.trim()) return;
              const typed = toAttributeValue(addingAttribute.dataType, newValue.trim());
              if ("error" in typed) return setError(`${addingAttribute.name}: ${typed.error}`);
              await action
                .mutateAsync({ kind: "add", input: { attributeId: addingAttribute.attributeId, ...typed.value } })
                .then(() => {
                  setAdding("");
                  setNewValue("");
                })
                .catch((e) => setError(errorMessage(e)));
            }}
          >
            <Select
              aria-label="Thông số thêm"
              className="w-56"
              value={adding}
              onChange={(event) => {
                setAdding(event.target.value);
                setNewValue("");
              }}
            >
              <option value="">— Thêm thông số —</option>
              {available.map((item) => (
                <option key={item.attributeId} value={item.attributeId}>
                  {item.name}
                  {required.has(item.attributeId) ? " (bắt buộc)" : ""}
                </option>
              ))}
            </Select>
            {addingAttribute ? (
              <div className="min-w-48 flex-1">
                <ValueInput
                  dataType={addingAttribute.dataType}
                  label="Giá trị"
                  value={newValue}
                  onChange={setNewValue}
                />
              </div>
            ) : null}
            <Button type="submit" variant="outline" disabled={!addingAttribute || !newValue.trim() || action.isPending}>
              <Plus /> Thêm
            </Button>
          </form>
        ) : null}
      </CardContent>
    </Card>
  );
}

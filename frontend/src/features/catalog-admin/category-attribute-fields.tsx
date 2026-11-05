"use client";

import { Input, Label, Select } from "@/components/ui/input";
import type { CategoryAttribute } from "./product-rules";

// Ô nhập thông số theo mẫu của danh mục (một ô mỗi thông số, * = bắt buộc). Dùng khi tạo sản phẩm (cấp sản phẩm,
// cấp phiên bản của phiên bản mặc định) và khi sinh / tạo phiên bản. Giá trị là chuỗi; đổi kiểu bằng toAttributeInputs.
export function CategoryAttributeFields({
  attributes,
  values,
  errors,
  onChange,
  idPrefix,
}: {
  attributes: CategoryAttribute[];
  values: Record<number, string>;
  errors: Record<number, string>;
  onChange: (attributeId: number, value: string) => void;
  idPrefix: string;
}) {
  return (
    <div className="grid gap-4 md:grid-cols-2">
      {attributes.map((attribute) => {
        const id = `${idPrefix}-${attribute.attributeId}`;
        const label = attribute.unit ? `${attribute.name} (${attribute.unit})` : attribute.name;
        const value = values[attribute.attributeId] ?? "";
        const error = errors[attribute.attributeId];
        return (
          <div key={attribute.attributeId} className="space-y-1.5">
            <Label htmlFor={id}>
              {label}
              {attribute.isRequired ? <span className="text-danger"> *</span> : null}
            </Label>
            {attribute.dataType === 2 ? (
              <Select
                id={id}
                value={value}
                aria-invalid={error ? true : undefined}
                onChange={(event) => onChange(attribute.attributeId, event.target.value)}
              >
                <option value="">—</option>
                <option value="true">Có</option>
                <option value="false">Không</option>
              </Select>
            ) : (
              <Input
                id={id}
                value={value}
                type={attribute.dataType === 0 ? "text" : "number"}
                aria-invalid={error ? true : undefined}
                onChange={(event) => onChange(attribute.attributeId, event.target.value)}
              />
            )}
            {error ? <p className="text-xs text-danger">{error}</p> : null}
          </div>
        );
      })}
    </div>
  );
}

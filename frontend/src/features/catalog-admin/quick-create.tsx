"use client";

import { Plus } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Alert } from "@/components/ui/feedback";
import { Input, Label, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { ATTRIBUTE_DATA_TYPE_LABEL, type CategoryAttribute } from "./product-rules";
import { useAttributeMutations, type Attribute } from "./spec-api";
import { useBrandMutations, useCategoryMutations, type AdminBrand, type AdminCategory } from "./taxonomy-api";

// Tạo nhanh danh mục / thương hiệu / thông số ngay trên form sản phẩm (không phải sang trang quản lý rồi quay lại).
// Hộp thoại nằm TRONG form sản phẩm → không dùng <form> lồng nhau; Enter ở ô nhập = bấm "Tạo" (chặn gửi form sản phẩm).
// Giới hạn độ dài theo DTO backend như các trang quản lý (taxonomy-managers, spec-managers).

type FieldDef = {
  name: string;
  label: string;
  max: number;
  required?: boolean;
  choices?: { value: string; label: string }[];
};

function QuickCreateDialog<T>({
  label,
  title,
  fields,
  initial,
  create,
  onCreated,
}: {
  label: string;
  title: string;
  fields: FieldDef[];
  initial: Record<string, string>;
  create: (values: Record<string, string>) => Promise<T>;
  onCreated: (created: T) => void;
}) {
  const [open, setOpen] = useState(false);
  const [values, setValues] = useState(initial);
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);
  const missing = fields.some((field) => field.required && !values[field.name]?.trim());

  const close = () => {
    setOpen(false);
    setValues(initial);
    setError(null);
  };

  const submit = async () => {
    if (missing || pending) return;
    setPending(true);
    setError(null);
    try {
      const created = await create(
        Object.fromEntries(Object.entries(values).map(([key, value]) => [key, value.trim()])),
      );
      onCreated(created);
      close();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setPending(false);
    }
  };

  return (
    <>
      <Button type="button" variant="ghost" size="sm" onClick={() => setOpen(true)}>
        <Plus /> {label}
      </Button>
      <Dialog open={open} onClose={close} title={title}>
        <div
          className="space-y-4"
          onKeyDown={(event) => {
            if (event.key === "Enter" && event.target instanceof HTMLInputElement) {
              event.preventDefault();
              void submit();
            }
          }}
        >
          {error ? <Alert tone="danger" title={error} /> : null}
          {fields.map((field) => {
            const id = `quick-${field.name}`;
            const set = (value: string) => setValues((current) => ({ ...current, [field.name]: value }));
            return (
              <div key={field.name} className="space-y-1.5">
                <Label htmlFor={id}>
                  {field.label}
                  {field.required ? <span className="text-danger"> *</span> : null}
                </Label>
                {field.choices ? (
                  <Select id={id} value={values[field.name] ?? ""} onChange={(event) => set(event.target.value)}>
                    {field.choices.map((choice) => (
                      <option key={choice.value} value={choice.value}>
                        {choice.label}
                      </option>
                    ))}
                  </Select>
                ) : (
                  <Input
                    id={id}
                    maxLength={field.max}
                    value={values[field.name] ?? ""}
                    onChange={(event) => set(event.target.value)}
                  />
                )}
              </div>
            );
          })}
          <div className="flex gap-2">
            <Button type="button" disabled={missing} loading={pending} onClick={() => void submit()}>
              Tạo
            </Button>
            <Button type="button" variant="ghost" onClick={close}>
              Hủy
            </Button>
          </div>
        </div>
      </Dialog>
    </>
  );
}

export function QuickCreateCategory({ onCreated }: { onCreated: (category: AdminCategory) => void }) {
  const { save } = useCategoryMutations();
  return (
    <QuickCreateDialog
      label="Danh mục mới"
      title="Tạo danh mục"
      fields={[
        { name: "categoryName", label: "Tên danh mục", max: 100, required: true },
        { name: "categoryDescription", label: "Mô tả", max: 500 },
      ]}
      initial={{ categoryName: "", categoryDescription: "" }}
      create={async (values) =>
        (await save.mutateAsync({
          id: null,
          input: { categoryName: values.categoryName, categoryDescription: values.categoryDescription },
        }))!
      }
      onCreated={onCreated}
    />
  );
}

export function QuickCreateBrand({ onCreated }: { onCreated: (brand: AdminBrand) => void }) {
  const { save } = useBrandMutations();
  return (
    <QuickCreateDialog
      label="Thương hiệu mới"
      title="Tạo thương hiệu"
      fields={[{ name: "name", label: "Tên thương hiệu", max: 100, required: true }]}
      initial={{ name: "" }}
      create={async (values) =>
        (await save.mutateAsync({
          id: null,
          input: { name: values.name, description: "", logoUrl: "", websiteUrl: "" },
        }))!
      }
      onCreated={onCreated}
    />
  );
}

export function QuickCreateAttribute({ onCreated }: { onCreated: (attribute: Attribute) => void }) {
  const { save } = useAttributeMutations();
  return (
    <QuickCreateDialog
      label="Thông số mới"
      title="Tạo thông số kỹ thuật"
      fields={[
        { name: "name", label: "Tên thông số", max: 100, required: true },
        { name: "unit", label: "Đơn vị (vd. g, mAh)", max: 20 },
        {
          name: "dataType",
          label: "Kiểu giá trị",
          max: 1,
          choices: Object.entries(ATTRIBUTE_DATA_TYPE_LABEL).map(([value, label]) => ({ value, label })),
        },
      ]}
      initial={{ name: "", unit: "", dataType: "0" }}
      create={async (values) =>
        (await save.mutateAsync({
          id: null,
          input: {
            name: values.name,
            unit: values.unit || null,
            dataType: Number(values.dataType) as CategoryAttribute["dataType"],
          },
        }))!
      }
      onCreated={onCreated}
    />
  );
}

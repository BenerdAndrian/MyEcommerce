"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { Pencil, Plus } from "lucide-react";
import { useMemo, useState } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { z } from "zod";
import { ConfirmButton } from "@/components/common/confirm-button";
import { DataTable, type Column } from "@/components/common/data-table";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { slugify } from "@/lib/slug";

// Khung quản lý chung cho danh mục con của catalog (danh mục, thương hiệu, tag…): bảng + form thêm / sửa + xóa.
// Mỗi màn chỉ khai báo cột, ô nhập (kèm giới hạn độ dài = validator backend) và cách gọi API.
export type FieldSpec = {
  name: string;
  label: string;
  max: number;
  required?: boolean;
  multiline?: boolean;
  hint?: string;
  // Ô này tự gợi ý slug từ ô `slugFrom` khi người dùng chưa tự sửa
  slugFrom?: string;
  // Có → ô chọn (giá trị là chuỗi), thay cho ô nhập chữ
  choices?: { value: string; label: string }[];
};

type Values = Record<string, string>;

export function buildSchema(fields: FieldSpec[]) {
  return z.object(
    Object.fromEntries(
      fields.map((field) => {
        let rule = z.string().trim().max(field.max, `Tối đa ${field.max} ký tự.`);
        if (field.required) rule = rule.min(1, `Vui lòng nhập ${field.label.toLowerCase()}.`);
        return [field.name, rule];
      }),
    ),
  );
}

type EntityManagerProps<T> = {
  noun: string;
  rows: T[] | undefined;
  isLoading: boolean;
  error?: unknown;
  rowKey: (row: T) => number;
  columns: Column<T>[];
  fields: FieldSpec[];
  toValues: (row: T) => Values;
  onSave: (values: Values, editing: T | null) => Promise<unknown>;
  onDelete: (row: T) => Promise<unknown>;
  rowActions?: (row: T) => React.ReactNode;
  toolbar?: React.ReactNode;
};

export function EntityManager<T>({
  noun,
  rows,
  isLoading,
  error,
  rowKey,
  columns,
  fields,
  toValues,
  onSave,
  onDelete,
  rowActions,
  toolbar,
}: EntityManagerProps<T>) {
  // null = đang thêm mới; undefined = form đóng
  const [editing, setEditing] = useState<T | null | undefined>(undefined);
  const [actionError, setActionError] = useState<string | null>(null);
  const [deletingKey, setDeletingKey] = useState<number | null>(null);

  const tableColumns: Column<T>[] = [
    ...columns,
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      className: "whitespace-nowrap",
      cell: (row) => (
        <div className="flex justify-end gap-1">
          {rowActions?.(row)}
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Sửa ${noun}`}
            onClick={() => {
              setActionError(null);
              setEditing(row);
            }}
          >
            <Pencil />
          </Button>
          <ConfirmButton
            loading={deletingKey === rowKey(row)}
            onConfirm={async () => {
              setActionError(null);
              setDeletingKey(rowKey(row));
              try {
                await onDelete(row);
                if (editing && rowKey(editing) === rowKey(row)) setEditing(undefined);
              } catch (e) {
                setActionError(errorMessage(e));
              } finally {
                setDeletingKey(null);
              }
            }}
          >
            Xóa
          </ConfirmButton>
        </div>
      ),
    },
  ];

  return (
    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[1fr_380px]">
      <div className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex flex-wrap gap-3">{toolbar}</div>
          <Button
            onClick={() => {
              setActionError(null);
              setEditing(null);
            }}
          >
            <Plus /> Thêm {noun}
          </Button>
        </div>
        {error ? <Alert tone="danger" title={errorMessage(error)} /> : null}
        {actionError ? <Alert tone="danger" title={actionError} /> : null}
        <DataTable columns={tableColumns} rows={rows} rowKey={rowKey} isLoading={isLoading} emptyTitle={`Chưa có ${noun}`} />
      </div>
      {editing !== undefined ? (
        <EntityForm
          // key: đổi dòng đang sửa → form mới với giá trị của dòng đó
          key={editing === null ? "new" : rowKey(editing)}
          noun={noun}
          fields={fields}
          initial={editing === null ? null : toValues(editing)}
          onCancel={() => setEditing(undefined)}
          onSave={async (values) => {
            await onSave(values, editing);
            setEditing(undefined);
          }}
        />
      ) : null}
    </div>
  );
}

function EntityForm({
  noun,
  fields,
  initial,
  onSave,
  onCancel,
}: {
  noun: string;
  fields: FieldSpec[];
  initial: Values | null;
  onSave: (values: Values) => Promise<void>;
  onCancel: () => void;
}) {
  const schema = useMemo(() => buildSchema(fields), [fields]);
  const empty = Object.fromEntries(fields.map((field) => [field.name, field.choices?.[0]?.value ?? ""]));
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: initial ?? empty });
  const [formError, setFormError] = useState<string | null>(null);
  // Chỉ gợi ý slug khi thêm mới: sửa tên của bản ghi cũ không được âm thầm đổi slug (đường dẫn đang dùng)
  const slugFields = initial ? [] : fields.filter((field) => field.slugFrom);

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null);
    try {
      await onSave(values);
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <Card className="xl:sticky xl:top-6">
      <CardHeader>
        <CardTitle>{initial ? `Sửa ${noun}` : `Thêm ${noun}`}</CardTitle>
      </CardHeader>
      <CardContent>
        <FormProvider {...form}>
          <form onSubmit={onSubmit} className="space-y-4" noValidate>
            {formError ? <Alert tone="danger" title={formError} /> : null}
            {fields.map((field) => {
              // Gõ tên → gợi ý slug nếu ô slug chưa bị sửa tay
              const register = form.register(field.name);
              const onChange: typeof register.onChange = async (event) => {
                await register.onChange(event);
                for (const target of slugFields.filter((item) => item.slugFrom === field.name)) {
                  if (!form.getFieldState(target.name).isDirty)
                    form.setValue(target.name, slugify(event.target.value), { shouldValidate: false });
                }
              };
              return (
                <FormField<Values>
                  key={field.name}
                  name={field.name}
                  label={field.label}
                  hint={field.hint}
                  required={field.required}
                >
                  {field.choices ? (
                    <Select onChange={onChange}>
                      {field.choices.map((choice) => (
                        <option key={choice.value} value={choice.value}>
                          {choice.label}
                        </option>
                      ))}
                    </Select>
                  ) : field.multiline ? (
                    <Textarea maxLength={field.max} onChange={onChange} />
                  ) : (
                    <Input maxLength={field.max} onChange={onChange} />
                  )}
                </FormField>
              );
            })}
            <div className="flex gap-2">
              <Button type="submit" loading={form.formState.isSubmitting}>
                Lưu
              </Button>
              <Button type="button" variant="ghost" onClick={onCancel}>
                Hủy
              </Button>
            </div>
          </form>
        </FormProvider>
      </CardContent>
    </Card>
  );
}

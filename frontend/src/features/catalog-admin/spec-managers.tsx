"use client";

import { Plus, X } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { EntityManager, type FieldSpec } from "./entity-manager";
import { ATTRIBUTE_DATA_TYPE_LABEL, type CategoryAttribute } from "./product-rules";
import {
  useAttributeMutations,
  useAttributes,
  useOptionTemplates,
  useTemplateAction,
  type Attribute,
} from "./spec-api";
import { OPTION_NAME_MAX, OPTION_VALUE_MAX, parseValueList } from "./variant-rules";

// Giới hạn = AttributeValidator của backend. Đổi kiểu khi đã có sản phẩm dùng thông số → backend từ chối.
const ATTRIBUTE_FIELDS: FieldSpec[] = [
  { name: "name", label: "Tên thông số", max: 100, required: true },
  { name: "unit", label: "Đơn vị", max: 20, hint: "vd. inch, mAh, g (không bắt buộc)" },
  {
    name: "dataType",
    label: "Kiểu dữ liệu",
    max: 1,
    required: true,
    choices: Object.entries(ATTRIBUTE_DATA_TYPE_LABEL).map(([value, label]) => ({ value, label })),
  },
];

export function AttributeManager() {
  const attributes = useAttributes();
  const { save, remove } = useAttributeMutations();

  return (
    <EntityManager<Attribute>
      noun="thông số"
      rows={attributes.data}
      isLoading={attributes.isPending}
      error={attributes.error}
      rowKey={(row) => row.attributeId}
      fields={ATTRIBUTE_FIELDS}
      columns={[
        { key: "name", header: "Tên", cell: (row) => <span className="font-medium">{row.name}</span> },
        { key: "unit", header: "Đơn vị", cell: (row) => row.unit || "—" },
        { key: "type", header: "Kiểu", cell: (row) => ATTRIBUTE_DATA_TYPE_LABEL[row.dataType] },
      ]}
      toValues={(row) => ({ name: row.name, unit: row.unit ?? "", dataType: String(row.dataType) })}
      onSave={(values, editing) =>
        save.mutateAsync({
          id: editing?.attributeId ?? null,
          input: {
            name: values.name,
            unit: values.unit || null,
            dataType: Number(values.dataType) as CategoryAttribute["dataType"],
          },
        })
      }
      onDelete={(row) => remove.mutateAsync(row.attributeId)}
    />
  );
}

// Mẫu tùy chọn dùng lại cho nhiều sản phẩm (vd. Size: S, M, L): gắn vào danh mục để gợi ý khi tạo option
export function OptionTemplateManager() {
  const templates = useOptionTemplates();
  const action = useTemplateAction();
  const [name, setName] = useState("");
  const [values, setValues] = useState("");
  const [newValues, setNewValues] = useState<Record<number, string>>({});

  if (templates.isPending) return <Skeleton className="h-64" />;
  if (templates.isError) return <Alert tone="danger" title={errorMessage(templates.error)} />;

  return (
    <div className="space-y-4">
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
      <Card>
        <CardHeader>
          <CardTitle>Thêm mẫu</CardTitle>
        </CardHeader>
        <CardContent>
          <form
            className="grid grid-cols-1 gap-3 md:grid-cols-[1fr_2fr_auto] md:items-end"
            onSubmit={async (event) => {
              event.preventDefault();
              if (!name.trim()) return;
              await action
                .mutateAsync({ kind: "create", name: name.trim(), values: parseValueList(values) })
                .then(() => {
                  setName("");
                  setValues("");
                })
                .catch(() => {});
            }}
          >
            <div className="space-y-1.5">
              <Label htmlFor="template-name">Tên</Label>
              <Input
                id="template-name"
                placeholder="Size"
                maxLength={OPTION_NAME_MAX}
                value={name}
                onChange={(e) => setName(e.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="template-values">Giá trị (cách nhau bằng dấu phẩy)</Label>
              <Input
                id="template-values"
                placeholder="S, M, L, XL"
                value={values}
                onChange={(e) => setValues(e.target.value)}
              />
            </div>
            <Button type="submit" disabled={!name.trim() || action.isPending}>
              <Plus /> Thêm mẫu
            </Button>
          </form>
        </CardContent>
      </Card>

      {templates.data.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có mẫu tùy chọn.</p> : null}
      <div className="grid gap-4 lg:grid-cols-2">
        {templates.data.map((template) => (
          <Card key={template.templateId}>
            <CardHeader className="flex-row items-center justify-between gap-2">
              <CardTitle>{template.name}</CardTitle>
              <ConfirmButton
                disabled={action.isPending}
                onConfirm={() =>
                  action.mutateAsync({ kind: "delete", templateId: template.templateId }).catch(() => {})
                }
              >
                Xóa mẫu
              </ConfirmButton>
            </CardHeader>
            <CardContent className="space-y-3">
              <ul className="flex flex-wrap gap-2">
                {template.values.map((value) => (
                  <li key={value.templateValueId}>
                    <Badge className="gap-1.5 py-1 pr-1.5">
                      {value.value}
                      <button
                        type="button"
                        disabled={action.isPending}
                        aria-label={`Xóa giá trị ${value.value}`}
                        className="rounded-full p-0.5 hover:bg-foreground/10 disabled:opacity-50"
                        onClick={() => action.mutate({ kind: "deleteValue", valueId: value.templateValueId })}
                      >
                        <X className="size-3" />
                      </button>
                    </Badge>
                  </li>
                ))}
              </ul>
              <form
                className="flex gap-2"
                onSubmit={async (event) => {
                  event.preventDefault();
                  const value = (newValues[template.templateId] ?? "").trim();
                  if (!value) return;
                  await action
                    .mutateAsync({ kind: "addValue", templateId: template.templateId, value })
                    .then(() => setNewValues((current) => ({ ...current, [template.templateId]: "" })))
                    .catch(() => {});
                }}
              >
                <Input
                  aria-label={`Giá trị mới cho ${template.name}`}
                  placeholder="Giá trị mới"
                  maxLength={OPTION_VALUE_MAX}
                  value={newValues[template.templateId] ?? ""}
                  onChange={(e) => setNewValues((current) => ({ ...current, [template.templateId]: e.target.value }))}
                />
                <Button type="submit" variant="outline" disabled={action.isPending}>
                  <Plus /> Thêm
                </Button>
              </form>
            </CardContent>
          </Card>
        ))}
      </div>
      <CardDescription>
        Mẫu đã dùng cho sản phẩm được sao chép vào sản phẩm; sửa mẫu không đổi sản phẩm cũ.
      </CardDescription>
    </div>
  );
}

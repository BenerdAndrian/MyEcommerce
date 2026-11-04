"use client";

import { ArrowDown, ArrowLeft, ArrowUp, Plus, X } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { ATTRIBUTE_DATA_TYPE_LABEL, ATTRIBUTE_LEVEL_LABEL } from "./product-rules";
import {
  useAttributes,
  useCategoryTemplateDetail,
  useCategoryTemplateMutations,
  useOptionTemplates,
  type CategoryAttributeInput,
  type CategoryTemplates,
} from "./spec-api";
import { useAdminCategories } from "./taxonomy-api";

// Mẫu của một danh mục (Admin): mẫu tùy chọn gợi ý khi tạo option, và thông số kỹ thuật (cấp sản phẩm / phiên bản, bắt buộc).
// Thông số bắt buộc cấp sản phẩm: tạo sản phẩm thuộc danh mục phải nhập (backend kiểm cả khi đổi danh mục).
export function CategoryTemplatesEditor({ categoryId }: { categoryId: number }) {
  const categories = useAdminCategories();
  const detail = useCategoryTemplateDetail(categoryId);

  if (detail.isPending) return <Skeleton className="h-96" />;
  if (detail.isError) return <Alert tone="danger" title={errorMessage(detail.error)} />;

  const name = categories.data?.find((item) => item.categoryID === categoryId)?.categoryName ?? `#${categoryId}`;
  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/categories">
          <ArrowLeft /> Danh mục
        </Link>
      </Button>
      <PageHeader
        title={`Mẫu của danh mục ${name}`}
        description="Áp cho sản phẩm tạo mới hoặc chuyển vào danh mục này."
      />
      <OptionTemplatesCard categoryId={categoryId} data={detail.data} />
      <AttributesCard categoryId={categoryId} data={detail.data} />
    </div>
  );
}

function OptionTemplatesCard({ categoryId, data }: { categoryId: number; data: CategoryTemplates }) {
  const templates = useOptionTemplates();
  const { setOptions } = useCategoryTemplateMutations(categoryId);
  const selected = new Set(data.options.map((option) => option.templateId));

  return (
    <Card>
      <CardHeader>
        <CardTitle>Mẫu tùy chọn</CardTitle>
        <CardDescription>
          Gợi ý khi thêm option cho sản phẩm của danh mục. Quản lý mẫu ở{" "}
          <Link href="/admin/option-templates" className="underline">
            Mẫu tùy chọn
          </Link>
          .
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {setOptions.isError ? <Alert tone="danger" title={errorMessage(setOptions.error)} /> : null}
        {templates.data?.length === 0 ? (
          <p className="text-sm text-muted-foreground">Chưa có mẫu tùy chọn nào.</p>
        ) : null}
        <div className="flex flex-wrap gap-4">
          {(templates.data ?? []).map((template) => (
            <label key={template.templateId} className="flex items-center gap-2 text-sm">
              <input
                type="checkbox"
                disabled={setOptions.isPending}
                checked={selected.has(template.templateId)}
                onChange={(event) => {
                  const next = new Set(selected);
                  if (event.target.checked) next.add(template.templateId);
                  else next.delete(template.templateId);
                  setOptions.mutate([...next]);
                }}
              />
              {template.name}
              <span className="text-muted-foreground">({template.values.map((value) => value.value).join(", ")})</span>
            </label>
          ))}
        </div>
      </CardContent>
    </Card>
  );
}

// Danh sách thông số sửa tại chỗ rồi bấm Lưu (backend thay cả danh sách; thứ tự = thứ tự hiển thị)
function AttributesCard({ categoryId, data }: { categoryId: number; data: CategoryTemplates }) {
  const attributes = useAttributes();
  const { setAttributes } = useCategoryTemplateMutations(categoryId);
  const fromServer = () =>
    data.attributes
      .toSorted((a, b) => a.sortOrder - b.sortOrder)
      .map((item) => ({ attributeId: item.attributeId, level: item.level, isRequired: item.isRequired }));
  const [rows, setRows] = useState<CategoryAttributeInput[]>(fromServer);
  const [adding, setAdding] = useState("");
  const [saved, setSaved] = useState(false);

  const byId = new Map((attributes.data ?? []).map((item) => [item.attributeId, item]));
  const available = (attributes.data ?? []).filter((item) => !rows.some((row) => row.attributeId === item.attributeId));
  const update = (index: number, patch: Partial<CategoryAttributeInput>) => {
    setSaved(false);
    setRows((current) => current.map((row, i) => (i === index ? { ...row, ...patch } : row)));
  };
  const move = (index: number, delta: number) => {
    setSaved(false);
    setRows((current) => {
      const next = [...current];
      const [item] = next.splice(index, 1);
      next.splice(index + delta, 0, item);
      return next;
    });
  };

  return (
    <Card>
      <CardHeader>
        <CardTitle>Thông số kỹ thuật</CardTitle>
        <CardDescription>
          Cấp sản phẩm: nhập một lần cho sản phẩm. Cấp phiên bản: nhập riêng từng phiên bản. Thêm thông số mới ở{" "}
          <Link href="/admin/attributes" className="underline">
            Thông số
          </Link>
          .
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {setAttributes.isError ? <Alert tone="danger" title={errorMessage(setAttributes.error)} /> : null}
        {saved ? <Alert tone="success" title="Đã lưu thông số của danh mục." /> : null}
        {rows.length === 0 ? <p className="text-sm text-muted-foreground">Danh mục chưa có thông số.</p> : null}
        <ul className="space-y-2">
          {rows.map((row, index) => {
            const attribute = byId.get(row.attributeId);
            return (
              <li
                key={row.attributeId}
                className="flex flex-wrap items-center gap-3 rounded-xl border border-border p-3"
              >
                <div className="min-w-40 flex-1">
                  <p className="font-medium">
                    {attribute?.name ?? `#${row.attributeId}`}
                    {attribute?.unit ? ` (${attribute.unit})` : ""}
                  </p>
                  <p className="text-xs text-muted-foreground">
                    {attribute ? ATTRIBUTE_DATA_TYPE_LABEL[attribute.dataType] : ""}
                  </p>
                </div>
                <Select
                  aria-label="Cấp"
                  className="w-36"
                  value={row.level}
                  onChange={(event) => update(index, { level: Number(event.target.value) as 0 | 1 })}
                >
                  {Object.entries(ATTRIBUTE_LEVEL_LABEL).map(([value, label]) => (
                    <option key={value} value={value}>
                      {label}
                    </option>
                  ))}
                </Select>
                <label className="flex items-center gap-2 text-sm">
                  <input
                    type="checkbox"
                    checked={row.isRequired}
                    onChange={(event) => update(index, { isRequired: event.target.checked })}
                  />
                  Bắt buộc
                </label>
                <div className="flex gap-1">
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label="Lên"
                    disabled={index === 0}
                    onClick={() => move(index, -1)}
                  >
                    <ArrowUp />
                  </Button>
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label="Xuống"
                    disabled={index === rows.length - 1}
                    onClick={() => move(index, 1)}
                  >
                    <ArrowDown />
                  </Button>
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label="Bỏ thông số"
                    onClick={() => {
                      setSaved(false);
                      setRows((current) => current.filter((_, i) => i !== index));
                    }}
                  >
                    <X />
                  </Button>
                </div>
              </li>
            );
          })}
        </ul>
        {available.length > 0 ? (
          <div className="flex gap-2">
            <Select aria-label="Thông số thêm" value={adding} onChange={(event) => setAdding(event.target.value)}>
              <option value="">— Chọn thông số —</option>
              {available.map((item) => (
                <option key={item.attributeId} value={item.attributeId}>
                  {item.name}
                </option>
              ))}
            </Select>
            <Button
              variant="outline"
              disabled={!adding}
              onClick={() => {
                setSaved(false);
                setRows((current) => [...current, { attributeId: Number(adding), level: 0, isRequired: false }]);
                setAdding("");
              }}
            >
              <Plus /> Thêm
            </Button>
          </div>
        ) : null}
        <div className="flex gap-2">
          <Button
            loading={setAttributes.isPending}
            onClick={async () => {
              const result = await setAttributes.mutateAsync(rows).catch(() => null);
              if (result) setSaved(true);
            }}
          >
            Lưu thông số
          </Button>
          <Button variant="ghost" onClick={() => setRows(fromServer())}>
            Hoàn tác
          </Button>
        </div>
      </CardContent>
    </Card>
  );
}

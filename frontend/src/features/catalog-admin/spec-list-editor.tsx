"use client";

import { Plus } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import {
  addableAttributes,
  attributeRawValue,
  toAttributeValue,
  type AttributeInput,
  type CategoryAttribute,
} from "./product-rules";
import { QuickCreateAttribute } from "./quick-create";
import type { Attribute } from "./spec-api";

// Một dòng thông số đang lưu (cấp sản phẩm hoặc cấp phiên bản, đã quy về cùng dạng)
export type SpecItem = {
  id: number;
  attributeId: number;
  attributeName: string;
  unit: string | null;
  dataType: CategoryAttribute["dataType"];
  valueString: string | null;
  valueDecimal: number | null;
  valueBool: boolean | null;
  valueInt: number | null;
};

export type SpecActions = {
  pending: boolean;
  add: (input: AttributeInput) => Promise<unknown>;
  update: (id: number, input: Omit<AttributeInput, "attributeId">) => Promise<unknown>;
  remove: (id: number) => Promise<unknown>;
};

// Ô nhập theo kiểu thông số: có / không → ô chọn, số → ô số, còn lại ô chữ
export function ValueInput({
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

// Danh sách thông số: sửa / xóa giá trị đang có, thêm từ thư viện. Dùng chung cho cấp sản phẩm và cấp phiên bản.
// required: không xóa được (backend cũng chặn ở cấp sản phẩm); suggested: thông số danh mục gợi ý, đứng đầu ô thêm.
export function SpecListEditor({
  specs,
  library,
  actions,
  required = new Set<number>(),
  suggested = new Set<number>(),
  emptyText = "Chưa có thông số.",
}: {
  specs: SpecItem[];
  library: Attribute[];
  actions: SpecActions;
  required?: ReadonlySet<number>;
  suggested?: ReadonlySet<number>;
  emptyText?: string;
}) {
  const [drafts, setDrafts] = useState<Record<number, string>>({});
  const [adding, setAdding] = useState("");
  const [newValue, setNewValue] = useState("");
  const [error, setError] = useState<string | null>(null);
  // Thông số vừa tạo nhanh: có ngay trong ô chọn (trước khi thư viện tải lại)
  const [created, setCreated] = useState<Attribute[]>([]);

  const merged = [
    ...library,
    ...created.filter((item) => !library.some((other) => other.attributeId === item.attributeId)),
  ];
  const available = addableAttributes(merged, specs, suggested);
  const addingAttribute = available.find((item) => item.attributeId === Number(adding));

  const save = async (spec: SpecItem) => {
    setError(null);
    const raw = (drafts[spec.id] ?? attributeRawValue(spec)).trim();
    if (!raw) return setError(`Nhập giá trị cho ${spec.attributeName}, hoặc xóa thông số.`);
    const typed = toAttributeValue(spec.dataType, raw);
    if ("error" in typed) return setError(`${spec.attributeName}: ${typed.error}`);
    await actions
      .update(spec.id, typed.value)
      .then(() =>
        setDrafts((current) => {
          const next = { ...current };
          delete next[spec.id];
          return next;
        }),
      )
      .catch((e) => setError(errorMessage(e)));
  };

  return (
    <div className="space-y-4">
      {error ? <Alert tone="danger" title={error} /> : null}
      {specs.length === 0 ? <p className="text-sm text-muted-foreground">{emptyText}</p> : null}
      <ul className="space-y-2">
        {specs.map((spec) => {
          const draft = drafts[spec.id];
          const value = draft ?? attributeRawValue(spec);
          return (
            <li key={spec.id} className="flex flex-wrap items-center gap-3">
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
                  onChange={(next) => setDrafts((current) => ({ ...current, [spec.id]: next }))}
                />
              </div>
              <Button
                variant="outline"
                size="sm"
                disabled={draft === undefined || actions.pending}
                onClick={() => save(spec)}
              >
                Lưu
              </Button>
              <ConfirmButton
                disabled={actions.pending || required.has(spec.attributeId)}
                onConfirm={async () => {
                  await actions.remove(spec.id).catch((e) => setError(errorMessage(e)));
                }}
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
            await actions
              .add({ attributeId: addingAttribute.attributeId, ...typed.value })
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
                {required.has(item.attributeId) ? " (bắt buộc)" : suggested.has(item.attributeId) ? " (gợi ý)" : ""}
              </option>
            ))}
          </Select>
          {addingAttribute ? (
            <div className="min-w-48 flex-1">
              <ValueInput dataType={addingAttribute.dataType} label="Giá trị" value={newValue} onChange={setNewValue} />
            </div>
          ) : null}
          <Button type="submit" variant="outline" disabled={!addingAttribute || !newValue.trim() || actions.pending}>
            <Plus /> Thêm
          </Button>
        </form>
      ) : null}
      {/* Thông số chưa có trong thư viện: tạo ngay, chọn sẵn để nhập giá trị (không phải sang trang Thông số) */}
      <QuickCreateAttribute
        onCreated={(attribute) => {
          setCreated((current) => [...current, attribute]);
          setAdding(String(attribute.attributeId));
          setNewValue("");
        }}
      />
    </div>
  );
}

"use client";

import { Pencil, Plus, X } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Label, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney } from "@/lib/format";
import { useAddOnExclusions, useAddOnMutations, useAddOns } from "./addon-api";
import {
  ADDON_TEXT_MAX,
  AddOnInputType,
  INPUT_TYPE_LABEL,
  PACKAGING_EFFECT_LABEL,
  PRICING_BASIS_LABEL,
  addOnPayload,
  addOnToForm,
  emptyAddOnForm,
  validateAddOnForm,
  type AddOn,
  type AddOnForm,
} from "./addon-rules";
import { useAdminCategories } from "./taxonomy-api";

function priceText(addOn: AddOn) {
  if (addOn.inputType !== AddOnInputType.Choice) return formatMoney(addOn.price);
  const prices = addOn.choices.filter((choice) => choice.isActive).map((choice) => choice.price);
  return prices.length > 0 ? `${formatMoney(Math.min(...prices))} – ${formatMoney(Math.max(...prices))}` : "—";
}

// Danh sách + form add-on (Admin). Lọc theo danh mục; add-on của một sản phẩm cụ thể ghi rõ mã sản phẩm.
export function AddOnManager() {
  const categories = useAdminCategories();
  const [categoryId, setCategoryId] = useState<number | undefined>();
  const addOns = useAddOns({ categoryId });
  const { save, setActive, remove } = useAddOnMutations();
  const [editing, setEditing] = useState<AddOn | null | undefined>(undefined);
  const [error, setError] = useState<string | null>(null);
  const categoryName = new Map((categories.data ?? []).map((item) => [item.categoryID, item.categoryName]));

  const columns: Column<AddOn>[] = [
    {
      key: "name",
      header: "Dịch vụ",
      cell: (addOn) => (
        <div>
          <p className="font-medium">{addOn.name}</p>
          <p className="text-xs text-muted-foreground">
            {addOn.categoryId !== null ? (
              `Danh mục ${categoryName.get(addOn.categoryId) ?? `#${addOn.categoryId}`}`
            ) : (
              <Link href={`/admin/products/${addOn.productId}`} className="underline">
                {addOn.productName ?? `Sản phẩm #${addOn.productId}`}
              </Link>
            )}
            {" · "}
            {INPUT_TYPE_LABEL[addOn.inputType]}
          </p>
        </div>
      ),
    },
    { key: "price", header: "Giá", cell: priceText, className: "whitespace-nowrap" },
    { key: "basis", header: "Tính phí", cell: (addOn) => PRICING_BASIS_LABEL[addOn.pricingBasis] },
    {
      key: "status",
      header: "Trạng thái",
      cell: (addOn) => (
        <div className="flex flex-wrap gap-1">
          <Badge tone={addOn.isActive ? "success" : "neutral"}>{addOn.isActive ? "Đang bật" : "Đã tắt"}</Badge>
          {addOn.isRefundable ? null : <Badge tone="warning">Không hoàn tiền</Badge>}
          {addOn.packagingEffect !== 0 ? <Badge tone="info">Đóng gói</Badge> : null}
        </div>
      ),
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      className: "whitespace-nowrap",
      cell: (addOn) => (
        <div className="flex justify-end gap-1">
          <Button
            variant="outline"
            size="sm"
            loading={setActive.isPending && setActive.variables?.id === addOn.addOnId}
            onClick={() => setActive.mutate({ id: addOn.addOnId, active: !addOn.isActive })}
          >
            {addOn.isActive ? "Tắt" : "Bật"}
          </Button>
          <Button variant="ghost" size="sm" aria-label="Sửa dịch vụ" onClick={() => setEditing(addOn)}>
            <Pencil />
          </Button>
          <ConfirmButton
            onConfirm={async () => {
              setError(null);
              await remove.mutateAsync(addOn.addOnId).catch((e) => setError(errorMessage(e)));
            }}
          >
            Xóa
          </ConfirmButton>
        </div>
      ),
    },
  ];

  return (
    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[1fr_440px]">
      <div className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Select
            aria-label="Danh mục"
            className="w-56"
            value={categoryId ?? ""}
            onChange={(event) => setCategoryId(Number(event.target.value) || undefined)}
          >
            <option value="">Mọi dịch vụ</option>
            {(categories.data ?? []).map((item) => (
              <option key={item.categoryID} value={item.categoryID}>
                Dùng chung: {item.categoryName}
              </option>
            ))}
          </Select>
          <Button onClick={() => setEditing(null)}>
            <Plus /> Thêm dịch vụ
          </Button>
        </div>
        {addOns.isError ? <Alert tone="danger" title={errorMessage(addOns.error)} /> : null}
        {error ? <Alert tone="danger" title={error} /> : null}
        {setActive.isError ? <Alert tone="danger" title={errorMessage(setActive.error)} /> : null}
        <DataTable
          columns={columns}
          rows={addOns.data}
          rowKey={(addOn) => addOn.addOnId}
          isLoading={addOns.isPending}
          emptyTitle="Chưa có dịch vụ kèm theo"
        />
      </div>
      {editing !== undefined ? (
        <AddOnFormCard
          key={editing?.addOnId ?? "new"}
          initial={editing ? addOnToForm(editing) : emptyAddOnForm({ categoryId })}
          materialSku={editing?.materialSku ?? null}
          title={editing ? `Sửa ${editing.name}` : "Thêm dịch vụ"}
          onCancel={() => setEditing(undefined)}
          onSave={async (form) => {
            await save.mutateAsync({ id: editing?.addOnId ?? null, input: addOnPayload(form) });
            setEditing(undefined);
          }}
        />
      ) : null}
    </div>
  );
}

function Field({
  label,
  error,
  children,
  hint,
}: {
  label: string;
  error?: string;
  hint?: string;
  children: React.ReactNode;
}) {
  return (
    <div className="space-y-1.5">
      <Label>
        {label}
        {children}
      </Label>
      {error ? (
        <p className="text-xs text-danger">{error}</p>
      ) : hint ? (
        <p className="text-xs text-muted-foreground">{hint}</p>
      ) : null}
    </div>
  );
}

function AddOnFormCard({
  initial,
  materialSku,
  title,
  onSave,
  onCancel,
}: {
  initial: AddOnForm;
  materialSku: string | null;
  title: string;
  onSave: (form: AddOnForm) => Promise<void>;
  onCancel: () => void;
}) {
  const categories = useAdminCategories();
  const [form, setForm] = useState<AddOnForm>(initial);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const set = <K extends keyof AddOnForm>(key: K, value: AddOnForm[K]) =>
    setForm((current) => ({ ...current, [key]: value }));
  const setChoice = (index: number, patch: Partial<AddOnForm["choices"][number]>) =>
    set(
      "choices",
      form.choices.map((choice, i) => (i === index ? { ...choice, ...patch } : choice)),
    );
  const fieldClass = "mt-1.5 block";

  return (
    <Card className="xl:sticky xl:top-6">
      <CardHeader>
        <CardTitle>{title}</CardTitle>
        <CardDescription>Giá dịch vụ không được giảm theo khuyến mại.</CardDescription>
      </CardHeader>
      <CardContent>
        <form
          className="space-y-4"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            const found = validateAddOnForm(form);
            setErrors(found);
            setFormError(null);
            if (Object.keys(found).length > 0) return;
            setSaving(true);
            try {
              await onSave(form);
            } catch (error) {
              setFormError(errorMessage(error));
            } finally {
              setSaving(false);
            }
          }}
        >
          {formError ? <Alert tone="danger" title={formError} /> : null}
          <div className="flex gap-4 text-sm">
            <label className="flex items-center gap-2">
              <input type="radio" checked={form.scope === "category"} onChange={() => set("scope", "category")} /> Dùng
              chung cho danh mục
            </label>
            <label className="flex items-center gap-2">
              <input type="radio" checked={form.scope === "product"} onChange={() => set("scope", "product")} /> Một sản
              phẩm
            </label>
          </div>
          {form.scope === "category" ? (
            <Field label="Danh mục" error={errors.categoryId}>
              <Select
                className={fieldClass}
                value={form.categoryId}
                onChange={(e) => set("categoryId", e.target.value)}
              >
                <option value="">— Chọn danh mục —</option>
                {(categories.data ?? []).map((item) => (
                  <option key={item.categoryID} value={item.categoryID}>
                    {item.categoryName}
                  </option>
                ))}
              </Select>
            </Field>
          ) : (
            <Field label="Mã sản phẩm" error={errors.productId} hint="Số # ở danh sách sản phẩm">
              <Input
                className={fieldClass}
                type="number"
                min={1}
                value={form.productId}
                onChange={(e) => set("productId", e.target.value)}
              />
            </Field>
          )}
          <Field label="Tên dịch vụ" error={errors.name}>
            <Input
              className={fieldClass}
              maxLength={100}
              value={form.name}
              onChange={(e) => set("name", e.target.value)}
            />
          </Field>
          <Field label="Mô tả">
            <Textarea
              className={fieldClass}
              maxLength={500}
              value={form.description}
              onChange={(e) => set("description", e.target.value)}
            />
          </Field>
          <Field label="Khách chọn thế nào">
            <Select
              className={fieldClass}
              value={form.inputType}
              onChange={(e) => set("inputType", Number(e.target.value) as AddOnForm["inputType"])}
            >
              {Object.entries(INPUT_TYPE_LABEL).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
          {form.inputType === AddOnInputType.Text ? (
            <Field label="Số ký tự tối đa" error={errors.maxTextLength}>
              <Input
                className={fieldClass}
                type="number"
                min={1}
                max={ADDON_TEXT_MAX}
                value={form.maxTextLength}
                onChange={(e) => set("maxTextLength", e.target.value)}
              />
            </Field>
          ) : null}
          {form.inputType === AddOnInputType.Choice ? (
            <div className="space-y-2">
              <p className="text-sm font-medium">Lựa chọn</p>
              {form.choices.map((choice, index) => (
                <div key={choice.choiceId ?? `new-${index}`} className="flex items-center gap-2">
                  <Input
                    aria-label="Tên lựa chọn"
                    placeholder="Hộp đỏ"
                    maxLength={100}
                    value={choice.label}
                    onChange={(e) => setChoice(index, { label: e.target.value })}
                  />
                  <Input
                    aria-label="Giá"
                    className="w-32"
                    type="number"
                    min={0}
                    value={choice.price}
                    onChange={(e) => setChoice(index, { price: e.target.value })}
                  />
                  <label className="flex items-center gap-1 text-xs">
                    <input
                      type="checkbox"
                      checked={choice.isActive}
                      onChange={(e) => setChoice(index, { isActive: e.target.checked })}
                    />{" "}
                    Bật
                  </label>
                  {choice.choiceId === null ? (
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      aria-label="Bỏ lựa chọn"
                      onClick={() =>
                        set(
                          "choices",
                          form.choices.filter((_, i) => i !== index),
                        )
                      }
                    >
                      <X />
                    </Button>
                  ) : null}
                </div>
              ))}
              {errors.choices ? <p className="text-xs text-danger">{errors.choices}</p> : null}
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() =>
                  set("choices", [...form.choices, { choiceId: null, label: "", price: "", isActive: true }])
                }
              >
                <Plus /> Thêm lựa chọn
              </Button>
              <p className="text-xs text-muted-foreground">Lựa chọn đã lưu không xóa được (giữ cho đơn cũ), chỉ tắt.</p>
            </div>
          ) : (
            <Field label="Giá (VND)" error={errors.price}>
              <Input
                className={fieldClass}
                type="number"
                min={0}
                value={form.price}
                onChange={(e) => set("price", e.target.value)}
              />
            </Field>
          )}
          <Field label="Tính phí">
            <Select
              className={fieldClass}
              value={form.pricingBasis}
              onChange={(e) => set("pricingBasis", Number(e.target.value) as 0 | 1)}
            >
              {Object.entries(PRICING_BASIS_LABEL).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
          <div className="space-y-2 text-sm">
            <label className="flex items-center gap-2">
              <input
                type="checkbox"
                checked={form.isRefundable}
                onChange={(e) => set("isRefundable", e.target.checked)}
              />{" "}
              Hoàn tiền dịch vụ khi trả hàng
            </label>
            <label className="flex items-center gap-2">
              <input
                type="checkbox"
                checked={form.isPersonalised}
                onChange={(e) => set("isPersonalised", e.target.checked)}
              />{" "}
              Hàng cá nhân hóa (không nhận trả vì đổi ý)
            </label>
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={form.isActive} onChange={(e) => set("isActive", e.target.checked)} /> Đang
              bật
            </label>
          </div>

          <details className="rounded-xl bg-muted/50 p-3">
            <summary className="cursor-pointer text-sm font-medium">Vật tư và đóng gói</summary>
            <div className="mt-3 space-y-3">
              <div className="grid grid-cols-2 gap-3">
                <Field
                  label="Mã phiên bản vật tư"
                  hint={materialSku ? `Đang dùng: ${materialSku}` : "Bỏ trống = không trừ tồn"}
                >
                  <Input
                    className={fieldClass}
                    type="number"
                    min={1}
                    value={form.materialVariantId}
                    onChange={(e) => set("materialVariantId", e.target.value)}
                  />
                </Field>
                <Field label="Số vật tư mỗi lần">
                  <Input
                    className={fieldClass}
                    type="number"
                    min={1}
                    value={form.materialQuantity}
                    onChange={(e) => set("materialQuantity", e.target.value)}
                  />
                </Field>
              </div>
              <Field label="Ảnh hưởng đóng gói">
                <Select
                  className={fieldClass}
                  value={form.packagingEffect}
                  onChange={(e) => set("packagingEffect", Number(e.target.value) as 0 | 1 | 2)}
                >
                  {Object.entries(PACKAGING_EFFECT_LABEL).map(([value, label]) => (
                    <option key={value} value={value}>
                      {label}
                    </option>
                  ))}
                </Select>
              </Field>
              {form.packagingEffect !== 0 ? (
                <div className="grid grid-cols-2 gap-3">
                  {(
                    [
                      ["packagingWeight", "Cân nặng (g)"],
                      ["packagingLength", "Dài (cm)"],
                      ["packagingWidth", "Rộng (cm)"],
                      ["packagingHeight", "Cao (cm)"],
                    ] as const
                  ).map(([key, label]) => (
                    <Field key={key} label={label} error={errors[key]}>
                      <Input
                        className={fieldClass}
                        type="number"
                        min={0}
                        value={form[key]}
                        onChange={(e) => set(key, e.target.value)}
                      />
                    </Field>
                  ))}
                  {form.packagingEffect === 2 ? (
                    <Field label="Tối đa mỗi kiện" hint="Bỏ trống = không giới hạn riêng">
                      <Input
                        className={fieldClass}
                        type="number"
                        min={1}
                        value={form.maxUnitsPerParcel}
                        onChange={(e) => set("maxUnitsPerParcel", e.target.value)}
                      />
                    </Field>
                  ) : null}
                </div>
              ) : null}
            </div>
          </details>

          <div className="flex gap-2">
            <Button type="submit" loading={saving}>
              Lưu
            </Button>
            <Button type="button" variant="ghost" onClick={onCancel}>
              Hủy
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  );
}

// Trên trang sản phẩm: add-on riêng của sản phẩm + tắt add-on dùng chung của danh mục cho riêng sản phẩm này
export function ProductAddOns({ productId, categoryId }: { productId: number; categoryId: number }) {
  const own = useAddOns({ productId });
  const shared = useAddOns({ categoryId });
  const { query: exclusions, set } = useAddOnExclusions(productId);
  const excluded = new Set((exclusions.data ?? []).map((item) => item.addOnId));

  return (
    <Card>
      <CardHeader>
        <CardTitle>Dịch vụ kèm theo</CardTitle>
        <CardDescription>
          Thêm / sửa dịch vụ ở{" "}
          <Link href="/admin/addons" className="underline">
            Dịch vụ kèm theo
          </Link>
          .
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {set.isError ? <Alert tone="danger" title={errorMessage(set.error)} /> : null}
        <div className="space-y-1">
          <p className="text-sm font-medium">Riêng của sản phẩm</p>
          {own.data?.length ? (
            <ul className="flex flex-wrap gap-2">
              {own.data.map((addOn) => (
                <li key={addOn.addOnId}>
                  <Badge tone={addOn.isActive ? "neutral" : "warning"}>
                    {addOn.name} · {priceText(addOn)}
                  </Badge>
                </li>
              ))}
            </ul>
          ) : (
            <p className="text-sm text-muted-foreground">Không có.</p>
          )}
        </div>
        <div className="space-y-1">
          <p className="text-sm font-medium">Dùng chung của danh mục (bỏ chọn để tắt cho sản phẩm này)</p>
          {shared.data?.length ? (
            <div className="flex flex-wrap gap-4">
              {shared.data.map((addOn) => (
                <label key={addOn.addOnId} className="flex items-center gap-2 text-sm">
                  <input
                    type="checkbox"
                    disabled={set.isPending}
                    checked={!excluded.has(addOn.addOnId)}
                    onChange={(event) => {
                      const next = new Set(excluded);
                      if (event.target.checked) next.delete(addOn.addOnId);
                      else next.add(addOn.addOnId);
                      set.mutate([...next]);
                    }}
                  />
                  {addOn.name}
                  {addOn.isActive ? null : <span className="text-muted-foreground">(đang tắt)</span>}
                </label>
              ))}
            </div>
          ) : (
            <p className="text-sm text-muted-foreground">Danh mục chưa có dịch vụ dùng chung.</p>
          )}
        </div>
      </CardContent>
    </Card>
  );
}

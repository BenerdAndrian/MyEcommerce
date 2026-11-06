"use client";

import { Plus, X } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { DataTable, type Column } from "@/components/common/data-table";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney, formatNumber } from "@/lib/format";
import { useProductOptions, useProductVariants, useVariantAction, type VariantAction } from "./variant-api";
import {
  MAX_COMBINATIONS,
  OPTION_NAME_MAX,
  OPTION_VALUE_MAX,
  SKU_PREFIX_MAX,
  combinationCount,
  parseValueList,
  variantLabel,
  type AdminOption,
  type AdminVariant,
} from "./variant-rules";
import { BarcodeField } from "./barcode-field";
import { CategoryAttributeFields } from "./category-attribute-fields";
import { useCategoryTemplates } from "./product-admin-api";
import { SKU_MAX, attributesOfLevel, toAttributeInputs, type CategoryAttribute } from "./product-rules";

type Run = (action: VariantAction, done: string) => Promise<boolean>;

// Option (màu, size…) và phiên bản (thứ thật sự được bán: giá, SKU, mã vạch) của một sản phẩm.
// Luật tổ hợp (mỗi phiên bản đủ mọi option, không trùng tổ hợp, giới hạn số tổ hợp) do backend kiểm; màn hình báo lỗi backend.
export function VariantManager({ productId, categoryId }: { productId: number; categoryId: number }) {
  const options = useProductOptions(productId);
  // Thông số cấp phiên bản của danh mục: nhập khi tạo phiên bản (bắt buộc thì backend chặn nếu thiếu)
  const templates = useCategoryTemplates(categoryId);
  const variantAttributes = attributesOfLevel(templates.data?.attributes ?? [], 1);
  const variants = useProductVariants(productId);
  const action = useVariantAction(productId);
  const [message, setMessage] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const run: Run = async (input, done) => {
    setMessage(null);
    try {
      const result = await action.mutateAsync(input);
      setMessage({
        tone: "success",
        text: result
          ? `Đã tạo ${result.created.length} phiên bản, bỏ qua ${result.skippedExisting} tổ hợp đã có.`
          : done,
      });
      return true;
    } catch (error) {
      setMessage({ tone: "danger", text: errorMessage(error) });
      return false;
    }
  };

  if (options.isPending || variants.isPending) return <Skeleton className="h-64" />;
  if (options.isError) return <Alert tone="danger" title={errorMessage(options.error)} />;
  if (variants.isError) return <Alert tone="danger" title={errorMessage(variants.error)} />;

  const optionList = options.data.toSorted((a, b) => a.sortOrder - b.sortOrder);
  return (
    <div className="space-y-6">
      {message ? <Alert tone={message.tone} title={message.text} /> : null}
      <OptionsCard options={optionList} hasVariants={variants.data.length > 0} pending={action.isPending} run={run} />
      {optionList.length > 0 ? (
        <GenerateCard options={optionList} attributes={variantAttributes} pending={action.isPending} run={run} />
      ) : variants.data.length === 0 ? (
        <DefaultVariantCard attributes={variantAttributes} pending={action.isPending} run={run} />
      ) : null}
      <VariantsCard options={optionList} variants={variants.data} pending={action.isPending} run={run} />
    </div>
  );
}

function OptionsCard({
  options,
  hasVariants,
  pending,
  run,
}: {
  options: AdminOption[];
  hasVariants: boolean;
  pending: boolean;
  run: Run;
}) {
  const [name, setName] = useState("");
  const [values, setValues] = useState("");
  const [existing, setExisting] = useState("");
  const [newValues, setNewValues] = useState<Record<number, string>>({});

  return (
    <Card>
      <CardHeader>
        <CardTitle>Tùy chọn</CardTitle>
        <CardDescription>
          Ví dụ Màu (Đen, Trắng), Size (M, L). Mỗi phiên bản chọn một giá trị của mỗi tùy chọn.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-5">
        {options.map((option) => (
          <div key={option.productOptionID} className="space-y-2 rounded-xl border border-border p-3">
            <div className="flex items-center justify-between gap-2">
              <p className="font-medium">{option.name}</p>
              <ConfirmButton
                disabled={pending}
                onConfirm={async () => {
                  await run(
                    { kind: "deleteOption", optionId: option.productOptionID },
                    `Đã xóa tùy chọn ${option.name}.`,
                  );
                }}
              >
                Xóa tùy chọn
              </ConfirmButton>
            </div>
            <ul className="flex flex-wrap gap-2">
              {option.values.map((value) => (
                <li key={value.optionValueID}>
                  <Badge className="gap-1.5 py-1 pr-1.5">
                    {value.value}
                    <button
                      type="button"
                      disabled={pending}
                      aria-label={`Xóa giá trị ${value.value}`}
                      className="rounded-full p-0.5 hover:bg-foreground/10 disabled:opacity-50"
                      onClick={() =>
                        run({ kind: "deleteValue", valueId: value.optionValueID }, `Đã xóa ${value.value}.`)
                      }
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
                const value = (newValues[option.productOptionID] ?? "").trim();
                if (!value) return;
                const ok = await run(
                  { kind: "addValue", optionId: option.productOptionID, value },
                  `Đã thêm ${value}.`,
                );
                if (ok) setNewValues((current) => ({ ...current, [option.productOptionID]: "" }));
              }}
            >
              <Input
                aria-label={`Giá trị mới cho ${option.name}`}
                placeholder="Giá trị mới"
                maxLength={OPTION_VALUE_MAX}
                value={newValues[option.productOptionID] ?? ""}
                onChange={(event) =>
                  setNewValues((current) => ({ ...current, [option.productOptionID]: event.target.value }))
                }
              />
              <Button type="submit" variant="outline" disabled={pending}>
                <Plus /> Thêm
              </Button>
            </form>
          </div>
        ))}

        <form
          className="space-y-3 rounded-xl bg-muted/50 p-3"
          onSubmit={async (event) => {
            event.preventDefault();
            if (!name.trim()) return;
            const ok = await run(
              {
                kind: "addOption",
                name: name.trim(),
                values: parseValueList(values),
                valueForExistingVariants: hasVariants ? existing.trim() || null : null,
              },
              `Đã thêm tùy chọn ${name.trim()}.`,
            );
            if (ok) {
              setName("");
              setValues("");
              setExisting("");
            }
          }}
        >
          <p className="text-sm font-medium">Thêm tùy chọn</p>
          <div className="grid gap-3 md:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="option-name">Tên</Label>
              <Input
                id="option-name"
                placeholder="Màu"
                maxLength={OPTION_NAME_MAX}
                value={name}
                onChange={(event) => setName(event.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="option-values">Giá trị (cách nhau bằng dấu phẩy)</Label>
              <Input
                id="option-values"
                placeholder="Đen, Trắng"
                value={values}
                onChange={(event) => setValues(event.target.value)}
              />
            </div>
            {hasVariants ? (
              <div className="space-y-1.5 md:col-span-2">
                <Label htmlFor="option-existing">Giá trị cho các phiên bản đang có</Label>
                <Input
                  id="option-existing"
                  placeholder="vd. Đen"
                  maxLength={OPTION_VALUE_MAX}
                  value={existing}
                  onChange={(event) => setExisting(event.target.value)}
                />
                <p className="text-xs text-muted-foreground">
                  Bắt buộc khi sản phẩm đã có phiên bản: mọi phiên bản hiện có nhận giá trị này (giữ SKU, tồn, lịch sử).
                </p>
              </div>
            ) : null}
          </div>
          <Button type="submit" variant="outline" disabled={pending || !name.trim()}>
            <Plus /> Thêm tùy chọn
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}

// Sinh phiên bản theo tổ hợp giá trị đã chọn; tổ hợp đã có được backend bỏ qua (gọi lại an toàn)
// Ô thông số cấp phiên bản dùng chung cho thẻ sinh tổ hợp và thẻ phiên bản mặc định
function useVariantAttributeValues(attributes: CategoryAttribute[]) {
  const [values, setValues] = useState<Record<number, string>>({});
  const [errors, setErrors] = useState<Record<number, string>>({});
  const fields =
    attributes.length > 0 ? (
      <div className="space-y-2">
        <p className="text-sm font-medium">Thông số của phiên bản (áp cho mọi phiên bản tạo lần này, sửa riêng sau)</p>
        <CategoryAttributeFields
          idPrefix="new-variant-attribute"
          attributes={attributes}
          values={values}
          errors={errors}
          onChange={(id, value) => setValues((current) => ({ ...current, [id]: value }))}
        />
      </div>
    ) : null;
  // null = còn lỗi (đã hiện dưới ô)
  const collect = () => {
    const result = toAttributeInputs(attributes, values, 1);
    setErrors(result.errors);
    return Object.keys(result.errors).length > 0 ? null : result.inputs;
  };
  return { fields, collect, reset: () => setValues({}) };
}

function GenerateCard({
  options,
  attributes,
  pending,
  run,
}: {
  options: AdminOption[];
  attributes: CategoryAttribute[];
  pending: boolean;
  run: Run;
}) {
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const [price, setPrice] = useState("");
  const [prefix, setPrefix] = useState("");
  const specs = useVariantAttributeValues(attributes);
  const count = combinationCount(options, selected);
  const priceValue = Number(price);
  const valid = count > 0 && count <= MAX_COMBINATIONS && price.trim() !== "" && priceValue >= 0;

  const toggle = (id: number) =>
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  return (
    <Card>
      <CardHeader>
        <CardTitle>Tạo phiên bản theo tổ hợp</CardTitle>
        <CardDescription>
          Chọn giá trị của từng tùy chọn; mỗi tổ hợp thành một phiên bản cùng giá, sửa giá riêng sau.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {options.map((option) => (
          <fieldset key={option.productOptionID} className="space-y-2">
            <legend className="text-sm font-medium">{option.name}</legend>
            <div className="flex flex-wrap gap-3">
              {option.values.map((value) => (
                <label key={value.optionValueID} className="flex items-center gap-1.5 text-sm">
                  <input
                    type="checkbox"
                    checked={selected.has(value.optionValueID)}
                    onChange={() => toggle(value.optionValueID)}
                  />
                  {value.value}
                </label>
              ))}
            </div>
          </fieldset>
        ))}
        <div className="grid gap-3 md:grid-cols-2">
          <div className="space-y-1.5">
            <Label htmlFor="generate-price">Giá bán (VND)</Label>
            <Input id="generate-price" type="number" min={0} value={price} onChange={(e) => setPrice(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="generate-prefix">Tiền tố SKU (không bắt buộc)</Label>
            <Input
              id="generate-prefix"
              placeholder="AO"
              maxLength={SKU_PREFIX_MAX}
              value={prefix}
              onChange={(e) => setPrefix(e.target.value)}
            />
          </div>
        </div>
        {specs.fields}
        <div className="flex flex-wrap items-center gap-3">
          <Button
            disabled={!valid || pending}
            loading={pending}
            onClick={async () => {
              const attributeInputs = specs.collect();
              if (!attributeInputs) return;
              const ok = await run(
                {
                  kind: "generate",
                  optionValueIds: [...selected],
                  price: priceValue,
                  skuPrefix: prefix.trim() || null,
                  attributes: attributeInputs,
                },
                "",
              );
              if (ok) {
                setSelected(new Set());
                specs.reset();
              }
            }}
          >
            Tạo {count > 0 ? count : ""} phiên bản
          </Button>
          {count > MAX_COMBINATIONS ? (
            <p className="text-sm text-danger">Tối đa {MAX_COMBINATIONS} tổ hợp mỗi lần.</p>
          ) : null}
        </div>
      </CardContent>
    </Card>
  );
}

// Sản phẩm không tùy chọn mà chưa có phiên bản (vd. tạo với "có tùy chọn" rồi đổi ý): tạo phiên bản mặc định
function DefaultVariantCard({
  attributes,
  pending,
  run,
}: {
  attributes: CategoryAttribute[];
  pending: boolean;
  run: Run;
}) {
  const [price, setPrice] = useState("");
  const [sku, setSku] = useState("");
  const specs = useVariantAttributeValues(attributes);
  return (
    <Card>
      <CardHeader>
        <CardTitle>Phiên bản mặc định</CardTitle>
        <CardDescription>
          Sản phẩm chưa có phiên bản nên chưa bán được. Thêm tùy chọn ở trên, hoặc tạo một phiên bản duy nhất.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {specs.fields}
        <div className="flex flex-wrap items-end gap-3">
          <div className="space-y-1.5">
            <Label htmlFor="default-price">Giá bán (VND)</Label>
            <Input id="default-price" type="number" min={0} value={price} onChange={(e) => setPrice(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="default-sku">SKU (bỏ trống → tự sinh)</Label>
            <Input id="default-sku" maxLength={SKU_MAX} value={sku} onChange={(e) => setSku(e.target.value)} />
          </div>
          <Button
            disabled={pending || price.trim() === "" || Number(price) < 0}
            onClick={() => {
              const attributeInputs = specs.collect();
              if (!attributeInputs) return;
              void run(
                { kind: "createDefault", price: Number(price), sku: sku.trim() || null, attributes: attributeInputs },
                "Đã tạo phiên bản mặc định.",
              );
            }}
          >
            Tạo phiên bản
          </Button>
        </div>
      </CardContent>
    </Card>
  );
}

function VariantsCard({
  options,
  variants,
  pending,
  run,
}: {
  options: AdminOption[];
  variants: AdminVariant[];
  pending: boolean;
  run: Run;
}) {
  const [editingId, setEditingId] = useState<number | null>(null);

  const columns: Column<AdminVariant>[] = [
    {
      key: "name",
      header: "Phiên bản",
      cell: (variant) => <span className="font-medium">{variantLabel(variant, options)}</span>,
    },
    {
      key: "sku",
      header: "SKU / mã vạch",
      cell: (variant) => (
        <div className="text-xs">
          <p className="font-mono">{variant.sku}</p>
          {variant.barcode ? <p className="text-muted-foreground">{variant.barcode}</p> : null}
        </div>
      ),
    },
    { key: "price", header: "Giá", align: "right", cell: (variant) => formatMoney(variant.price) },
    { key: "sold", header: "Đã bán", align: "right", cell: (variant) => formatNumber(variant.soldQuantity) },
    {
      key: "status",
      header: "Trạng thái",
      cell: (variant) => (
        <Badge tone={variant.isActive ? "success" : "neutral"}>{variant.isActive ? "Đang bán" : "Ngừng bán"}</Badge>
      ),
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      className: "whitespace-nowrap",
      cell: (variant) => (
        <div className="flex justify-end gap-1">
          <Button variant="ghost" size="sm" onClick={() => setEditingId(variant.productVariantID)}>
            Sửa
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={pending}
            onClick={() =>
              run(
                { kind: "setVariantActive", variantId: variant.productVariantID, active: !variant.isActive },
                variant.isActive ? "Đã ngừng bán phiên bản." : "Đã mở bán phiên bản.",
              )
            }
          >
            {variant.isActive ? "Ngừng bán" : "Mở bán"}
          </Button>
          <ConfirmButton
            disabled={pending}
            onConfirm={async () => {
              await run({ kind: "deleteVariant", variantId: variant.productVariantID }, "Đã xóa phiên bản.");
            }}
          >
            Xóa
          </ConfirmButton>
        </div>
      ),
    },
  ];

  const editing = variants.find((variant) => variant.productVariantID === editingId);
  return (
    <Card>
      <CardHeader>
        <CardTitle>Phiên bản ({variants.length})</CardTitle>
        <CardDescription>
          Phiên bản đã có đơn / tồn kho không xóa được — hãy ngừng bán. Tồn kho nhập ở màn kho.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <DataTable
          columns={columns}
          rows={variants}
          rowKey={(variant) => variant.productVariantID}
          emptyTitle="Chưa có phiên bản"
        />
        {editing ? (
          <VariantEditForm
            key={editing.productVariantID}
            variant={editing}
            label={variantLabel(editing, options)}
            pending={pending}
            run={run}
            onDone={() => setEditingId(null)}
          />
        ) : null}
      </CardContent>
    </Card>
  );
}

function VariantEditForm({
  variant,
  label,
  pending,
  run,
  onDone,
}: {
  variant: AdminVariant;
  label: string;
  pending: boolean;
  run: Run;
  onDone: () => void;
}) {
  const [sku, setSku] = useState(variant.sku);
  const [barcode, setBarcode] = useState(variant.barcode ?? "");
  const [price, setPrice] = useState(String(variant.price));
  const valid = sku.trim() !== "" && price.trim() !== "" && Number(price) >= 0;

  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        const ok = await run(
          {
            kind: "updateVariant",
            variantId: variant.productVariantID,
            sku: sku.trim(),
            barcode: barcode.trim(),
            price: Number(price),
            optionValueIds: variant.optionValues,
          },
          `Đã lưu phiên bản ${label}.`,
        );
        if (ok) onDone();
      }}
    >
      <p className="text-sm font-medium">Sửa phiên bản {label}</p>
      <div className="grid gap-3 md:grid-cols-3">
        <div className="space-y-1.5">
          <Label htmlFor="variant-sku">SKU</Label>
          <Input id="variant-sku" maxLength={SKU_MAX} value={sku} onChange={(e) => setSku(e.target.value)} />
        </div>
        <div className="space-y-1.5 md:col-span-3">
          <Label htmlFor="variant-barcode">Mã vạch</Label>
          <BarcodeField
            id="variant-barcode"
            value={barcode}
            onChange={setBarcode}
            emptyHint="Bỏ trống = phiên bản không có mã."
          />
        </div>
        <div className="space-y-1.5">
          <Label htmlFor="variant-price">Giá bán (VND)</Label>
          <Input id="variant-price" type="number" min={0} value={price} onChange={(e) => setPrice(e.target.value)} />
        </div>
      </div>
      <div className="flex gap-2">
        <Button type="submit" disabled={!valid || pending} loading={pending}>
          Lưu
        </Button>
        <Button type="button" variant="ghost" onClick={onDone}>
          Hủy
        </Button>
      </div>
    </form>
  );
}

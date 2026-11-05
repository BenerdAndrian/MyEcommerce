"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { FormProvider, useFieldArray, useForm, useWatch } from "react-hook-form";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { useCategoryTemplates, useProductMutations, useWarehouses, type AdminProduct } from "./product-admin-api";
import {
  PRODUCT_DESCRIPTION_MAX,
  PRODUCT_NAME_MAX,
  PRODUCT_TYPE,
  SKU_MAX,
  STOCK_TRACKING_LABEL,
  acceptsInitialStock,
  productFormSchema,
  attributesOfLevel,
  productLevelAttributes,
  toAttributeInputs,
  toCreatePayload,
  toUpdatePayload,
  type CategoryAttribute,
  type ProductFormValues,
} from "./product-rules";
import { CategoryAttributeFields } from "./category-attribute-fields";
import { useAdminBrands, useAdminCategories } from "./taxonomy-api";

function initialValues(product: AdminProduct | null): ProductFormValues {
  return {
    productName: product?.productName ?? "",
    description: product?.description ?? "",
    categoryId: product ? String(product.categoryID) : "",
    brandId: product?.brandId ? String(product.brandId) : "",
    productType: String(product?.productType ?? 0) as ProductFormValues["productType"],
    stockTracking: String(product?.stockTracking ?? 0) as ProductFormValues["stockTracking"],
    changeOfMindReturnable: product?.changeOfMindReturnable ?? true,
    isActive: product?.isActive ?? true,
    hasOptions: false,
    price: "",
    sku: "",
    stocks: [],
  };
}

// Tạo (product = null) hoặc sửa thông tin chung của sản phẩm.
// Tạo mới không có tùy chọn → backend tạo luôn phiên bản mặc định từ giá / SKU / tồn đầu kỳ;
// có tùy chọn → tạo xong sang trang chi tiết để thêm option và phiên bản.
export function ProductForm({ product }: { product: AdminProduct | null }) {
  const router = useRouter();
  const creating = product === null;
  const categories = useAdminCategories();
  const brands = useAdminBrands({ page: 1 });
  const warehouses = useWarehouses();
  const { create, update } = useProductMutations();
  const [formError, setFormError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [attributeValues, setAttributeValues] = useState<Record<number, string>>({});
  const [attributeErrors, setAttributeErrors] = useState<Record<number, string>>({});
  const [variantValues, setVariantValues] = useState<Record<number, string>>({});
  const [variantErrors, setVariantErrors] = useState<Record<number, string>>({});

  const form = useForm<ProductFormValues>({
    resolver: zodResolver(productFormSchema),
    defaultValues: initialValues(product),
  });
  const stocks = useFieldArray({ control: form.control, name: "stocks" });
  const [categoryId, hasOptions, stockTracking] = useWatch({
    control: form.control,
    name: ["categoryId", "hasOptions", "stockTracking"],
  });
  const templates = useCategoryTemplates(creating && Number(categoryId) > 0 ? Number(categoryId) : null);
  const attributes = productLevelAttributes(templates.data?.attributes ?? []);
  // Không tùy chọn → backend tạo phiên bản mặc định ngay: thông số cấp phiên bản của danh mục nhập ở đây
  const variantAttributes = hasOptions ? [] : attributesOfLevel(templates.data?.attributes ?? [], 1);

  // Mỗi kho một ô tồn đầu kỳ (chỉ khi tạo mới); kho tải xong sau khi form đã dựng → bổ sung dòng còn thiếu
  const { replace: replaceStocks } = stocks;
  useEffect(() => {
    if (creating && warehouses.data)
      replaceStocks(warehouses.data.map((warehouse) => ({ warehouseId: warehouse.warehouseID, quantity: "" })));
  }, [creating, warehouses.data, replaceStocks]);

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null);
    setSaved(false);
    try {
      if (creating) {
        const { inputs, errors } = toAttributeInputs(attributes, attributeValues);
        const variant = toAttributeInputs(variantAttributes, variantValues, 1);
        setAttributeErrors(errors);
        setVariantErrors(variant.errors);
        if (Object.keys(errors).length > 0 || Object.keys(variant.errors).length > 0) return;
        const created = await create.mutateAsync({
          ...toCreatePayload(values),
          attributes: inputs,
          variantAttributes: variant.inputs,
        });
        router.push(`/admin/products/${created.productID}`);
      } else {
        await update.mutateAsync({ id: product.productID, input: toUpdatePayload(values) });
        form.reset(values);
        setSaved(true);
      }
    } catch (error) {
      if (!applyServerErrors(error, form.setError, { categoryID: "categoryId" })) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="space-y-6" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        {saved ? <Alert tone="success" title="Đã lưu thông tin sản phẩm." /> : null}

        <Card>
          <CardHeader>
            <CardTitle>Thông tin chung</CardTitle>
          </CardHeader>
          <CardContent className="grid gap-4 md:grid-cols-2">
            <FormField<ProductFormValues> name="productName" label="Tên sản phẩm" required className="md:col-span-2">
              <Input maxLength={PRODUCT_NAME_MAX} />
            </FormField>
            <FormField<ProductFormValues> name="description" label="Mô tả ngắn" className="md:col-span-2">
              <Textarea maxLength={PRODUCT_DESCRIPTION_MAX} />
            </FormField>
            <FormField<ProductFormValues> name="categoryId" label="Danh mục" required>
              <Select>
                <option value="">— Chọn danh mục —</option>
                {(categories.data ?? []).map((item) => (
                  <option key={item.categoryID} value={item.categoryID}>
                    {item.categoryName}
                  </option>
                ))}
              </Select>
            </FormField>
            <FormField<ProductFormValues> name="brandId" label="Thương hiệu">
              <Select>
                <option value="">— Không có —</option>
                {(brands.data?.items ?? []).map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.name}
                  </option>
                ))}
              </Select>
            </FormField>
            <FormField<ProductFormValues> name="productType" label="Loại">
              <Select>
                {Object.entries(PRODUCT_TYPE).map(([value, { label }]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </FormField>
            <FormField<ProductFormValues>
              name="stockTracking"
              label="Theo dõi tồn"
              hint={creating ? undefined : "Đổi sang không có tồn riêng cần tồn = 0 ở mọi kho."}
            >
              <Select>
                {Object.entries(STOCK_TRACKING_LABEL).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </FormField>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" {...form.register("isActive")} /> Đang bán (hiện trên cửa hàng)
            </label>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" {...form.register("changeOfMindReturnable")} /> Nhận trả vì đổi ý / không giống
              hình
            </label>
          </CardContent>
        </Card>

        {creating ? (
          <Card>
            <CardHeader>
              <CardTitle>Giá và tồn kho</CardTitle>
              <CardDescription>
                Sản phẩm có nhiều phiên bản (màu, size…) thì bật tùy chọn: tạo xong sẽ thêm option và giá từng phiên
                bản.
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <label className="flex items-center gap-2 text-sm">
                <input type="checkbox" {...form.register("hasOptions")} /> Sản phẩm có tùy chọn (nhiều phiên bản)
              </label>
              {hasOptions ? null : (
                <div className="grid gap-4 md:grid-cols-2">
                  <FormField<ProductFormValues> name="price" label="Giá bán (VND)" required>
                    <Input type="number" min={0} inputMode="numeric" />
                  </FormField>
                  <FormField<ProductFormValues> name="sku" label="SKU" hint="Bỏ trống → tự sinh">
                    <Input maxLength={SKU_MAX} />
                  </FormField>
                </div>
              )}
              {acceptsInitialStock({ hasOptions, stockTracking }) && stocks.fields.length > 0 ? (
                <div className="space-y-2">
                  <p className="text-sm font-medium">Tồn đầu kỳ theo kho (không bắt buộc)</p>
                  <div className="grid gap-3 md:grid-cols-2">
                    {stocks.fields.map((field, index) => (
                      <FormField<ProductFormValues>
                        key={field.id}
                        name={`stocks.${index}.quantity`}
                        label={
                          warehouses.data?.find((item) => item.warehouseID === field.warehouseId)?.warehouseName ??
                          `Kho #${field.warehouseId}`
                        }
                      >
                        <Input type="number" min={0} inputMode="numeric" />
                      </FormField>
                    ))}
                  </div>
                </div>
              ) : null}
            </CardContent>
          </Card>
        ) : null}

        {creating && attributes.length > 0 ? (
          <AttributesCard
            title="Thông số kỹ thuật"
            description="Theo mẫu của danh mục đã chọn."
            idPrefix="attribute"
            attributes={attributes}
            values={attributeValues}
            errors={attributeErrors}
            onChange={(id, value) => setAttributeValues((current) => ({ ...current, [id]: value }))}
          />
        ) : null}

        {creating && variantAttributes.length > 0 ? (
          <AttributesCard
            title="Thông số của phiên bản"
            description="Thông số cấp phiên bản theo mẫu của danh mục, lưu vào phiên bản mặc định."
            idPrefix="variant-attribute"
            attributes={variantAttributes}
            values={variantValues}
            errors={variantErrors}
            onChange={(id, value) => setVariantValues((current) => ({ ...current, [id]: value }))}
          />
        ) : null}

        <div className="flex gap-2">
          <Button type="submit" loading={form.formState.isSubmitting}>
            {creating ? "Tạo sản phẩm" : "Lưu thay đổi"}
          </Button>
          {creating ? (
            <Button type="button" variant="ghost" onClick={() => router.push("/admin/products")}>
              Hủy
            </Button>
          ) : null}
        </div>
      </form>
    </FormProvider>
  );
}

// Thông số theo mẫu của danh mục (cấp sản phẩm, hoặc cấp phiên bản cho phiên bản mặc định); ô bắt buộc do danh mục quy định
function AttributesCard({
  title,
  description,
  idPrefix,
  attributes,
  values,
  errors,
  onChange,
}: {
  title: string;
  description: string;
  idPrefix: string;
  attributes: CategoryAttribute[];
  values: Record<number, string>;
  errors: Record<number, string>;
  onChange: (attributeId: number, value: string) => void;
}) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>{title}</CardTitle>
        <CardDescription>{description}</CardDescription>
      </CardHeader>
      <CardContent>
        <CategoryAttributeFields
          idPrefix={idPrefix}
          attributes={attributes}
          values={values}
          errors={errors}
          onChange={onChange}
        />
      </CardContent>
    </Card>
  );
}

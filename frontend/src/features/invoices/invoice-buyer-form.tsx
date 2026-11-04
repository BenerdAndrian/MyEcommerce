"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useState } from "react";
import { FormProvider, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { applyServerErrors } from "@/lib/forms";
import { BuyerType, type InvoiceBuyer } from "./invoice-api";

// Khớp InvoiceBuyerRules của backend (backend vẫn kiểm lại): công ty cần tên + MST 10 số (hoặc 10-3) + địa chỉ;
// cá nhân: MST cá nhân 10 số hoặc số định danh 12 số (không bắt buộc)
const COMPANY_TAX = /^\d{10}(-\d{3})?$/;
const PERSONAL_TAX = /^(\d{10}|\d{12})$/;

export const buyerSchema = z
  .object({
    buyerType: z.union([z.literal(0), z.literal(1)]),
    name: z.string().max(200),
    taxCode: z.string().max(20),
    address: z.string().max(500),
    email: z.union([z.literal(""), z.string().email("Email không hợp lệ.")]),
  })
  .superRefine((v, ctx) => {
    const tax = v.taxCode.trim();
    if (v.buyerType === BuyerType.Company) {
      if (!v.name.trim()) ctx.addIssue({ code: "custom", path: ["name"], message: "Nhập tên đơn vị." });
      if (!COMPANY_TAX.test(tax)) ctx.addIssue({ code: "custom", path: ["taxCode"], message: "Mã số thuế gồm 10 số (chi nhánh: 10 số-3 số)." });
      if (!v.address.trim()) ctx.addIssue({ code: "custom", path: ["address"], message: "Nhập địa chỉ đơn vị." });
    } else if (tax && !PERSONAL_TAX.test(tax)) {
      ctx.addIssue({ code: "custom", path: ["taxCode"], message: "MST cá nhân 10 số hoặc số định danh 12 số." });
    }
  });
type BuyerValues = z.infer<typeof buyerSchema>;

const toValues = (buyer: InvoiceBuyer | null | undefined): BuyerValues => ({
  buyerType: buyer?.buyerType ?? BuyerType.Individual,
  name: buyer?.name ?? "",
  taxCode: buyer?.taxCode ?? "",
  address: buyer?.address ?? "",
  email: buyer?.email ?? "",
});

const toBuyer = (v: BuyerValues): InvoiceBuyer => ({
  buyerType: v.buyerType,
  name: v.name.trim() || null,
  taxCode: v.taxCode.trim() || null,
  address: v.address.trim() || null,
  email: v.email.trim() || null,
});

// Form người mua trên hóa đơn: dùng cho một đơn và cho thông tin mặc định của khách
export function InvoiceBuyerForm({
  initial,
  submitLabel,
  onSubmit,
  extraActions,
}: {
  initial: InvoiceBuyer | null | undefined;
  submitLabel: string;
  onSubmit: (buyer: InvoiceBuyer) => Promise<unknown>;
  extraActions?: React.ReactNode;
}) {
  const [formError, setFormError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const form = useForm<BuyerValues>({ resolver: zodResolver(buyerSchema), defaultValues: toValues(initial) });
  const buyerType = useWatch({ control: form.control, name: "buyerType" });
  const company = buyerType === BuyerType.Company;

  const submit = form.handleSubmit(async (values) => {
    setFormError(null);
    setSaved(false);
    try {
      await onSubmit(toBuyer(values));
      form.reset(values);
      setSaved(true);
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={submit} className="max-w-md space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        {saved && !form.formState.isDirty ? <Alert tone="success" title="Đã lưu thông tin xuất hóa đơn." /> : null}
        <div className="flex gap-2" role="radiogroup" aria-label="Người mua">
          {[
            { value: BuyerType.Individual, label: "Cá nhân" },
            { value: BuyerType.Company, label: "Công ty" },
          ].map((option) => (
            <button
              key={option.value}
              type="button"
              role="radio"
              aria-checked={buyerType === option.value}
              onClick={() => form.setValue("buyerType", option.value, { shouldDirty: true })}
              className={cn(
                "flex-1 rounded-xl border px-4 py-2 text-sm",
                buyerType === option.value ? "border-ink bg-ink text-ink-foreground" : "border-border hover:bg-muted",
              )}
            >
              {option.label}
            </button>
          ))}
        </div>
        <FormField<BuyerValues> name="name" label={company ? "Tên đơn vị" : "Họ tên"} hint={company ? undefined : "Trống = tên người nhận hàng."} required={company}>
          <Input autoComplete={company ? "organization" : "name"} />
        </FormField>
        <FormField<BuyerValues> name="taxCode" label={company ? "Mã số thuế" : "MST cá nhân / số định danh"} required={company}>
          <Input inputMode="numeric" />
        </FormField>
        <FormField<BuyerValues> name="address" label={company ? "Địa chỉ đơn vị" : "Địa chỉ"} required={company}>
          <Input autoComplete="street-address" />
        </FormField>
        <FormField<BuyerValues> name="email" label="Email nhận hóa đơn" hint="Trống = email tài khoản.">
          <Input type="email" autoComplete="email" />
        </FormField>
        <div className="flex flex-wrap gap-2">
          <Button type="submit" loading={form.formState.isSubmitting}>
            {submitLabel}
          </Button>
          {extraActions}
        </div>
      </form>
    </FormProvider>
  );
}

"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useState } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { requestAccountDeletion, useDeletionReasons } from "@/features/auth/account-security-api";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { deletionNoticeHref } from "./account-deletion-notice";

const REASON_MAX = 500;

const schema = z.object({
  reasonTemplateId: z.string(),
  reason: z.string().max(REASON_MAX, `Lý do tối đa ${REASON_MAX} ký tự.`),
  currentPassword: z.string().min(1, "Vui lòng nhập mật khẩu hiện tại."),
  confirm: z.boolean().refine((value) => value, "Hãy xác nhận bạn hiểu điều sẽ xảy ra."),
});
type DeletionValues = z.infer<typeof schema>;

// Yêu cầu xóa tài khoản: cần mật khẩu, lý do không bắt buộc (mẫu và / hoặc tự nhập).
// Backend hẹn ngày xóa theo cài đặt của cửa hàng và đăng xuất mọi phiên → xóa cookie ở máy này, sang trang đăng nhập
// kèm thông báo. Còn đơn / đổi trả / hoàn tiền chưa xong → backend từ chối (409) kèm danh sách việc.
export function AccountDeletion() {
  const [open, setOpen] = useState(false);

  return (
    <section className="space-y-4 rounded-2xl border border-danger/40 bg-card p-5">
      <p className="eyebrow text-danger">Xóa tài khoản</p>
      <p className="text-sm text-muted-foreground">
        Thông tin cá nhân sẽ bị xóa; lịch sử đơn hàng được cửa hàng lưu theo quy định kế toán. Trong thời gian chờ, chỉ cần
        đăng nhập lại là yêu cầu được hủy.
      </p>
      {open ? (
        <DeletionForm onCancel={() => setOpen(false)} />
      ) : (
        <Button variant="outline" onClick={() => setOpen(true)}>
          Tôi muốn xóa tài khoản
        </Button>
      )}
    </section>
  );
}

function DeletionForm({ onCancel }: { onCancel: () => void }) {
  const { signOut } = useSession();
  const reasons = useDeletionReasons();
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<DeletionValues>({
    resolver: zodResolver(schema),
    defaultValues: { reasonTemplateId: "", reason: "", currentPassword: "", confirm: false },
  });

  const onSubmit = form.handleSubmit(async ({ reasonTemplateId, reason, currentPassword }) => {
    setFormError(null);
    try {
      const status = await requestAccountDeletion({
        currentPassword,
        reasonTemplateId: reasonTemplateId ? Number(reasonTemplateId) : null,
        reason: reason.trim() || null,
      });
      await signOut(deletionNoticeHref(status));
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="max-w-md space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        {reasons.data && reasons.data.length > 0 ? (
          <FormField<DeletionValues> name="reasonTemplateId" label="Lý do (không bắt buộc)">
            <Select>
              <option value="">— Chọn lý do —</option>
              {reasons.data.map((item) => (
                <option key={item.reasonTemplateId} value={item.reasonTemplateId}>
                  {item.title}
                </option>
              ))}
            </Select>
          </FormField>
        ) : null}
        <FormField<DeletionValues> name="reason" label="Góp ý thêm (không bắt buộc)">
          <Textarea maxLength={REASON_MAX} />
        </FormField>
        <FormField<DeletionValues> name="currentPassword" label="Mật khẩu hiện tại" required>
          <Input type="password" autoComplete="current-password" />
        </FormField>
        <label className="flex items-start gap-2 text-sm">
          <input type="checkbox" className="mt-1" {...form.register("confirm")} />
          <span>Tôi hiểu tài khoản sẽ bị đăng xuất trên mọi thiết bị và bị xóa khi hết thời gian chờ.</span>
        </label>
        {form.formState.errors.confirm ? (
          <p className="text-xs text-danger">{form.formState.errors.confirm.message}</p>
        ) : null}
        <div className="flex gap-2">
          <Button type="submit" variant="danger" loading={form.formState.isSubmitting}>
            Gửi yêu cầu xóa
          </Button>
          <Button type="button" variant="ghost" onClick={onCancel}>
            Hủy
          </Button>
        </div>
      </form>
    </FormProvider>
  );
}

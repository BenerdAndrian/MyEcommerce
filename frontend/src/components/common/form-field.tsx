"use client";

import { useId, type ReactElement } from "react";
import { useFormContext, type FieldPath, type FieldValues } from "react-hook-form";
import { Label } from "@/components/ui/input";
import { cn } from "@/lib/cn";
import { Slot } from "@/components/ui/slot";

// Một ô trong form react-hook-form: nhãn + ô nhập + gợi ý + lỗi, nối sẵn id / aria cho trình đọc màn hình.
// Dùng với bất kỳ ô nhập nào: <FormField name="email" label="Email"><Input type="email" /></FormField>
// Lỗi lấy từ zod (client) hoặc từ backend (applyServerErrors) đều hiện ở cùng chỗ.
type FormFieldProps<T extends FieldValues> = {
  name: FieldPath<T>;
  label: string;
  hint?: string;
  required?: boolean;
  className?: string;
  children: ReactElement;
};

export function FormField<T extends FieldValues>({
  name,
  label,
  hint,
  required,
  className,
  children,
}: FormFieldProps<T>) {
  const { register, getFieldState, formState } = useFormContext<T>();
  const id = useId();
  const { error } = getFieldState(name, formState);
  const hintId = hint ? `${id}-hint` : undefined;
  const errorId = error ? `${id}-error` : undefined;

  return (
    <div className={cn("space-y-1.5", className)}>
      <Label htmlFor={id}>
        {label}
        {required ? <span className="text-danger"> *</span> : null}
      </Label>
      <Slot
        id={id}
        aria-invalid={error ? true : undefined}
        aria-describedby={[hintId, errorId].filter(Boolean).join(" ") || undefined}
        {...register(name)}
      >
        {children}
      </Slot>
      {hint && !error ? (
        <p id={hintId} className="text-xs text-muted-foreground">
          {hint}
        </p>
      ) : null}
      {error?.message ? (
        <p id={errorId} className="text-xs text-danger">
          {error.message}
        </p>
      ) : null}
    </div>
  );
}

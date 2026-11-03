import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { FormProvider, useForm } from "react-hook-form";
import { describe, expect, it } from "vitest";
import { Input } from "@/components/ui/input";
import { applyServerErrors } from "@/lib/forms";
import { toApiError } from "@/lib/api/errors";
import { FormField } from "./form-field";

type Values = { email: string };

function Harness({ onSubmit }: { onSubmit: (values: Values) => void }) {
  const form = useForm<Values>({ defaultValues: { email: "" } });
  return (
    <FormProvider {...form}>
      <form
        onSubmit={form.handleSubmit((values) => {
          onSubmit(values);
          // Giả lập backend trả 400 cho field Email
          applyServerErrors(toApiError(400, { errors: { Email: ["Email đã được dùng"] } }), form.setError);
        })}
      >
        <FormField<Values> name="email" label="Email" hint="Dùng để nhận hóa đơn" required>
          <Input type="email" />
        </FormField>
        <button type="submit">Gửi</button>
      </form>
    </FormProvider>
  );
}

describe("FormField", () => {
  it("nối nhãn với ô nhập, gửi giá trị, hiện lỗi của backend dưới ô", async () => {
    let submitted: Values | undefined;
    render(<Harness onSubmit={(values) => (submitted = values)} />);

    const input = screen.getByLabelText(/Email/);
    expect(input).toHaveAccessibleDescription("Dùng để nhận hóa đơn");

    await userEvent.type(input, "a@b.vn");
    await userEvent.click(screen.getByRole("button", { name: "Gửi" }));

    expect(submitted).toEqual({ email: "a@b.vn" });
    expect(await screen.findByText("Email đã được dùng")).toBeInTheDocument();
    expect(input).toHaveAttribute("aria-invalid", "true");
    expect(input).toHaveAccessibleDescription("Email đã được dùng");
  });
});

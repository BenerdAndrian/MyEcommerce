import { fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import { useVoucherOptions, type CheckoutVoucherOption } from "./checkout-api";
import { VoucherPicker } from "./checkout-extras";

vi.mock("./checkout-api", () => ({ useVoucherOptions: vi.fn(), useCheckoutLoyalty: vi.fn() }));
beforeEach(() => vi.clearAllMocks());

it("chọn voucher backend gợi ý, khóa voucher không đủ điều kiện, bỏ voucher đang dùng", () => {
  const base: CheckoutVoucherOption = {
    voucherId: 1,
    userVoucherId: 10,
    voucherName: "Giảm tốt nhất",
    description: null,
    expiresAt: null,
    isApplied: false,
    canApply: true,
    estimatedSaving: 25000,
    isBest: true,
    reason: null,
  };
  vi.mocked(useVoucherOptions).mockReturnValue({
    isPending: false,
    data: [
      base,
      {
        ...base,
        voucherId: 2,
        userVoucherId: 20,
        voucherName: "Chưa đủ",
        isBest: false,
        canApply: false,
        reason: "Chưa đạt tổng tiền",
      },
      { ...base, voucherId: 3, userVoucherId: 30, voucherName: "Đã chọn", isApplied: true, isBest: false },
    ],
  } as ReturnType<typeof useVoucherOptions>);
  const apply = vi.fn().mockResolvedValue(undefined);
  const remove = vi.fn();
  const view = render(<VoucherPicker sessionId="session" busy={false} onApply={apply} onRemove={remove} />);
  expect(screen.getByText("Gợi ý tốt nhất")).toBeInTheDocument();
  expect(screen.getByText(/Tiết kiệm 25.000/)).toBeInTheDocument();
  const rows = screen.getAllByRole("listitem");
  fireEvent.click(within(rows[0]).getByRole("button", { name: "Dùng" }));
  expect(apply).toHaveBeenCalledWith(1);
  expect(within(rows[1]).getByRole("button", { name: "Dùng" })).toBeDisabled();
  expect(screen.getByText("Chưa đạt tổng tiền")).toBeInTheDocument();
  fireEvent.click(within(rows[2]).getByRole("button", { name: "Bỏ" }));
  expect(remove).toHaveBeenCalledWith(3);
  view.rerender(<VoucherPicker sessionId="session" busy onApply={apply} onRemove={remove} />);
  screen.getAllByRole("button").forEach((button) => expect(button).toBeDisabled());
});

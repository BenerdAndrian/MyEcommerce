import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Button } from "./button";

describe("Button", () => {
  it("asChild: hiển thị phần tử con với style của nút", () => {
    render(
      <Button asChild variant="accent">
        <a href="/products">Xem sản phẩm</a>
      </Button>,
    );
    const link = screen.getByRole("link", { name: "Xem sản phẩm" });
    expect(link).toHaveAttribute("href", "/products");
    expect(link.className).toContain("bg-accent");
  });

  it("loading: khóa nút và báo bận", () => {
    render(<Button loading>Lưu</Button>);
    const button = screen.getByRole("button", { name: /Lưu/ });
    expect(button).toBeDisabled();
    expect(button).toHaveAttribute("aria-busy", "true");
  });
});

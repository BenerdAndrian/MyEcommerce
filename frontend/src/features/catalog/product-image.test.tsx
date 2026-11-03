import { render, screen } from "@testing-library/react";
import { beforeAll, describe, expect, it, vi } from "vitest";

describe("ProductImage", () => {
  beforeAll(() => {
    vi.stubEnv("IMAGE_REMOTE_HOSTS", "res.cloudinary.com");
  });

  async function load() {
    vi.resetModules();
    return import("./product-image");
  }

  it("chỉ tối ưu ảnh https từ host đã khai báo", async () => {
    const { isOptimizableImage } = await load();
    expect(isOptimizableImage("https://res.cloudinary.com/demo/a.jpg")).toBe(true);
    expect(isOptimizableImage("https://placehold.co/600x600")).toBe(false);
    expect(isOptimizableImage("http://res.cloudinary.com/demo/a.jpg")).toBe(false);
    expect(isOptimizableImage("not a url")).toBe(false);
  });

  it("ảnh từ host lạ vẫn hiển thị thay vì ném lỗi", async () => {
    const { ProductImage } = await load();
    render(<ProductImage src="https://placehold.co/600x600?text=Phone" alt="Điện thoại" sizes="100vw" />);
    expect(screen.getByRole("img", { name: "Điện thoại" })).toHaveAttribute(
      "src",
      "https://placehold.co/600x600?text=Phone",
    );
  });

  it("không có ảnh: hiện chữ cái đầu làm ô thay thế", async () => {
    const { ProductImage } = await load();
    const { container } = render(<ProductImage src={null} alt="Laptop" sizes="100vw" />);
    expect(container.textContent).toBe("L");
  });
});

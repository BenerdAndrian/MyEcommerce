import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Input } from "./input";

describe("Input", () => {
  it("ô số đang chọn: lăn chuột thì rời ô (giá trị không bị đổi theo nấc lăn)", () => {
    render(<Input aria-label="Giá" type="number" defaultValue="13000" />);
    const input = screen.getByLabelText("Giá") as HTMLInputElement;
    input.focus();
    expect(document.activeElement).toBe(input);
    fireEvent.wheel(input, { deltaY: 100 });
    expect(document.activeElement).not.toBe(input);
    expect(input.value).toBe("13000");
  });

  it("ô chữ không bị ảnh hưởng", () => {
    render(<Input aria-label="Tên" defaultValue="abc" />);
    const input = screen.getByLabelText("Tên");
    input.focus();
    fireEvent.wheel(input, { deltaY: 100 });
    expect(document.activeElement).toBe(input);
  });
});

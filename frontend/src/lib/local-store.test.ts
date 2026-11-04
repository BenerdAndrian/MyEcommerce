import { beforeEach, describe, expect, it, vi } from "vitest";
import { createLocalStore } from "./local-store";

const isNumbers = (value: unknown): value is number[] =>
  Array.isArray(value) && value.every((x) => typeof x === "number");

describe("createLocalStore", () => {
  beforeEach(() => window.localStorage.clear());

  it("đọc rỗng khi chưa có, ghi rồi đọc lại đúng giá trị và báo cho người nghe", () => {
    const store = createLocalStore("t1", [] as number[], isNumbers);
    const listener = vi.fn();
    store.subscribe(listener);
    expect(store.get()).toEqual([]);
    store.set((current) => [...current, 1]);
    expect(store.get()).toEqual([1]);
    expect(listener).toHaveBeenCalledTimes(1);
  });

  it("giữ cùng một tham chiếu khi dữ liệu không đổi (snapshot ổn định)", () => {
    const store = createLocalStore("t2", [] as number[], isNumbers);
    store.set([1, 2]);
    expect(store.get()).toBe(store.get());
  });

  it("dữ liệu hỏng / sai dạng → trả rỗng thay vì làm hỏng trang", () => {
    window.localStorage.setItem("t3", "{không phải json");
    expect(createLocalStore("t3", [] as number[], isNumbers).get()).toEqual([]);
    window.localStorage.setItem("t4", JSON.stringify(["a"]));
    expect(createLocalStore("t4", [] as number[], isNumbers).get()).toEqual([]);
  });
});

"use client";

import { useSyncExternalStore } from "react";

// Kho nhỏ lưu trong localStorage, đồng bộ giữa các component (useSyncExternalStore) và giữa các tab (sự kiện "storage").
// Dùng cho dữ liệu tạm của khách chưa đăng nhập (giỏ, yêu thích) và số "mới chưa xem" trên header.
// localStorage có thể bị chặn (chế độ riêng tư) → đọc / ghi lỗi thì coi như rỗng, không làm hỏng trang.
export type LocalStore<T> = {
  get: () => T;
  set: (update: T | ((current: T) => T)) => void;
  subscribe: (listener: () => void) => () => void;
  use: () => T;
};

export function createLocalStore<T>(key: string, empty: T, isValid: (value: unknown) => value is T): LocalStore<T> {
  const listeners = new Set<() => void>();
  // Giữ đúng một tham chiếu cho cùng một chuỗi JSON: useSyncExternalStore cần snapshot ổn định
  let cachedRaw: string | null | undefined;
  let cachedValue: T = empty;

  function read(): T {
    let raw: string | null = null;
    try {
      raw = window.localStorage.getItem(key);
    } catch {
      return empty;
    }
    if (raw === cachedRaw) return cachedValue;
    cachedRaw = raw;
    try {
      const parsed: unknown = raw === null ? empty : JSON.parse(raw);
      cachedValue = isValid(parsed) ? parsed : empty;
    } catch {
      cachedValue = empty;
    }
    return cachedValue;
  }

  function notify() {
    listeners.forEach((listener) => listener());
  }

  function set(update: T | ((current: T) => T)) {
    const next = typeof update === "function" ? (update as (current: T) => T)(read()) : update;
    try {
      window.localStorage.setItem(key, JSON.stringify(next));
    } catch {
      // không lưu được (bị chặn / đầy): vẫn báo cho component để giao diện không kẹt
    }
    notify();
  }

  function subscribe(listener: () => void) {
    listeners.add(listener);
    const onStorage = (event: StorageEvent) => {
      if (event.key === key) listener();
    };
    window.addEventListener("storage", onStorage);
    return () => {
      listeners.delete(listener);
      window.removeEventListener("storage", onStorage);
    };
  }

  return {
    get: read,
    set,
    subscribe,
    // Render phía server: luôn rỗng (server không có localStorage), client đọc lại sau khi hydrate
    use: () => useSyncExternalStore(subscribe, read, () => empty),
  };
}

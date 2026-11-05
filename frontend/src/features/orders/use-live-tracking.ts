"use client";

import { useEffect, useRef } from "react";

// Hành trình hãng vừa có mốc mới (id mốc mới nhất đổi sau lần tải đầu) → gọi `onNewEvent` để làm mới trạng thái đơn /
// kiện đang hiện cùng trang (trạng thái do cùng webhook đổi).
export function useOnNewTrackingEvent(latestEventId: number | undefined, onNewEvent: () => void) {
  const previous = useRef<number | undefined>(undefined);
  const callback = useRef(onNewEvent);
  useEffect(() => {
    callback.current = onNewEvent;
  });
  useEffect(() => {
    if (latestEventId === undefined) return;
    if (previous.current !== undefined && previous.current !== latestEventId) callback.current();
    previous.current = latestEventId;
  }, [latestEventId]);
}

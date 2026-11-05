"use client";

import { useQueryClient } from "@tanstack/react-query";
import { createContext, useContext, useEffect, useState, type ReactNode } from "react";
import { useSession } from "@/features/auth/session-context";
import { REALTIME_EVENTS, keysToRefresh, reconnectDelay, type RealtimeEventName } from "./realtime-events";

// Một luồng realtime (EventSource → /bff/realtime) cho mỗi tab khi đã đăng nhập. Gợi ý → tải lại đúng nhóm dữ liệu.
// `live` cho các màn biết kênh đang sống để hỏi lại thưa hơn (pollInterval) và hiện chấm "Trực tiếp" đúng sự thật.
const RealtimeContext = createContext<{ live: boolean }>({ live: false });

export function useRealtimeLive(): boolean {
  return useContext(RealtimeContext).live;
}

export function RealtimeProvider({ children }: { children: ReactNode }) {
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [live, setLive] = useState(false);
  const userId = user?.id ?? null;

  useEffect(() => {
    if (userId === null || typeof EventSource === "undefined") return;
    let source: EventSource | null = null;
    let retry: ReturnType<typeof setTimeout> | undefined;
    let attempt = 0;
    let stopped = false;

    const refresh = (event: RealtimeEventName, data: unknown) => {
      for (const queryKey of keysToRefresh(event, data)) void queryClient.invalidateQueries({ queryKey });
    };

    const open = () => {
      if (stopped) return;
      source = new EventSource("/bff/realtime");
      for (const name of REALTIME_EVENTS) {
        source.addEventListener(name, (message) => {
          if (name === "ready") {
            attempt = 0;
            setLive(true);
          }
          let data: unknown = null;
          try {
            data = JSON.parse((message as MessageEvent<string>).data);
          } catch {
            // gợi ý hỏng: vẫn tải lại theo tên sự kiện
          }
          refresh(name, data);
        });
      }
      source.onerror = () => {
        setLive(false);
        // CONNECTING = trình duyệt tự nối lại (sau "retry: 5000"); CLOSED = bị từ chối (401 / 502) → tự hẹn nối lại lùi dần
        if (source?.readyState === EventSource.CLOSED) {
          source.close();
          retry = setTimeout(open, reconnectDelay(attempt++));
        }
      };
    };

    open();
    return () => {
      stopped = true;
      clearTimeout(retry);
      source?.close();
      setLive(false);
    };
  }, [userId, queryClient]);

  return <RealtimeContext.Provider value={{ live: userId !== null && live }}>{children}</RealtimeContext.Provider>;
}

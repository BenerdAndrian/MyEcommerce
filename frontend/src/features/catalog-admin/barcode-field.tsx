"use client";

import { ScanLine } from "lucide-react";
import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Alert } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { BARCODE_MAX } from "./variant-rules";

// Ô mã vạch của sản phẩm / phiên bản, nhận mã theo 3 cách:
// 1. Máy quét cầm tay (USB / Bluetooth): máy "gõ" mã rồi Enter như bàn phím → đặt con trỏ vào ô rồi quét.
//    Enter ở ô này bị chặn để không gửi luôn form khi vừa quét xong.
// 2. Camera (điện thoại / máy tính bảng / laptop có webcam): API BarcodeDetector có sẵn của trình duyệt
//    (Chrome / Edge trên Android, macOS, ChromeOS; Safari iOS 17+ chưa hỗ trợ) — không cần thư viện thêm.
//    Trình duyệt không hỗ trợ → ẩn nút camera, vẫn dùng được cách 1 và 3.
// 3. Gõ tay.
// Backend kiểm định dạng + số kiểm tra EAN/UPC (BarcodeRules) và trùng mã.

type DetectedBarcode = { rawValue: string };
type BarcodeDetectorLike = { detect: (source: HTMLVideoElement) => Promise<DetectedBarcode[]> };
type BarcodeDetectorCtor = {
  new (options?: { formats?: string[] }): BarcodeDetectorLike;
  getSupportedFormats?: () => Promise<string[]>;
};

// Mã in trên bao bì bán lẻ (EAN / UPC) + mã nội bộ hay dùng (Code 128 / 39, QR)
const WANTED_FORMATS = ["ean_13", "ean_8", "upc_a", "upc_e", "code_128", "code_39", "itf", "qr_code"];

function detectorClass(): BarcodeDetectorCtor | null {
  if (typeof window === "undefined") return null;
  return (window as unknown as { BarcodeDetector?: BarcodeDetectorCtor }).BarcodeDetector ?? null;
}

const noSubscribe = () => () => {};
function useCameraScanSupported(): boolean {
  return useSyncExternalStore(
    noSubscribe,
    () => detectorClass() !== null && !!navigator.mediaDevices?.getUserMedia,
    () => false,
  );
}

export function BarcodeField({
  id,
  value,
  onChange,
  disabled,
  invalid,
  emptyHint = "Bỏ trống → hệ thống tự gán mã nội bộ.",
}: {
  id: string;
  value: string;
  onChange: (value: string) => void;
  disabled?: boolean;
  invalid?: boolean;
  emptyHint?: string;
}) {
  const [scanning, setScanning] = useState(false);
  const cameraSupported = useCameraScanSupported();

  return (
    <div className="space-y-1.5">
      <div className="flex gap-2">
        <Input
          id={id}
          className="flex-1"
          maxLength={BARCODE_MAX}
          inputMode="text"
          autoComplete="off"
          placeholder="Quét hoặc nhập mã"
          value={value}
          disabled={disabled}
          aria-invalid={invalid ? true : undefined}
          onChange={(event) => onChange(event.target.value)}
          onKeyDown={(event) => {
            // Máy quét gửi Enter sau mã: giữ người dùng ở form, không gửi form
            if (event.key === "Enter") event.preventDefault();
          }}
        />
        {cameraSupported ? (
          <Button type="button" variant="outline" disabled={disabled} onClick={() => setScanning(true)}>
            <ScanLine /> Quét
          </Button>
        ) : null}
      </div>
      <p className="text-xs text-muted-foreground">
        Có máy quét: bấm vào ô rồi quét.{cameraSupported ? " Hoặc bấm Quét để dùng camera." : ""} {emptyHint}
      </p>
      {cameraSupported ? (
        <CameraScanDialog
          open={scanning}
          onClose={() => setScanning(false)}
          onDetected={(code) => {
            onChange(code);
            setScanning(false);
          }}
        />
      ) : null}
    </div>
  );
}

function CameraScanDialog({
  open,
  onClose,
  onDetected,
}: {
  open: boolean;
  onClose: () => void;
  onDetected: (code: string) => void;
}) {
  return (
    <Dialog open={open} onClose={onClose} title="Quét mã vạch" description="Đưa mã vạch vào giữa khung hình.">
      {open ? <CameraScanner onDetected={onDetected} /> : null}
    </Dialog>
  );
}

// Bật camera sau, quét ~4 lần / giây đến khi đọc được mã; đóng hộp thoại → tắt camera
function CameraScanner({ onDetected }: { onDetected: (code: string) => void }) {
  const videoRef = useRef<HTMLVideoElement>(null);
  const [error, setError] = useState<string | null>(null);
  const detectedRef = useRef(onDetected);
  useEffect(() => {
    detectedRef.current = onDetected;
  }, [onDetected]);

  useEffect(() => {
    let stream: MediaStream | null = null;
    let timer: number | null = null;
    let stopped = false;

    async function start() {
      const Detector = detectorClass();
      if (!Detector) return;
      try {
        const supported = (await Detector.getSupportedFormats?.()) ?? WANTED_FORMATS;
        const formats = WANTED_FORMATS.filter((format) => supported.includes(format));
        const detector = new Detector(formats.length > 0 ? { formats } : undefined);
        stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: "environment" } } });
        if (stopped) return;
        const video = videoRef.current!;
        video.srcObject = stream;
        await video.play();
        const tick = async () => {
          if (stopped) return;
          try {
            const found = (await detector.detect(video)).find((item) => item.rawValue.trim() !== "");
            if (found) {
              detectedRef.current(found.rawValue.trim());
              return;
            }
          } catch {
            // khung hình chưa sẵn sàng: thử lại lượt sau
          }
          timer = window.setTimeout(tick, 250);
        };
        void tick();
      } catch (e) {
        if (!stopped)
          setError(
            e instanceof DOMException && e.name === "NotAllowedError"
              ? "Chưa được phép dùng camera. Cho phép camera trong trình duyệt rồi thử lại, hoặc nhập mã tay."
              : "Không mở được camera trên thiết bị này. Dùng máy quét hoặc nhập mã tay.",
          );
      }
    }

    void start();
    return () => {
      stopped = true;
      if (timer !== null) window.clearTimeout(timer);
      stream?.getTracks().forEach((track) => track.stop());
    };
  }, []);

  if (error) return <Alert tone="warning" title={error} />;
  return (
    <video
      ref={videoRef}
      muted
      playsInline
      className="aspect-video w-full rounded-2xl bg-ink object-cover"
      aria-label="Hình từ camera"
    />
  );
}

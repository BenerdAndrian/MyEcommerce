import type { Metadata } from "next";
import { Be_Vietnam_Pro } from "next/font/google";
import { DemoBanner } from "@/components/common/demo-banner";
import { Providers } from "./providers";
import "./globals.css";

// Font có đủ dấu tiếng Việt, tự host khi build (không gọi Google lúc người dùng mở trang)
const appFont = Be_Vietnam_Pro({
  variable: "--font-app",
  subsets: ["vietnamese", "latin"],
  weight: ["400", "500", "600", "700"],
});

export const metadata: Metadata = {
  title: { default: "Cửa hàng", template: "%s | Cửa hàng" },
  description: "Mua sắm trực tuyến",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="vi" className={`${appFont.variable} h-full antialiased`}>
      <body className="flex min-h-full flex-col font-sans">
        <DemoBanner />
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}

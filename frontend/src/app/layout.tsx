import type { Metadata } from "next";
import { Archivo, Be_Vietnam_Pro } from "next/font/google";
import { DemoBanner } from "@/components/common/demo-banner";
import { shopName } from "@/lib/shop";
import { Providers } from "./providers";
import "./globals.css";

// Hai font có đủ dấu tiếng Việt, tự host khi build: Be Vietnam Pro cho nội dung, Archivo đậm cho tiêu đề
const bodyFont = Be_Vietnam_Pro({
  variable: "--font-bvp",
  subsets: ["vietnamese", "latin"],
  weight: ["400", "500", "600", "700"],
});

const displayFont = Archivo({
  variable: "--font-archivo",
  subsets: ["vietnamese", "latin"],
  weight: ["700", "800", "900"],
});

export const metadata: Metadata = {
  title: { default: shopName, template: `%s | ${shopName}` },
  description: "Mua sắm trực tuyến: nhiều ngành hàng, thanh toán an toàn, theo dõi đơn dễ dàng.",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="vi" className={`${bodyFont.variable} ${displayFont.variable} h-full antialiased`}>
      <body className="flex min-h-full flex-col font-sans">
        <DemoBanner />
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}

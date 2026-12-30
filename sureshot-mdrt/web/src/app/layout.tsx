import type { Metadata, Viewport } from "next";
import "@fontsource-variable/red-hat-display";
import "@fontsource-variable/red-hat-text";
import "./globals.css";
import "./theme.css";
import { Pwa } from "@/components/pwa";
import { I18nProvider } from "@/lib/i18n";

export const metadata: Metadata = {
  title: "Sureshot MDRT",
  description: "365-day performance programme for LIC agents",
  manifest: "/manifest.webmanifest",
  icons: { icon: "/icon.svg", apple: "/apple-touch-icon.png" },
  appleWebApp: { capable: true, title: "Sureshot", statusBarStyle: "default" },
};

export const viewport: Viewport = { themeColor: "#f6f6f4", width: "device-width", initialScale: 1 };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>
        <Pwa /><I18nProvider>{children}</I18nProvider>
      </body>
    </html>
  );
}

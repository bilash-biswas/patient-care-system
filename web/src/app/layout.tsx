import type { Metadata } from "next";
import { Geist, Geist_Mono } from "next/font/google";
import "./globals.css";
import { StoreProvider } from "@/presentation/store/StoreProvider";

const geistSans = Geist({
  variable: "--font-geist-sans",
  subsets: ["latin"],
});

const geistMono = Geist_Mono({
  variable: "--font-geist-mono",
  subsets: ["latin"],
});

export const metadata: Metadata = {
  title: "PatientCare | Modern Management System",
  description: "A modern, efficient healthcare management platform for patients and doctors.",
};

import { ThemeProvider } from "@/presentation/components/ThemeProvider";
import { DesktopWorkstationShell } from "@/presentation/components/desktop/DesktopWorkstationShell";

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html
      lang="en"
      className={`${geistSans.variable} ${geistMono.variable} h-full antialiased`}
    >
      <body className="min-h-full flex flex-col">
        <StoreProvider>
          <ThemeProvider>
            <DesktopWorkstationShell>
              {children}
            </DesktopWorkstationShell>
          </ThemeProvider>
        </StoreProvider>
      </body>
    </html>
  );
}

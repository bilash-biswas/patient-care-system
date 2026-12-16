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

const THEME_INIT_SCRIPT = `(function(){try{var t=localStorage.getItem('theme');if(t!=='dark'&&t!=='light'&&window.parent&&window.parent!==window){try{t=window.parent.document.documentElement.getAttribute('data-theme');}catch(_){}}if(t==='dark'){document.documentElement.setAttribute('data-theme','dark');document.documentElement.classList.add('dark');document.documentElement.style.colorScheme='dark';}else{document.documentElement.setAttribute('data-theme','light');document.documentElement.classList.remove('dark');document.documentElement.style.colorScheme='light';}}catch(_){}})();`;

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html
      lang="en"
      suppressHydrationWarning
      className={`${geistSans.variable} ${geistMono.variable} h-full antialiased`}
    >
      <head>
        <script dangerouslySetInnerHTML={{ __html: THEME_INIT_SCRIPT }} />
      </head>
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

'use client';

import React, { useCallback, useEffect, useRef } from 'react';
import { useRouter } from 'next/navigation';
import { Columns2, ExternalLink, Maximize2, X } from 'lucide-react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { setSplitPaneRoute } from '@/presentation/store/slices/desktopSlice';
import {
  applyThemeToDocument,
  THEME_MESSAGE_TYPE,
  useOptionalTheme,
  type Theme,
} from '@/presentation/components/ThemeProvider';

const SPLIT_PANE_OPTIONS = [
  { route: '/erp/emergency', label: 'Emergency (ER) ESI 1-5' },
  { route: '/erp/opd', label: 'OPD & Live Queue' },
  { route: '/erp/ipd', label: 'IPD Bed Census & eMAR' },
  { route: '/erp/patients', label: 'Global Patient MPI' },
  { route: '/erp/pharmacy', label: 'Pharmacy FEFO Desk' },
  { route: '/erp/laboratory', label: 'Laboratory LIS' },
  { route: '/erp/radiology', label: 'Radiology PACS' },
  { route: '/erp/billing', label: 'ERP Billing & Shifts' },
  { route: '/erp/finance', label: 'Finance Double-Entry GL' },
  { route: '/erp/admin', label: 'Executive Admin Console' },
];

export function DesktopSplitPane({ children }: { children: React.ReactNode }) {
  const router = useRouter();
  const dispatch = useAppDispatch();
  const splitPaneRoute = useAppSelector((s) => s.desktop?.splitPaneRoute ?? null);
  const isDesktop = useAppSelector((s) => s.desktop?.isDesktop ?? false);
  const themeCtx = useOptionalTheme();
  const activeTheme: Theme = themeCtx?.theme ?? 'light';
  const isThemeReady = themeCtx?.isThemeReady ?? true;
  const iframeRef = useRef<HTMLIFrameElement | null>(null);

  const syncIframeTheme = useCallback((nextTheme: Theme) => {
    const frame = iframeRef.current;
    if (!frame) return;
    try {
      if (frame.contentDocument?.documentElement) {
        applyThemeToDocument(frame.contentDocument, nextTheme);
      }
    } catch {
      // ignore if cross-origin
    }
    try {
      frame.contentWindow?.postMessage(
        { type: THEME_MESSAGE_TYPE, theme: nextTheme },
        window.location.origin
      );
    } catch {
      // ignore if window not ready
    }
  }, []);

  useEffect(() => {
    if (!splitPaneRoute || !isThemeReady) return;
    syncIframeTheme(activeTheme);
  }, [activeTheme, isThemeReady, splitPaneRoute, syncIframeTheme]);

  if (!splitPaneRoute) {
    return <>{children}</>;
  }

  const currentOption =
    SPLIT_PANE_OPTIONS.find((o) => o.route === splitPaneRoute) ?? SPLIT_PANE_OPTIONS[0];
  const embedSrc = `${splitPaneRoute}${splitPaneRoute.includes('?') ? '&' : '?'}embed=1`;

  return (
    <div
      data-testid="desktop-split-pane"
      className="grid grid-cols-1 xl:grid-cols-[minmax(0,1fr)_480px] 2xl:grid-cols-[minmax(0,1fr)_580px] gap-6 items-start"
    >
      <div className="min-w-0">{children}</div>

      <aside className="sticky top-28 rounded-2xl border border-primary-200/70 dark:border-slate-800 bg-white dark:bg-slate-950 shadow-xl overflow-hidden flex flex-col h-[calc(100vh-8.5rem)]">
        <div className="px-3.5 py-2.5 border-b border-secondary-200/70 dark:border-slate-800 bg-secondary-50/90 dark:bg-slate-900 flex items-center justify-between gap-2">
          <div className="flex items-center gap-2 min-w-0 flex-1">
            <Columns2 className="w-4 h-4 text-primary-600 dark:text-primary-400 shrink-0" />
            <select
              aria-label="Secondary split pane workspace"
              value={splitPaneRoute}
              onChange={(e) => dispatch(setSplitPaneRoute(e.target.value))}
              className="bg-transparent text-xs font-extrabold text-secondary-900 dark:text-white outline-none cursor-pointer truncate flex-1"
            >
              {SPLIT_PANE_OPTIONS.map((opt) => (
                <option key={opt.route} value={opt.route} className="bg-white dark:bg-slate-900">
                  {opt.label}
                </option>
              ))}
            </select>
          </div>

          <div className="flex items-center gap-1 shrink-0">
            {isDesktop && (
              <button
                type="button"
                title="Pop out to second monitor"
                aria-label="Pop out split pane"
                onClick={() =>
                  void getDesktopBridge()?.window?.openModuleWindow?.(
                    currentOption.route,
                    currentOption.label
                  )
                }
                className="p-1.5 rounded-lg text-secondary-500 hover:text-primary-600 hover:bg-primary-50 dark:hover:bg-slate-800 cursor-pointer"
              >
                <ExternalLink className="w-3.5 h-3.5" />
              </button>
            )}
            <button
              type="button"
              title="Open in primary pane"
              aria-label="Expand split pane"
              onClick={() => {
                dispatch(setSplitPaneRoute(null));
                router.push(currentOption.route);
              }}
              className="p-1.5 rounded-lg text-secondary-500 hover:text-primary-600 hover:bg-primary-50 dark:hover:bg-slate-800 cursor-pointer"
            >
              <Maximize2 className="w-3.5 h-3.5" />
            </button>
            <button
              type="button"
              title="Close split view"
              aria-label="Close split view"
              onClick={() => dispatch(setSplitPaneRoute(null))}
              className="p-1.5 rounded-lg text-secondary-500 hover:text-red-600 hover:bg-red-50 dark:hover:bg-red-950/40 cursor-pointer"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          </div>
        </div>

        <iframe
          ref={iframeRef}
          title={`Split View — ${currentOption.label}`}
          src={embedSrc}
          onLoad={() => syncIframeTheme(activeTheme)}
          className="w-full flex-1 border-0 bg-slate-50 dark:bg-slate-950"
        />
      </aside>
    </div>
  );
}

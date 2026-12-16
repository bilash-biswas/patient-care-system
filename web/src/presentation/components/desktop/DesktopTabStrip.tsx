'use client';

import React from 'react';
import { usePathname, useRouter } from 'next/navigation';
import { Columns2, ExternalLink, Pin, X } from 'lucide-react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  closeWorkspaceTab,
  setSplitPaneRoute,
  togglePinWorkspaceTab,
} from '@/presentation/store/slices/desktopSlice';

export function DesktopTabStrip() {
  const pathname = usePathname();
  const router = useRouter();
  const dispatch = useAppDispatch();
  const openTabs = useAppSelector((s) => s.desktop?.openTabs ?? []);
  const isDesktop = useAppSelector((s) => s.desktop?.isDesktop ?? false);
  const splitPaneRoute = useAppSelector((s) => s.desktop?.splitPaneRoute ?? null);

  if (openTabs.length === 0) return null;

  const handleClose = (e: React.MouseEvent, href: string) => {
    e.stopPropagation();
    const remaining = openTabs.filter((t) => t.href !== href);
    dispatch(closeWorkspaceTab(href));
    if (pathname === href && remaining.length > 0) {
      router.push(remaining[remaining.length - 1].href);
    }
  };

  const handlePopout = (e: React.MouseEvent, href: string, label: string) => {
    e.stopPropagation();
    void getDesktopBridge()?.window?.openModuleWindow?.(href, label);
  };

  return (
    <div
      data-testid="desktop-tab-strip"
      className="h-10 px-4 border-b border-secondary-200/50 dark:border-slate-800/80 bg-secondary-50/70 dark:bg-slate-950/70 backdrop-blur-md flex items-center justify-between gap-2 overflow-hidden"
    >
      <div className="flex items-center gap-1 overflow-x-auto no-scrollbar py-1 min-w-0">
        {openTabs.map((tab) => {
          const isActive = pathname === tab.href;
          return (
            <div
              key={tab.href}
              role="tab"
              aria-selected={isActive}
              onClick={() => router.push(tab.href)}
              className={`group flex items-center gap-2 px-3 py-1.5 rounded-lg text-[11px] font-bold transition-all cursor-pointer shrink-0 border ${
                isActive
                  ? 'bg-white dark:bg-slate-900 text-primary-700 dark:text-primary-300 border-primary-300/70 dark:border-primary-800/80 shadow-xs'
                  : 'bg-transparent text-secondary-600 dark:text-slate-400 border-transparent hover:bg-white/60 dark:hover:bg-slate-900/50 hover:text-secondary-900 dark:hover:text-white'
              }`}
            >
              <span className="max-w-[140px] truncate">{tab.label}</span>

              <div className="flex items-center gap-0.5">
                {isDesktop && (
                  <button
                    type="button"
                    title="Pop out to second monitor"
                    aria-label={`Pop out ${tab.label}`}
                    onClick={(e) => handlePopout(e, tab.href, tab.label)}
                    className="p-0.5 rounded opacity-0 group-hover:opacity-100 hover:bg-primary-100 dark:hover:bg-slate-800 text-secondary-500 hover:text-primary-600 transition-opacity cursor-pointer"
                  >
                    <ExternalLink className="w-3 h-3" />
                  </button>
                )}

                <button
                  type="button"
                  title={tab.pinned ? 'Unpin tab' : 'Pin tab'}
                  aria-label={tab.pinned ? `Unpin ${tab.label}` : `Pin ${tab.label}`}
                  onClick={(e) => {
                    e.stopPropagation();
                    dispatch(togglePinWorkspaceTab(tab.href));
                  }}
                  className={`p-0.5 rounded transition-opacity cursor-pointer ${
                    tab.pinned
                      ? 'text-primary-600 dark:text-primary-400 opacity-100'
                      : 'opacity-0 group-hover:opacity-100 text-secondary-400 hover:text-primary-600'
                  }`}
                >
                  <Pin className="w-2.5 h-2.5" />
                </button>

                {!tab.pinned && (
                  <button
                    type="button"
                    title="Close tab"
                    aria-label={`Close ${tab.label}`}
                    onClick={(e) => handleClose(e, tab.href)}
                    className="p-0.5 rounded opacity-60 hover:opacity-100 hover:bg-red-100 dark:hover:bg-red-950/50 text-secondary-400 hover:text-red-600 cursor-pointer"
                  >
                    <X className="w-3 h-3" />
                  </button>
                )}
              </div>
            </div>
          );
        })}
      </div>

      <div className="flex items-center gap-1.5 shrink-0">
        <button
          type="button"
          onClick={() => dispatch(setSplitPaneRoute(splitPaneRoute ? null : '/erp/emergency'))}
          className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-[11px] font-extrabold transition-all cursor-pointer border ${
            splitPaneRoute
              ? 'bg-primary-600 text-white border-primary-500 shadow-xs'
              : 'bg-white dark:bg-slate-900 text-secondary-600 dark:text-slate-300 border-secondary-200/70 dark:border-slate-800 hover:border-primary-400'
          }`}
        >
          <Columns2 className="w-3.5 h-3.5" />
          <span className="hidden sm:inline">{splitPaneRoute ? 'Split Active' : 'Split View'}</span>
        </button>
      </div>
    </div>
  );
}

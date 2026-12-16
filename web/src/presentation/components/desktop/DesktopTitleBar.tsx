'use client';

import React, { useEffect, useState } from 'react';
import { usePathname } from 'next/navigation';
import {
  Columns2,
  ExternalLink,
  Lock,
  Maximize2,
  Minimize2,
  Minus,
  Printer,
  Search,
  Server,
  ShieldCheck,
  Stethoscope,
  X,
  ZoomIn,
  ZoomOut,
} from 'lucide-react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  setCommandPaletteOpen,
  setServerSettingsOpen,
  setSplitPaneRoute,
  setWorkstationLocked,
  updateDesktopZoom,
} from '@/presentation/store/slices/desktopSlice';

export function DesktopTitleBar() {
  const pathname = usePathname();
  const dispatch = useAppDispatch();
  const {
    isDesktop,
    apiBaseUrl,
    appVersion,
    isEncryptionAvailable,
    zoomPercent,
    serverStatus,
    serverLatencyMs,
    splitPaneRoute,
  } = useAppSelector((s) => s.desktop);
  const { isAuthenticated } = useAppSelector((s) => s.auth);
  const [maximized, setMaximized] = useState(false);

  useEffect(() => {
    const bridge = getDesktopBridge();
    if (!bridge) return;

    let mounted = true;
    void bridge.window.isMaximized().then((v) => {
      if (mounted) setMaximized(v);
    });
    const unsubscribe = bridge.window.onMaximizedChange((v) => setMaximized(v));
    return () => {
      mounted = false;
      unsubscribe();
    };
  }, [isDesktop]);

  if (!isDesktop) return null;

  const bridge = getDesktopBridge();
  const serverHost = (() => {
    try {
      return new URL(apiBaseUrl).host;
    } catch {
      return apiBaseUrl;
    }
  })();

  const statusDot =
    serverStatus === 'online'
      ? 'bg-emerald-400 shadow-[0_0_8px_rgba(52,211,153,0.8)]'
      : serverStatus === 'offline'
        ? 'bg-red-500'
        : 'bg-amber-400';

  return (
    <div
      data-testid="desktop-titlebar"
      style={{ WebkitAppRegion: 'drag' } as React.CSSProperties}
      className="fixed top-0 left-0 right-0 h-10 z-50 bg-slate-950 text-slate-100 border-b border-slate-800/90 flex items-center justify-between px-3 select-none"
    >
      {/* Left: Brand & HIPAA Vault */}
      <div className="flex items-center gap-2 min-w-0">
        <div className="w-6 h-6 rounded-lg bg-gradient-to-br from-teal-400 to-teal-700 flex items-center justify-center shrink-0 shadow-sm shadow-teal-500/30">
          <Stethoscope className="w-3.5 h-3.5 text-white" />
        </div>
        <span className="text-xs font-black tracking-tight truncate">PatientCare Hospital ERP</span>
        <span className="hidden sm:inline-flex text-[10px] font-bold px-1.5 py-0.5 rounded bg-slate-800 text-teal-300">
          v{appVersion}
        </span>
        {isEncryptionAvailable && (
          <span
            title="OS-backed encrypted credential storage active"
            className="hidden lg:inline-flex items-center gap-1 text-[10px] font-bold px-1.5 py-0.5 rounded bg-emerald-950/70 text-emerald-300 border border-emerald-800/60"
          >
            <ShieldCheck className="w-3 h-3" />
            HIPAA Vault
          </span>
        )}
      </div>

      {/* Center: Command Palette trigger */}
      <button
        type="button"
        onClick={() => dispatch(setCommandPaletteOpen(true))}
        style={{ WebkitAppRegion: 'no-drag' } as React.CSSProperties}
        className="hidden md:flex items-center gap-2 px-3 py-1 rounded-lg bg-slate-900 hover:bg-slate-800 border border-slate-700/80 text-[11px] text-slate-300 transition-colors cursor-pointer"
      >
        <Search className="w-3 h-3 text-teal-400" />
        <span>Jump to ERP workspace or MPI patient...</span>
        <kbd className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-slate-800 text-slate-400">Ctrl+K</kbd>
      </button>

      {/* Right: Workstation telemetry, Zoom, Split, Pop-out & OS Window controls */}
      <div
        className="flex items-center gap-1"
        style={{ WebkitAppRegion: 'no-drag' } as React.CSSProperties}
      >
        {/* Live Server Heartbeat Pill */}
        <button
          type="button"
          onClick={() => dispatch(setServerSettingsOpen(true))}
          title={`Hospital API Server: ${apiBaseUrl} (${serverStatus})`}
          className="flex items-center gap-1.5 px-2 py-1 rounded-md text-[11px] font-bold text-slate-300 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
        >
          <span className={`w-2 h-2 rounded-full ${statusDot}`} />
          <Server className="w-3.5 h-3.5 text-teal-400" />
          <span className="hidden xl:inline max-w-[130px] truncate">{serverHost}</span>
          {serverLatencyMs !== null && serverStatus === 'online' && (
            <span className="hidden 2xl:inline text-[10px] text-emerald-400 font-mono">
              {serverLatencyMs}ms
            </span>
          )}
        </button>

        {/* Zoom Controls */}
        <div className="hidden lg:flex items-center bg-slate-900 border border-slate-800 rounded-md px-0.5">
          <button
            type="button"
            aria-label="Zoom out"
            title="Zoom out (Ctrl+-)"
            onClick={() => void dispatch(updateDesktopZoom(zoomPercent - 10))}
            className="p-1 text-slate-400 hover:text-white cursor-pointer"
          >
            <ZoomOut className="w-3 h-3" />
          </button>
          <button
            type="button"
            title="Reset zoom (Ctrl+0)"
            onClick={() => void dispatch(updateDesktopZoom(100))}
            className="px-1 text-[10px] font-mono font-bold text-slate-300 hover:text-white cursor-pointer"
          >
            {zoomPercent}%
          </button>
          <button
            type="button"
            aria-label="Zoom in"
            title="Zoom in (Ctrl+=)"
            onClick={() => void dispatch(updateDesktopZoom(zoomPercent + 10))}
            className="p-1 text-slate-400 hover:text-white cursor-pointer"
          >
            <ZoomIn className="w-3 h-3" />
          </button>
        </div>

        {/* Split-View Toggle */}
        <button
          type="button"
          aria-label="Toggle split view"
          title="Toggle dual-pane Split View (Ctrl+\)"
          onClick={() => dispatch(setSplitPaneRoute(splitPaneRoute ? null : '/erp/emergency'))}
          className={`p-1.5 rounded-md transition-colors cursor-pointer ${
            splitPaneRoute
              ? 'bg-teal-600 text-white'
              : 'text-slate-300 hover:text-white hover:bg-slate-800'
          }`}
        >
          <Columns2 className="w-3.5 h-3.5" />
        </button>

        {/* Pop-out current module to 2nd monitor */}
        <button
          type="button"
          aria-label="Pop out current module"
          title="Pop out current module to second monitor"
          onClick={() => void bridge?.window?.openModuleWindow?.(pathname || '/')}
          className="p-1.5 rounded-md text-slate-300 hover:text-teal-300 hover:bg-slate-800 transition-colors cursor-pointer"
        >
          <ExternalLink className="w-3.5 h-3.5" />
        </button>

        <button
          type="button"
          onClick={() => void bridge?.printing.printCurrentPage()}
          title="Print current clinical view"
          aria-label="Print current view"
          className="p-1.5 rounded-md text-slate-300 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
        >
          <Printer className="w-3.5 h-3.5" />
        </button>

        {isAuthenticated && (
          <button
            type="button"
            onClick={() => dispatch(setWorkstationLocked(true))}
            title="Lock workstation (Ctrl+Shift+L)"
            aria-label="Lock workstation"
            className="p-1.5 rounded-md text-slate-300 hover:text-amber-300 hover:bg-slate-800 transition-colors cursor-pointer"
          >
            <Lock className="w-3.5 h-3.5" />
          </button>
        )}

        <div className="w-px h-4 bg-slate-800 mx-1" />

        <button
          type="button"
          aria-label="Minimize window"
          onClick={() => void bridge?.window.minimize()}
          className="p-1.5 rounded-md text-slate-300 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
        >
          <Minus className="w-3.5 h-3.5" />
        </button>
        <button
          type="button"
          aria-label={maximized ? 'Restore window' : 'Maximize window'}
          onClick={async () => {
            const next = await bridge?.window.maximizeToggle();
            if (typeof next === 'boolean') setMaximized(next);
          }}
          className="p-1.5 rounded-md text-slate-300 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
        >
          {maximized ? <Minimize2 className="w-3.5 h-3.5" /> : <Maximize2 className="w-3.5 h-3.5" />}
        </button>
        <button
          type="button"
          aria-label="Close window"
          onClick={() => void bridge?.window.close()}
          className="p-1.5 rounded-md text-slate-300 hover:text-white hover:bg-red-600 transition-colors cursor-pointer"
        >
          <X className="w-3.5 h-3.5" />
        </button>
      </div>
    </div>
  );
}

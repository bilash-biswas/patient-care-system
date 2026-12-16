'use client';

import React, { useEffect, useState } from 'react';
import {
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
} from 'lucide-react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  setCommandPaletteOpen,
  setServerSettingsOpen,
  setWorkstationLocked,
} from '@/presentation/store/slices/desktopSlice';

export function DesktopTitleBar() {
  const dispatch = useAppDispatch();
  const { isDesktop, apiBaseUrl, appVersion, isEncryptionAvailable } = useAppSelector((s) => s.desktop);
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

  return (
    <div
      data-testid="desktop-titlebar"
      style={{ WebkitAppRegion: 'drag' } as React.CSSProperties}
      className="fixed top-0 left-0 right-0 h-10 z-50 bg-slate-950 text-slate-100 border-b border-slate-800/80 flex items-center justify-between px-3 select-none"
    >
      {/* Left: Brand & Encrypted Workstation Badge */}
      <div className="flex items-center gap-2.5 min-w-0">
        <div className="w-6 h-6 rounded-lg bg-gradient-to-br from-teal-500 to-teal-700 flex items-center justify-center shrink-0">
          <Stethoscope className="w-3.5 h-3.5 text-white" />
        </div>
        <span className="text-xs font-black tracking-tight truncate">PatientCare Hospital ERP</span>
        <span className="hidden sm:inline-flex text-[10px] font-bold px-1.5 py-0.5 rounded bg-slate-800 text-teal-300">
          v{appVersion}
        </span>
        {isEncryptionAvailable && (
          <span
            title="OS-backed encrypted credential storage active"
            className="hidden md:inline-flex items-center gap-1 text-[10px] font-bold px-1.5 py-0.5 rounded bg-emerald-950/70 text-emerald-300 border border-emerald-800/60"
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
        <span>Jump to ERP module or MPI patient...</span>
        <kbd className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-slate-800 text-slate-400">Ctrl+K</kbd>
      </button>

      {/* Right: Workstation actions + Window controls */}
      <div
        className="flex items-center gap-1"
        style={{ WebkitAppRegion: 'no-drag' } as React.CSSProperties}
      >
        <button
          type="button"
          onClick={() => dispatch(setServerSettingsOpen(true))}
          title={`Hospital API Server: ${apiBaseUrl}`}
          className="flex items-center gap-1.5 px-2 py-1 rounded-md text-[11px] font-bold text-slate-300 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
        >
          <Server className="w-3.5 h-3.5 text-teal-400" />
          <span className="hidden lg:inline max-w-[140px] truncate">{serverHost}</span>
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

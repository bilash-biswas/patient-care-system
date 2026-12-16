'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  Cpu,
  ExternalLink,
  HardDrive,
  Lock,
  Maximize,
  Monitor,
  Printer,
  RefreshCw,
  Server,
  ShieldCheck,
  XCircle,
  ZoomIn,
  ZoomOut,
} from 'lucide-react';
import {
  DesktopPrinterInfo,
  getDesktopBridge,
  PopoutWindowInfo,
  WorkstationSystemInfo,
} from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  setServerSettingsOpen,
  setSplitPaneRoute,
  setWideMode,
  setWorkstationLocked,
  toggleSidebarCollapsed,
  updateDesktopZoom,
} from '@/presentation/store/slices/desktopSlice';

const MONITOR_PRESETS = [
  { route: '/erp/emergency', label: 'Emergency ESI 1-5 Wallboard', badge: 'ER' },
  { route: '/erp/opd', label: 'OPD Live SignalR Queue', badge: 'OPD' },
  { route: '/erp/ipd', label: 'IPD Ward & Bed Census', badge: 'IPD' },
  { route: '/erp/pharmacy', label: 'Pharmacy FEFO & Alerts', badge: 'RX' },
  { route: '/erp/laboratory', label: 'Laboratory LIS Worklist', badge: 'LAB' },
  { route: '/erp/finance', label: 'Finance Double-Entry GL', badge: 'GL' },
];

export function DesktopWorkstationTab() {
  const dispatch = useAppDispatch();
  const desktop = useAppSelector((s) => s.desktop);
  const [sysInfo, setSysInfo] = useState<WorkstationSystemInfo | null>(null);
  const [printers, setPrinters] = useState<DesktopPrinterInfo[]>([]);
  const [popouts, setPopouts] = useState<PopoutWindowInfo[]>([]);
  const [loading, setLoading] = useState(false);

  const loadDiagnostics = useCallback(async () => {
    const bridge = getDesktopBridge();
    if (!bridge) return;
    setLoading(true);
    try {
      const [info, printerList, popoutList] = await Promise.all([
        bridge.system?.getInfo ? bridge.system.getInfo().catch(() => null) : Promise.resolve(null),
        bridge.printing?.getPrinters ? bridge.printing.getPrinters().catch(() => []) : Promise.resolve([]),
        bridge.window?.listPopouts ? bridge.window.listPopouts().catch(() => []) : Promise.resolve([]),
      ]);
      setSysInfo(info);
      setPrinters(printerList);
      setPopouts(popoutList);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadDiagnostics();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadDiagnostics]);

  const handleOpenPopout = async (route: string, label: string) => {
    const bridge = getDesktopBridge();
    if (bridge?.window?.openModuleWindow) {
      await bridge.window.openModuleWindow(route, label);
      await loadDiagnostics();
    } else {
      dispatch(setSplitPaneRoute(route));
    }
  };

  const handleCloseAllPopouts = async () => {
    const bridge = getDesktopBridge();
    if (bridge?.window?.closeAllPopouts) {
      await bridge.window.closeAllPopouts();
      await loadDiagnostics();
    }
  };

  return (
    <div className="space-y-6">
      {/* Top Banner */}
      <div className="rounded-2xl p-5 bg-gradient-to-r from-slate-900 via-slate-900 to-teal-950 text-white border border-slate-800 flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-center gap-3.5">
          <div className="p-3 rounded-2xl bg-teal-500/20 border border-teal-400/30">
            <Monitor className="w-6 h-6 text-teal-300" />
          </div>
          <div>
            <h3 className="text-base font-black tracking-tight">
              Hospital Desktop Workstation Console
            </h3>
            <p className="text-xs text-slate-300 mt-0.5">
              {desktop.isDesktop
                ? `Electron Desktop Active (${desktop.platform}) · Connected to ${desktop.apiBaseUrl}`
                : 'Running in Web Browser Mode — launch via Electron Desktop App for OS Vault, Silent Printing & Multi-Monitor Pop-Outs'}
            </p>
          </div>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          <button
            type="button"
            onClick={() => void loadDiagnostics()}
            className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold bg-white/10 hover:bg-white/20 text-white cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Refresh Telemetry
          </button>
          <button
            type="button"
            onClick={() => dispatch(setServerSettingsOpen(true))}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-extrabold bg-teal-500 hover:bg-teal-400 text-slate-950 cursor-pointer"
          >
            <Server className="w-3.5 h-3.5" />
            Server &amp; Printer Settings
          </button>
        </div>
      </div>

      {/* 12-Col Wide Bento Grid */}
      <div className="grid grid-cols-1 xl:grid-cols-12 gap-6">
        {/* Left 7 Cols: Hardware, Security & Display Controls */}
        <div className="xl:col-span-7 space-y-6">
          <div className="glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-4">
              <h4 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
                <Cpu className="w-4 h-4 text-primary-600" />
                Workstation Hardware &amp; Security Telemetry
              </h4>
              <span
                className={`text-[10px] font-black uppercase px-2.5 py-1 rounded-full ${
                  desktop.isEncryptionAvailable
                    ? 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950/60 dark:text-emerald-300'
                    : 'bg-amber-100 text-amber-800 dark:bg-amber-950/60 dark:text-amber-300'
                }`}
              >
                {desktop.isEncryptionAvailable ? 'DPAPI / Keychain Vault Active' : 'Browser Storage Mode'}
              </span>
            </div>

            <div className="grid grid-cols-2 sm:grid-cols-3 gap-3">
              <div className="p-3.5 rounded-xl bg-secondary-50/80 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800">
                <p className="text-[10px] font-bold uppercase text-secondary-500">Hostname</p>
                <p className="text-xs font-black text-secondary-900 dark:text-white mt-1 truncate">
                  {sysInfo?.hostname || 'Browser Client'}
                </p>
              </div>
              <div className="p-3.5 rounded-xl bg-secondary-50/80 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800">
                <p className="text-[10px] font-bold uppercase text-secondary-500">OS / Arch</p>
                <p className="text-xs font-black text-secondary-900 dark:text-white mt-1 truncate">
                  {sysInfo ? `${sysInfo.platform} ${sysInfo.arch}` : desktop.platform}
                </p>
              </div>
              <div className="p-3.5 rounded-xl bg-secondary-50/80 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800">
                <p className="text-[10px] font-bold uppercase text-secondary-500">CPU / Cores</p>
                <p className="text-xs font-black text-secondary-900 dark:text-white mt-1 truncate">
                  {sysInfo ? `${sysInfo.cpuCores} cores` : 'Managed by OS'}
                </p>
              </div>
              <div className="p-3.5 rounded-xl bg-secondary-50/80 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800">
                <p className="text-[10px] font-bold uppercase text-secondary-500">Memory (Free / Total)</p>
                <p className="text-xs font-black text-secondary-900 dark:text-white mt-1">
                  {sysInfo ? `${sysInfo.freeMemoryGb} / ${sysInfo.totalMemoryGb} GB` : '—'}
                </p>
              </div>
              <div className="p-3.5 rounded-xl bg-secondary-50/80 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800">
                <p className="text-[10px] font-bold uppercase text-secondary-500">Runtime</p>
                <p className="text-xs font-black text-secondary-900 dark:text-white mt-1">
                  {sysInfo ? `Electron ${sysInfo.electronVersion}` : 'Next.js 16 Web'}
                </p>
              </div>
              <div className="p-3.5 rounded-xl bg-secondary-50/80 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800">
                <p className="text-[10px] font-bold uppercase text-secondary-500">API Heartbeat</p>
                <p className="text-xs font-black text-emerald-600 dark:text-emerald-400 mt-1">
                  {desktop.serverStatus === 'online'
                    ? `Online (${desktop.serverLatencyMs ?? 0}ms)`
                    : desktop.serverStatus === 'offline'
                      ? 'Offline'
                      : 'Ready'}
                </p>
              </div>
            </div>
          </div>

          {/* Display, Zoom & Security Quick Controls */}
          <div className="glass-card rounded-2xl p-5">
            <h4 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2 mb-4">
              <HardDrive className="w-4 h-4 text-primary-600" />
              Wide-Screen Layout, Zoom &amp; Clinical Security Controls
            </h4>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <button
                type="button"
                onClick={() => dispatch(setWideMode(!desktop.wideMode))}
                className="p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 hover:border-primary-500 text-left flex items-center justify-between cursor-pointer"
              >
                <div>
                  <p className="text-xs font-extrabold text-secondary-900 dark:text-white">Ultra-Wide Canvas</p>
                  <p className="text-[11px] text-secondary-500">
                    {desktop.wideMode ? 'Full edge-to-edge wide layout active' : 'Standard 1280px centered layout'}
                  </p>
                </div>
                <Maximize className="w-4 h-4 text-primary-600" />
              </button>

              <button
                type="button"
                onClick={() => dispatch(toggleSidebarCollapsed())}
                className="p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 hover:border-primary-500 text-left flex items-center justify-between cursor-pointer"
              >
                <div>
                  <p className="text-xs font-extrabold text-secondary-900 dark:text-white">Sidebar Navigation Rail</p>
                  <p className="text-[11px] text-secondary-500">
                    {desktop.sidebarCollapsed ? 'Slim 80px icon rail (Ctrl+B)' : 'Expanded 256px sidebar (Ctrl+B)'}
                  </p>
                </div>
                <ShieldCheck className="w-4 h-4 text-primary-600" />
              </button>

              <div className="p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex items-center justify-between">
                <div>
                  <p className="text-xs font-extrabold text-secondary-900 dark:text-white">Desktop Scale / Zoom</p>
                  <p className="text-[11px] text-secondary-500">Current: {desktop.zoomPercent}%</p>
                </div>
                <div className="flex items-center gap-1">
                  <button
                    type="button"
                    aria-label="Decrease scale"
                    onClick={() => void dispatch(updateDesktopZoom(desktop.zoomPercent - 10))}
                    className="p-1.5 rounded-lg bg-secondary-100 dark:bg-slate-800 hover:bg-primary-100 cursor-pointer"
                  >
                    <ZoomOut className="w-3.5 h-3.5" />
                  </button>
                  <button
                    type="button"
                    onClick={() => void dispatch(updateDesktopZoom(100))}
                    className="px-2 py-1 text-[11px] font-mono font-bold rounded-lg bg-secondary-100 dark:bg-slate-800 cursor-pointer"
                  >
                    100%
                  </button>
                  <button
                    type="button"
                    aria-label="Increase scale"
                    onClick={() => void dispatch(updateDesktopZoom(desktop.zoomPercent + 10))}
                    className="p-1.5 rounded-lg bg-secondary-100 dark:bg-slate-800 hover:bg-primary-100 cursor-pointer"
                  >
                    <ZoomIn className="w-3.5 h-3.5" />
                  </button>
                </div>
              </div>

              <button
                type="button"
                onClick={() => dispatch(setWorkstationLocked(true))}
                className="p-3.5 rounded-xl border border-amber-300/70 dark:border-amber-800/70 bg-amber-50/50 dark:bg-amber-950/20 hover:bg-amber-100/70 text-left flex items-center justify-between cursor-pointer"
              >
                <div>
                  <p className="text-xs font-extrabold text-amber-900 dark:text-amber-200">Lock Workstation Now</p>
                  <p className="text-[11px] text-amber-700 dark:text-amber-400">
                    Idle auto-lock: {desktop.idleLockMinutes > 0 ? `${desktop.idleLockMinutes} min` : 'Off'}
                  </p>
                </div>
                <Lock className="w-4 h-4 text-amber-600" />
              </button>
            </div>
          </div>
        </div>

        {/* Right 5 Cols: Multi-Monitor Pop-Out Manager & Local Printers */}
        <div className="xl:col-span-5 space-y-6">
          <div className="glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-3">
              <div>
                <h4 className="text-sm font-black text-secondary-900 dark:text-white">
                  Multi-Monitor Wallboard Launcher
                </h4>
                <p className="text-[11px] text-secondary-500">
                  {desktop.isDesktop
                    ? 'Open secondary Electron windows for dual-monitor nursing, ER, or reception desks'
                    : 'Opens live side-by-side Split View (or separate OS windows in Desktop App)'}
                </p>
              </div>
              {popouts.length > 0 && (
                <button
                  type="button"
                  onClick={() => void handleCloseAllPopouts()}
                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-bold bg-red-50 text-red-600 dark:bg-red-950/40 dark:text-red-300 cursor-pointer"
                >
                  <XCircle className="w-3.5 h-3.5" />
                  Close All ({popouts.length})
                </button>
              )}
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              {MONITOR_PRESETS.map((preset) => (
                <button
                  key={preset.route}
                  type="button"
                  onClick={() => void handleOpenPopout(preset.route, preset.label)}
                  className="p-3 rounded-xl border border-secondary-200/70 dark:border-slate-800 hover:border-primary-500 hover:bg-primary-50/40 dark:hover:bg-primary-950/20 text-left flex items-center justify-between gap-2 transition-all cursor-pointer"
                >
                  <div className="min-w-0">
                    <span className="inline-block text-[9px] font-black uppercase px-1.5 py-0.5 rounded bg-primary-100 dark:bg-primary-950/60 text-primary-700 dark:text-primary-300 mb-1">
                      {preset.badge}
                    </span>
                    <p className="text-xs font-extrabold text-secondary-900 dark:text-white truncate">
                      {preset.label}
                    </p>
                  </div>
                  <ExternalLink className="w-3.5 h-3.5 text-primary-600 shrink-0" />
                </button>
              ))}
            </div>
          </div>

          <div className="glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-3">
              <h4 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
                <Printer className="w-4 h-4 text-primary-600" />
                Connected Workstation Printers ({printers.length})
              </h4>
              <button
                type="button"
                onClick={() => void getDesktopBridge()?.printing.printCurrentPage()}
                className="px-2.5 py-1 rounded-lg text-[11px] font-bold bg-secondary-100 dark:bg-slate-800 hover:bg-primary-100 text-secondary-800 dark:text-slate-200 cursor-pointer"
              >
                Test Print
              </button>
            </div>

            {printers.length === 0 ? (
              <p className="text-xs text-secondary-500 py-4 text-center">
                {desktop.isDesktop
                  ? 'No local printers reported by OS.'
                  : 'Local printer discovery is available inside the Electron Desktop App.'}
              </p>
            ) : (
              <div className="space-y-2 max-h-44 overflow-y-auto">
                {printers.map((p) => (
                  <div
                    key={p.name}
                    className="p-2.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex items-center justify-between text-xs"
                  >
                    <span className="font-bold text-secondary-900 dark:text-white truncate">{p.displayName}</span>
                    {p.isDefault && (
                      <span className="text-[10px] font-black px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300">
                        Default
                      </span>
                    )}
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

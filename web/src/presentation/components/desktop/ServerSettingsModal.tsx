'use client';

import React, { useEffect, useState } from 'react';
import {
  CheckCircle2,
  Loader2,
  Printer,
  RefreshCw,
  Server,
  ShieldCheck,
  X,
  XCircle,
} from 'lucide-react';
import { DesktopPrinterInfo, getDesktopBridge, ServerProbeResult } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  saveDesktopWorkstationConfig,
  setServerSettingsOpen,
} from '@/presentation/store/slices/desktopSlice';

export function ServerSettingsModal() {
  const isOpen = useAppSelector((s) => s.desktop.isServerSettingsOpen);
  if (!isOpen) return null;
  return <ServerSettingsModalContent />;
}

function ServerSettingsModalContent() {
  const dispatch = useAppDispatch();
  const desktop = useAppSelector((s) => s.desktop);
  const [apiBaseUrl, setApiBaseUrl] = useState(desktop.apiBaseUrl);
  const [idleLockMinutes, setIdleLockMinutes] = useState(desktop.idleLockMinutes);
  const [minimizeToTray, setMinimizeToTray] = useState(desktop.minimizeToTray);
  const [silentPrint, setSilentPrint] = useState(desktop.silentPrint);
  const [defaultPrinter, setDefaultPrinter] = useState<string>(desktop.defaultPrinter ?? '');
  const [printers, setPrinters] = useState<DesktopPrinterInfo[]>([]);
  const [probing, setProbing] = useState(false);
  const [saving, setSaving] = useState(false);
  const [probeResult, setProbeResult] = useState<ServerProbeResult | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    const bridge = getDesktopBridge();
    if (bridge) {
      void bridge.printing
        .getPrinters()
        .then((list) => {
          if (active) setPrinters(list);
        })
        .catch(() => {
          if (active) setPrinters([]);
        });
    }
    return () => {
      active = false;
    };
  }, []);

  const handleProbe = async () => {
    setProbing(true);
    setError(null);
    try {
      const bridge = getDesktopBridge();
      if (bridge) {
        const res = await bridge.config.probeServer(apiBaseUrl);
        setProbeResult(res);
      } else {
        const origin = apiBaseUrl.trim().replace(/\/api\/?$/i, '');
        const started = Date.now();
        const res = await fetch(`${origin}/health`);
        setProbeResult({
          reachable: res.ok,
          statusCode: res.status,
          latencyMs: Date.now() - started,
          healthUrl: `${origin}/health`,
        });
      }
    } catch (err) {
      setProbeResult({
        reachable: false,
        latencyMs: 0,
        healthUrl: apiBaseUrl,
        error: err instanceof Error ? err.message : 'Probe failed',
      });
    } finally {
      setProbing(false);
    }
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await dispatch(
        saveDesktopWorkstationConfig({
          apiBaseUrl,
          idleLockMinutes: Number(idleLockMinutes) || 0,
          minimizeToTray,
          silentPrint,
          defaultPrinter: defaultPrinter || null,
        })
      ).unwrap();
      dispatch(setServerSettingsOpen(false));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to save workstation settings.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="fixed inset-0 z-[70] flex items-center justify-center p-4 bg-slate-950/60 backdrop-blur-sm">
      <div className="w-full max-w-lg bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-800 rounded-2xl shadow-2xl overflow-hidden">
        <div className="px-6 py-4 border-b border-secondary-200/70 dark:border-slate-800 flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <Server className="w-5 h-5 text-primary-600 dark:text-primary-400" />
            <div>
              <h3 className="text-base font-black text-secondary-900 dark:text-white">
                Hospital Workstation Settings
              </h3>
              <p className="text-[11px] text-secondary-500">
                Configure on-prem API server, HIPAA idle lock, tray &amp; clinical printer
              </p>
            </div>
          </div>
          <button
            type="button"
            aria-label="Close settings"
            onClick={() => dispatch(setServerSettingsOpen(false))}
            className="p-1.5 rounded-lg text-secondary-400 hover:text-secondary-700 dark:hover:text-white cursor-pointer"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSave} className="p-6 space-y-4">
          {error && (
            <div className="p-3 rounded-xl bg-red-50 dark:bg-red-950/40 border border-red-200 dark:border-red-800 text-xs font-bold text-red-700 dark:text-red-300">
              {error}
            </div>
          )}

          <div>
            <label className="block text-xs font-extrabold text-secondary-700 dark:text-slate-200 mb-1.5">
              Hospital ERP API Server URL
            </label>
            <div className="flex gap-2">
              <input
                type="url"
                required
                value={apiBaseUrl}
                onChange={(e) => setApiBaseUrl(e.target.value)}
                placeholder="http://192.168.10.5:5278/api"
                className="input-field flex-1 py-2 text-xs"
              />
              <button
                type="button"
                disabled={probing}
                onClick={handleProbe}
                className="px-3 py-2 rounded-xl text-xs font-extrabold bg-secondary-100 dark:bg-slate-800 hover:bg-primary-50 dark:hover:bg-primary-950/40 text-secondary-800 dark:text-slate-200 flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {probing ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <RefreshCw className="w-3.5 h-3.5" />}
                Test
              </button>
            </div>
            {probeResult && (
              <div
                className={`mt-2 px-3 py-2 rounded-xl text-xs font-bold flex items-center gap-2 ${
                  probeResult.reachable
                    ? 'bg-emerald-50 dark:bg-emerald-950/30 text-emerald-700 dark:text-emerald-300 border border-emerald-200 dark:border-emerald-800'
                    : 'bg-red-50 dark:bg-red-950/30 text-red-700 dark:text-red-300 border border-red-200 dark:border-red-800'
                }`}
              >
                {probeResult.reachable ? (
                  <>
                    <CheckCircle2 className="w-4 h-4 shrink-0" />
                    <span>
                      Connected ({probeResult.statusCode}) in {probeResult.latencyMs}ms · {probeResult.healthUrl}
                    </span>
                  </>
                ) : (
                  <>
                    <XCircle className="w-4 h-4 shrink-0" />
                    <span>Unreachable: {probeResult.error || 'No response'}</span>
                  </>
                )}
              </div>
            )}
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-extrabold text-secondary-700 dark:text-slate-200 mb-1.5">
                Auto-Lock Idle Timeout (minutes)
              </label>
              <input
                type="number"
                min={0}
                max={120}
                value={idleLockMinutes}
                onChange={(e) => setIdleLockMinutes(Number(e.target.value))}
                className="input-field w-full py-2 text-xs"
              />
              <p className="text-[11px] text-secondary-500 mt-1">0 disables automatic idle lock.</p>
            </div>

            <div>
              <label className="block text-xs font-extrabold text-secondary-700 dark:text-slate-200 mb-1.5">
                <span className="inline-flex items-center gap-1">
                  <Printer className="w-3.5 h-3.5" /> Default Printer
                </span>
              </label>
              <select
                value={defaultPrinter}
                onChange={(e) => setDefaultPrinter(e.target.value)}
                className="input-field w-full py-2 text-xs"
              >
                <option value="">System Default Printer</option>
                {printers.map((p) => (
                  <option key={p.name} value={p.name}>
                    {p.displayName} {p.isDefault ? '(Default)' : ''}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="space-y-2.5 pt-1">
            <label className="flex items-center justify-between gap-3 p-3 rounded-xl border border-secondary-200/70 dark:border-slate-800 cursor-pointer">
              <div>
                <p className="text-xs font-extrabold text-secondary-900 dark:text-white">
                  Minimize to System Tray on Close
                </p>
                <p className="text-[11px] text-secondary-500">
                  Keep SignalR critical lab, radiology &amp; ER notifications running in the background.
                </p>
              </div>
              <input
                type="checkbox"
                checked={minimizeToTray}
                onChange={(e) => setMinimizeToTray(e.target.checked)}
                className="w-4 h-4 accent-teal-600"
              />
            </label>

            <label className="flex items-center justify-between gap-3 p-3 rounded-xl border border-secondary-200/70 dark:border-slate-800 cursor-pointer">
              <div>
                <p className="text-xs font-extrabold text-secondary-900 dark:text-white">
                  Silent Thermal / Receipt Printing
                </p>
                <p className="text-[11px] text-secondary-500">
                  Skip OS print preview dialog when printing queue tokens or receipts.
                </p>
              </div>
              <input
                type="checkbox"
                checked={silentPrint}
                onChange={(e) => setSilentPrint(e.target.checked)}
                className="w-4 h-4 accent-teal-600"
              />
            </label>
          </div>

          {desktop.isEncryptionAvailable && (
            <div className="flex items-center gap-2 px-3 py-2 rounded-xl bg-emerald-50 dark:bg-emerald-950/30 border border-emerald-200 dark:border-emerald-800 text-[11px] font-bold text-emerald-700 dark:text-emerald-300">
              <ShieldCheck className="w-4 h-4 shrink-0" />
              <span>OS hardware credential vault (DPAPI / Keychain) is protecting workstation tokens.</span>
            </div>
          )}

          <div className="flex items-center justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={() => dispatch(setServerSettingsOpen(false))}
              className="px-4 py-2 rounded-xl text-xs font-bold text-secondary-600 dark:text-slate-300 hover:bg-secondary-100 dark:hover:bg-slate-800 cursor-pointer"
            >
              Cancel
            </button>
            <button
              type="submit"
              disabled={saving}
              className="px-4 py-2 rounded-xl text-xs font-extrabold bg-primary-600 hover:bg-primary-700 text-white cursor-pointer disabled:opacity-50"
            >
              {saving ? 'Saving...' : 'Save Workstation Config'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

'use client';

import React from 'react';
import Link from 'next/link';
import {
  Activity,
  AlertTriangle,
  ArrowRight,
  BedDouble,
  Building2,
  Columns2,
  ExternalLink,
  Siren,
  TrendingUp,
} from 'lucide-react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { setSplitPaneRoute } from '@/presentation/store/slices/desktopSlice';
import { setActiveBranchId } from '@/presentation/store/slices/erpSlice';
import { StatusBadge } from '@/presentation/components/erp/ErpPrimitives';

export interface WardCensusRow {
  wardId: string;
  wardCode: string;
  wardName: string;
  totalBeds: number;
  occupiedBeds: number;
  availableBeds: number;
  cleaningBeds: number;
}

export interface ExecutiveTelemetry {
  mpiPatients: number;
  censusRows: WardCensusRow[];
  erTotalActive: number;
  erEsi1: number;
  erEsi2: number;
  erEsi3: number;
  erEsi45: number;
  erUntriaged: number;
  totalRevenue: number;
  totalExpenses: number;
  netIncome: number;
  trialBalanced: boolean | null;
  pharmacyAlerts: number;
  assetAlerts: number;
}

interface BranchLite {
  id: string;
  code: string;
  name: string;
  address?: string | null;
  licenseNumber?: string | null;
  isActive: boolean;
}

export function ExecutiveOverviewTab({
  branches,
  telemetry,
}: {
  branches: BranchLite[];
  telemetry: ExecutiveTelemetry;
}) {
  const dispatch = useAppDispatch();
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const isDesktop = useAppSelector((s) => s.desktop?.isDesktop ?? false);

  const maxFin = Math.max(telemetry.totalRevenue, telemetry.totalExpenses, 1);
  const revPct = Math.min(100, Math.round((telemetry.totalRevenue / maxFin) * 100));
  const expPct = Math.min(100, Math.round((telemetry.totalExpenses / maxFin) * 100));

  const launchWallboard = (route: string, label: string) => {
    const bridge = getDesktopBridge();
    if (bridge?.window?.openModuleWindow) {
      void bridge.window.openModuleWindow(route, label);
    } else {
      dispatch(setSplitPaneRoute(route));
    }
  };

  return (
    <div className="grid grid-cols-1 xl:grid-cols-12 gap-6">
      {/* Left 7 cols: Live Clinical & Financial Pulse */}
      <div className="xl:col-span-7 space-y-6">
        {/* IPD Ward-by-Ward Bed Occupancy Visualizer */}
        <div className="glass-card rounded-2xl p-6">
          <div className="flex items-center justify-between mb-4">
            <div>
              <h3 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
                <BedDouble className="w-4 h-4 text-primary-600" />
                Live IPD Ward Occupancy Breakdown
              </h3>
              <p className="text-xs text-secondary-500">Real-time bed utilization across active wards</p>
            </div>
            <Link
              href="/erp/ipd"
              className="text-xs font-extrabold text-primary-600 dark:text-primary-400 hover:underline inline-flex items-center gap-1"
            >
              Open Bed Map <ArrowRight className="w-3.5 h-3.5" />
            </Link>
          </div>

          {telemetry.censusRows.length === 0 ? (
            <p className="text-xs text-secondary-400 py-6 text-center">No active IPD wards on this branch.</p>
          ) : (
            <div className="space-y-3.5">
              {telemetry.censusRows.map((w) => {
                const pct = w.totalBeds > 0 ? Math.round((w.occupiedBeds / w.totalBeds) * 100) : 0;
                const barTone =
                  pct >= 85 ? 'bg-red-500' : pct >= 60 ? 'bg-amber-500' : 'bg-emerald-500';
                return (
                  <div key={w.wardId || w.wardCode} className="space-y-1.5">
                    <div className="flex items-center justify-between text-xs">
                      <span className="font-extrabold text-secondary-900 dark:text-white">
                        <span className="font-mono text-primary-600 dark:text-primary-400 mr-2">{w.wardCode}</span>
                        {w.wardName}
                      </span>
                      <span className="font-mono text-[11px] font-bold text-secondary-600 dark:text-slate-300">
                        {w.occupiedBeds}/{w.totalBeds} occupied ({pct}%) · {w.availableBeds} free · {w.cleaningBeds} cleaning
                      </span>
                    </div>
                    <div className="h-2.5 w-full rounded-full bg-secondary-100 dark:bg-slate-800 overflow-hidden">
                      <div
                        className={`h-full rounded-full transition-all duration-500 ${barTone}`}
                        style={{ width: `${pct}%` }}
                      />
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>

        {/* ER ESI 1-5 Acuity Strip + GL Financial Pulse */}
        <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
          <div className="glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-3">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
                <Siren className="w-4 h-4 text-red-500" />
                ER ESI 1-5 Acuity Pulse
              </h3>
              <button
                type="button"
                onClick={() => launchWallboard('/erp/emergency', 'Emergency ESI 1-5 Board')}
                className="text-[11px] font-extrabold text-primary-600 hover:underline inline-flex items-center gap-1 cursor-pointer"
              >
                {isDesktop ? <ExternalLink className="w-3 h-3" /> : <Columns2 className="w-3 h-3" />}
                Monitor
              </button>
            </div>
            <div className="grid grid-cols-5 gap-2 text-center">
              {[
                { label: 'ESI-1', val: telemetry.erEsi1, cls: 'bg-red-500/15 text-red-600 dark:text-red-400 border-red-500/30' },
                { label: 'ESI-2', val: telemetry.erEsi2, cls: 'bg-orange-500/15 text-orange-600 dark:text-orange-400 border-orange-500/30' },
                { label: 'ESI-3', val: telemetry.erEsi3, cls: 'bg-amber-500/15 text-amber-600 dark:text-amber-400 border-amber-500/30' },
                { label: 'ESI-4/5', val: telemetry.erEsi45, cls: 'bg-blue-500/15 text-blue-600 dark:text-blue-400 border-blue-500/30' },
                { label: 'Wait', val: telemetry.erUntriaged, cls: 'bg-slate-500/15 text-slate-600 dark:text-slate-300 border-slate-500/30' },
              ].map((b) => (
                <div key={b.label} className={`p-2.5 rounded-xl border ${b.cls}`}>
                  <p className="text-lg font-black">{b.val}</p>
                  <p className="text-[10px] font-extrabold uppercase mt-0.5">{b.label}</p>
                </div>
              ))}
            </div>
          </div>

          <div className="glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-3">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
                <TrendingUp className="w-4 h-4 text-emerald-500" />
                GL Financial Pulse (MTD)
              </h3>
              <StatusBadge status={telemetry.trialBalanced === false ? 'CRITICAL' : 'BALANCED'} />
            </div>
            <div className="space-y-2.5 text-xs">
              <div>
                <div className="flex justify-between font-bold mb-1">
                  <span className="text-secondary-500">Revenue</span>
                  <span className="font-mono text-emerald-600 dark:text-emerald-400">
                    ${telemetry.totalRevenue.toLocaleString(undefined, { minimumFractionDigits: 2 })}
                  </span>
                </div>
                <div className="h-2 rounded-full bg-secondary-100 dark:bg-slate-800 overflow-hidden">
                  <div className="h-full bg-emerald-500 rounded-full" style={{ width: `${revPct}%` }} />
                </div>
              </div>
              <div>
                <div className="flex justify-between font-bold mb-1">
                  <span className="text-secondary-500">Expenses</span>
                  <span className="font-mono text-amber-600 dark:text-amber-400">
                    ${telemetry.totalExpenses.toLocaleString(undefined, { minimumFractionDigits: 2 })}
                  </span>
                </div>
                <div className="h-2 rounded-full bg-secondary-100 dark:bg-slate-800 overflow-hidden">
                  <div className="h-full bg-amber-500 rounded-full" style={{ width: `${expPct}%` }} />
                </div>
              </div>
            </div>
          </div>
        </div>
      </div>

      {/* Right 5 cols: Multi-Branch Switcher & Live Compliance Alerts */}
      <div className="xl:col-span-5 space-y-6">
        <div className="glass-card rounded-2xl p-6">
          <div className="flex items-center justify-between mb-4">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
              <Building2 className="w-4 h-4 text-primary-600" />
              Enterprise Campus Network ({branches.length})
            </h3>
            <span className="text-[11px] font-bold text-secondary-500">Click to switch context</span>
          </div>

          <div className="space-y-2.5">
            {branches.map((b) => {
              const isCurrent = b.id === activeBranchId;
              return (
                <button
                  key={b.id}
                  type="button"
                  onClick={() => dispatch(setActiveBranchId(b.id))}
                  className={`w-full text-left p-4 rounded-xl border transition-all cursor-pointer ${
                    isCurrent
                      ? 'border-primary-500 bg-primary-50/70 dark:bg-primary-950/40 shadow-sm'
                      : 'border-secondary-200/70 dark:border-slate-800 hover:border-primary-300 hover:bg-secondary-50/70 dark:hover:bg-slate-900/50'
                  }`}
                >
                  <div className="flex items-center justify-between">
                    <span className="text-xs font-black text-secondary-900 dark:text-white">
                      <span className="font-mono text-primary-600 dark:text-primary-400 mr-2">{b.code}</span>
                      {b.name}
                    </span>
                    <StatusBadge status={isCurrent ? 'ACTIVE' : b.isActive ? 'OPERATIONAL' : 'VOID'} />
                  </div>
                  <p className="text-[11px] text-secondary-500 mt-1">
                    {b.address || 'Primary hospital campus'} {b.licenseNumber ? `· Lic ${b.licenseNumber}` : ''}
                  </p>
                </button>
              );
            })}
          </div>
        </div>

        <div className="glass-card rounded-2xl p-5">
          <h3 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2 mb-3">
            <AlertTriangle className="w-4 h-4 text-amber-500" />
            Compliance &amp; Operations Desk
          </h3>
          <div className="grid grid-cols-2 gap-3 mb-4">
            <Link
              href="/erp/pharmacy"
              className="p-3.5 rounded-xl bg-amber-50/60 dark:bg-amber-950/20 border border-amber-200/70 dark:border-amber-900/50 hover:border-amber-400 transition-colors"
            >
              <p className="text-xl font-black text-amber-700 dark:text-amber-300">{telemetry.pharmacyAlerts}</p>
              <p className="text-[11px] font-bold text-secondary-600 dark:text-slate-300">Pharmacy FEFO Alerts</p>
            </Link>
            <Link
              href="/erp/assets"
              className="p-3.5 rounded-xl bg-blue-50/60 dark:bg-blue-950/20 border border-blue-200/70 dark:border-blue-900/50 hover:border-blue-400 transition-colors"
            >
              <p className="text-xl font-black text-blue-700 dark:text-blue-300">{telemetry.assetAlerts}</p>
              <p className="text-[11px] font-bold text-secondary-600 dark:text-slate-300">CMMS Asset Alerts</p>
            </Link>
          </div>

          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              onClick={() => launchWallboard('/erp/opd', 'OPD Live Queue')}
              className="px-3 py-2 rounded-xl text-xs font-extrabold bg-secondary-100 dark:bg-slate-800 hover:bg-primary-100 dark:hover:bg-primary-950/50 text-secondary-900 dark:text-white inline-flex items-center justify-center gap-1.5 cursor-pointer"
            >
              <Activity className="w-3.5 h-3.5 text-primary-600" />
              {isDesktop ? 'Pop Out OPD' : 'Split OPD'}
            </button>
            <button
              type="button"
              onClick={() => launchWallboard('/erp/finance', 'Finance GL')}
              className="px-3 py-2 rounded-xl text-xs font-extrabold bg-secondary-100 dark:bg-slate-800 hover:bg-primary-100 dark:hover:bg-primary-950/50 text-secondary-900 dark:text-white inline-flex items-center justify-center gap-1.5 cursor-pointer"
            >
              <TrendingUp className="w-3.5 h-3.5 text-emerald-600" />
              {isDesktop ? 'Pop Out Finance' : 'Split Finance'}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}

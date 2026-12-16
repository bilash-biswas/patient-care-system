'use client';

import React, { useState, useEffect } from 'react';
import Link from 'next/link';
import { AxiosError, AxiosResponse } from 'axios';
import {
  AlertCircle,
  CheckCircle2,
  FileDown,
  Loader2,
  Search,
  X,
  Building2,
  AlertTriangle,
} from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { blobToBase64, getDesktopBridge } from '@/core/desktop';
import { useAppSelector } from '@/presentation/store/hooks';

export function extractApiError(err: unknown, fallback = 'Operation failed. Please try again.'): string {
  const axiosErr = err as AxiosError<{ message?: string; error?: string; title?: string }>;
  return (
    axiosErr?.response?.data?.message ||
    axiosErr?.response?.data?.error ||
    axiosErr?.response?.data?.title ||
    (err instanceof Error ? err.message : fallback)
  );
}

export function newIdempotencyKey(prefix: string): string {
  const rand = typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
  return `${prefix}-${rand}`;
}

export function useErpPermission(requiredPermission?: string): boolean {
  const { user } = useAppSelector((s) => s.auth);
  const { permissions } = useAppSelector((s) => s.erp);

  if (!requiredPermission) return true;
  if (user?.role === 'Admin' || user?.role === 'SuperAdmin') return true;
  if (permissions.includes('*') || permissions.includes(requiredPermission)) return true;
  return false;
}

export function ErpPageHeader({
  title,
  subtitle,
  actions,
}: {
  title: string;
  subtitle: string;
  actions?: React.ReactNode;
}) {
  const { branches, activeBranchId } = useAppSelector((s) => s.erp);
  const activeBranch = branches.find((b) => b.id === activeBranchId);

  return (
    <div className="flex flex-col md:flex-row md:items-center md:justify-between gap-4 mb-6">
      <div>
        <div className="flex items-center gap-2.5 flex-wrap">
          <h2 className="text-2xl font-black tracking-tight text-secondary-900 dark:text-white">
            {title}
          </h2>
          {activeBranch && (
            <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-[11px] font-bold bg-primary-50 dark:bg-primary-950/40 text-primary-700 dark:text-primary-300 border border-primary-200/60 dark:border-primary-800/60">
              <Building2 className="w-3.5 h-3.5" />
              {activeBranch.name}
            </span>
          )}
        </div>
        <p className="text-sm text-secondary-500 dark:text-secondary-400 mt-1">{subtitle}</p>
      </div>
      {actions && <div className="flex items-center gap-2.5 flex-wrap">{actions}</div>}
    </div>
  );
}

export function KpiCard({
  label,
  value,
  sublabel,
  icon: Icon,
  tone = 'teal',
}: {
  label: string;
  value: string | number;
  sublabel?: string;
  icon: React.ComponentType<{ className?: string }>;
  tone?: 'teal' | 'blue' | 'amber' | 'red' | 'emerald' | 'purple';
}) {
  const toneClasses: Record<string, string> = {
    teal: 'bg-primary-50 text-primary-600 dark:bg-primary-950/40 dark:text-primary-400',
    blue: 'bg-blue-50 text-blue-600 dark:bg-blue-950/40 dark:text-blue-400',
    amber: 'bg-amber-50 text-amber-600 dark:bg-amber-950/40 dark:text-amber-400',
    red: 'bg-red-50 text-red-600 dark:bg-red-950/40 dark:text-red-400',
    emerald: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-950/40 dark:text-emerald-400',
    purple: 'bg-purple-50 text-purple-600 dark:bg-purple-950/40 dark:text-purple-400',
  };

  return (
    <div className="glass-card rounded-2xl p-5 flex items-center justify-between gap-4">
      <div className="min-w-0">
        <p className="text-xs font-bold uppercase tracking-wider text-secondary-500 dark:text-secondary-400">
          {label}
        </p>
        <p className="text-2xl font-black text-secondary-900 dark:text-white mt-1 truncate">
          {value}
        </p>
        {sublabel && (
          <p className="text-xs text-secondary-500 dark:text-secondary-400 mt-0.5 truncate">
            {sublabel}
          </p>
        )}
      </div>
      <div className={`p-3 rounded-xl shrink-0 ${toneClasses[tone] || toneClasses.teal}`}>
        <Icon className="w-5 h-5" />
      </div>
    </div>
  );
}

export function StatusBadge({ status }: { status: string }) {
  const norm = (status || '').toUpperCase();
  let cls = 'bg-secondary-100 text-secondary-700 dark:bg-slate-800 dark:text-slate-300';

  if (
    ['PAID', 'COMPLETED', 'VERIFIED', 'FINALIZED', 'APPROVED', 'SETTLED', 'OPERATIONAL', 'AVAILABLE', 'NORMAL', 'DISPENSED', 'RECEIVED', 'POSTED', 'BALANCED', 'ACTIVE', 'SIGNED'].includes(norm)
  ) {
    cls = 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950/50 dark:text-emerald-300';
  } else if (
    ['CRITICAL_HIGH', 'CRITICAL_LOW', 'CRITICAL', 'EXPIRED', 'DENIED', 'REJECTED', 'VOID', 'CANCELLED', 'OUT_OF_SERVICE', 'CALIBRATION_OVERDUE', 'PM_OVERDUE', 'ESI-1', 'STAT', 'BREAKDOWN', 'SEVERE'].includes(norm)
  ) {
    cls = 'bg-red-100 text-red-800 dark:bg-red-950/50 dark:text-red-300';
  } else if (
    ['PENDING', 'PENDING_PAYMENT', 'PARTIALLY_PAID', 'PARTIALLY_RECEIVED', 'PARTIALLY_SETTLED', 'CLEANING', 'UNDER_MAINTENANCE', 'NEAR_EXPIRY', 'LOW_STOCK', 'HIGH', 'LOW', 'URGENT', 'ESI-2', 'ESI-3', 'WAITING', 'DRAFT', 'OPEN', 'SUBMITTED'].includes(norm)
  ) {
    cls = 'bg-amber-100 text-amber-800 dark:bg-amber-950/50 dark:text-amber-300';
  } else if (
    ['OCCUPIED', 'ADMITTED', 'IN_CONSULTATION', 'IN_PROGRESS', 'CALLED', 'TRIAGED', 'SCHEDULED', 'CHECKED_IN', 'STUDY_ACQUIRED', 'AMENDED', 'ISSUED', 'IN_LAB'].includes(norm)
  ) {
    cls = 'bg-blue-100 text-blue-800 dark:bg-blue-950/50 dark:text-blue-300';
  }

  return (
    <span className={`inline-flex items-center px-2.5 py-0.5 rounded-full text-[11px] font-extrabold tracking-wide uppercase ${cls}`}>
      {status.replace(/_/g, ' ')}
    </span>
  );
}

export function TabBar<T extends string>({
  tabs,
  active,
  onChange,
}: {
  tabs: { id: T; label: string; badge?: number }[];
  active: T;
  onChange: (id: T) => void;
}) {
  return (
    <div className="flex items-center gap-1.5 overflow-x-auto pb-1 mb-6 border-b border-secondary-200/60 dark:border-slate-800">
      {tabs.map((tab) => {
        const isActive = tab.id === active;
        return (
          <button
            key={tab.id}
            type="button"
            onClick={() => onChange(tab.id)}
            className={`px-4 py-2.5 rounded-t-xl text-xs font-extrabold transition-all whitespace-nowrap cursor-pointer flex items-center gap-2 border-b-2 ${
              isActive
                ? 'border-primary-500 text-primary-600 dark:text-primary-400 bg-primary-50/40 dark:bg-primary-950/20'
                : 'border-transparent text-secondary-500 dark:text-secondary-400 hover:text-secondary-900 dark:hover:text-white'
            }`}
          >
            <span>{tab.label}</span>
            {tab.badge !== undefined && tab.badge > 0 && (
              <span className="px-1.5 py-0.5 text-[10px] rounded-full bg-red-500 text-white font-black">
                {tab.badge}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}

export function InlineBanner({
  tone,
  message,
  onDismiss,
}: {
  tone: 'success' | 'error' | 'warning';
  message: string;
  onDismiss?: () => void;
}) {
  const styles =
    tone === 'success'
      ? 'bg-emerald-50 dark:bg-emerald-950/30 border-emerald-200 dark:border-emerald-800 text-emerald-800 dark:text-emerald-200'
      : tone === 'warning'
        ? 'bg-amber-50 dark:bg-amber-950/30 border-amber-200 dark:border-amber-800 text-amber-800 dark:text-amber-200'
        : 'bg-red-50 dark:bg-red-950/30 border-red-200 dark:border-red-800 text-red-800 dark:text-red-200';

  const Icon = tone === 'success' ? CheckCircle2 : tone === 'warning' ? AlertTriangle : AlertCircle;

  return (
    <div className={`mb-4 rounded-xl border px-4 py-3 flex items-center justify-between gap-3 text-xs font-bold ${styles}`}>
      <div className="flex items-center gap-2.5">
        <Icon className="w-4 h-4 shrink-0" />
        <span>{message}</span>
      </div>
      {onDismiss && (
        <button type="button" onClick={onDismiss} className="opacity-70 hover:opacity-100 cursor-pointer">
          <X className="w-4 h-4" />
        </button>
      )}
    </div>
  );
}

export function ErpModal({
  open,
  title,
  onClose,
  children,
}: {
  open: boolean;
  title: string;
  onClose: () => void;
  children: React.ReactNode;
}) {
  if (!open) return null;
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-950/50 backdrop-blur-sm">
      <div className="w-full max-w-xl bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-800 rounded-2xl shadow-2xl overflow-hidden max-h-[90vh] flex flex-col">
        <div className="px-6 py-4 border-b border-secondary-200/70 dark:border-slate-800 flex items-center justify-between">
          <h3 className="text-base font-black text-secondary-900 dark:text-white">{title}</h3>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-lg text-secondary-400 hover:text-secondary-700 dark:hover:text-white hover:bg-secondary-100 dark:hover:bg-slate-800 cursor-pointer"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
        <div className="p-6 overflow-y-auto">{children}</div>
      </div>
    </div>
  );
}

export function PdfActionButton({
  label = 'PDF',
  fetchPdf,
  fileName,
}: {
  label?: string;
  fetchPdf: () => Promise<AxiosResponse<Blob>>;
  fileName: string;
}) {
  const [busy, setBusy] = useState(false);

  const handleDownload = async () => {
    setBusy(true);
    try {
      const res = await fetchPdf();
      const blob = new Blob([res.data], { type: 'application/pdf' });
      const desktop = getDesktopBridge();
      if (desktop) {
        const base64 = await blobToBase64(blob);
        await desktop.printing.savePdf(fileName, base64);
      } else {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        a.click();
        setTimeout(() => URL.revokeObjectURL(url), 5000);
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <button
      type="button"
      disabled={busy}
      onClick={handleDownload}
      className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold bg-secondary-100 dark:bg-slate-800 text-secondary-700 dark:text-slate-200 hover:bg-primary-50 hover:text-primary-700 dark:hover:bg-primary-950/40 dark:hover:text-primary-300 transition-colors cursor-pointer disabled:opacity-50"
    >
      {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <FileDown className="w-3.5 h-3.5" />}
      <span>{label}</span>
    </button>
  );
}

export interface PickedPatient {
  id: string;
  mrn: string;
  firstName: string;
  lastName: string;
  gender: string;
  dateOfBirth: string;
}

export function PatientMpiPicker({
  selected,
  onSelect,
  placeholder = 'Search patient by MRN, name, or phone...',
}: {
  selected: PickedPatient | null;
  onSelect: (patient: PickedPatient | null) => void;
  placeholder?: string;
}) {
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<PickedPatient[]>([]);
  const [loading, setLoading] = useState(false);
  const [searched, setSearched] = useState(false);

  useEffect(() => {
    const trimmed = query.trim();
    if (trimmed.length < 2) {
      return;
    }
    let cancelled = false;
    const timer = setTimeout(async () => {
      setLoading(true);
      try {
        const res = await erpV1Api.searchPatientsMpi({ search: trimmed, pageSize: 8 });
        const items = res.data?.data?.items ?? [];
        if (!cancelled) {
          setResults(items as PickedPatient[]);
          setSearched(true);
        }
      } catch {
        if (!cancelled) {
          setResults([]);
          setSearched(true);
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    }, 250);

    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [query]);

  if (selected) {
    return (
      <div className="flex items-center justify-between px-3.5 py-2.5 rounded-xl border border-primary-300 dark:border-primary-800 bg-primary-50/50 dark:bg-primary-950/30">
        <div className="text-xs">
          <p className="font-extrabold text-secondary-900 dark:text-white">
            {selected.firstName} {selected.lastName}
          </p>
          <p className="text-primary-700 dark:text-primary-300 font-bold">
            {selected.mrn} · {selected.gender} · DOB {selected.dateOfBirth}
          </p>
        </div>
        <button
          type="button"
          onClick={() => onSelect(null)}
          className="text-xs font-bold text-red-600 hover:underline cursor-pointer"
        >
          Change
        </button>
      </div>
    );
  }

  return (
    <div className="relative">
      <Search className="w-4 h-4 text-secondary-400 absolute left-3 top-1/2 -translate-y-1/2" />
      <input
        type="text"
        value={query}
        onChange={(e) => {
          const next = e.target.value;
          setQuery(next);
          if (next.trim().length < 2) {
            setResults([]);
            setSearched(false);
          }
        }}
        placeholder={placeholder}
        className="input-field w-full !pl-9 py-2 text-xs"
      />
      {loading && <Loader2 className="w-4 h-4 animate-spin text-primary-500 absolute right-3 top-1/2 -translate-y-1/2" />}
      {(results.length > 0 || (searched && !loading && query.trim().length >= 2)) && (
        <div className="absolute left-0 right-0 mt-1.5 bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-700 rounded-xl shadow-xl z-40 max-h-64 overflow-y-auto">
          {results.length === 0 ? (
            <div className="px-3.5 py-3 text-xs text-secondary-500 flex items-center justify-between gap-2">
              <span>No MPI patient matched &ldquo;{query.trim()}&rdquo;.</span>
              <Link
                href="/erp/patients"
                className="font-extrabold text-primary-600 dark:text-primary-400 hover:underline whitespace-nowrap"
              >
                + Register in MPI
              </Link>
            </div>
          ) : (
            results.map((p) => (
              <button
                key={p.id}
                type="button"
                onClick={() => {
                  onSelect(p);
                  setQuery('');
                  setResults([]);
                  setSearched(false);
                }}
                className="w-full text-left px-3.5 py-2.5 hover:bg-primary-50/60 dark:hover:bg-slate-800 border-b last:border-b-0 border-secondary-100 dark:border-slate-800 cursor-pointer"
              >
                <p className="text-xs font-bold text-secondary-900 dark:text-white">
                  {p.firstName} {p.lastName}
                </p>
                <p className="text-[11px] text-secondary-500 dark:text-secondary-400">
                  {p.mrn} · {p.gender} · {p.dateOfBirth}
                </p>
              </button>
            ))
          )}
        </div>
      )}
    </div>
  );
}

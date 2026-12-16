'use client';

import React, { useEffect, useMemo, useState } from 'react';
import { useRouter } from 'next/navigation';
import {
  ArrowRight,
  BedDouble,
  Briefcase,
  Building2,
  FileText,
  FlaskConical,
  Landmark,
  LayoutDashboard,
  ListOrdered,
  Lock,
  Package,
  Printer,
  Receipt,
  ScanLine,
  Search,
  Server,
  ShieldCheck,
  ShieldPlus,
  Siren,
  Truck,
  UserRound,
  Users,
  Wrench,
} from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  setCommandPaletteOpen,
  setServerSettingsOpen,
  setWorkstationLocked,
} from '@/presentation/store/slices/desktopSlice';

interface PaletteAction {
  id: string;
  label: string;
  category: string;
  href?: string;
  permission?: string;
  icon: React.ComponentType<{ className?: string }>;
  onRun?: () => void;
}

interface MpiHit {
  id: string;
  mrn: string;
  firstName: string;
  lastName: string;
}

export function CommandPalette() {
  const isOpen = useAppSelector((s) => s.desktop.isCommandPaletteOpen);
  if (!isOpen) return null;
  return <CommandPaletteContent />;
}

function CommandPaletteContent() {
  const router = useRouter();
  const dispatch = useAppDispatch();
  const { isDesktop } = useAppSelector((s) => s.desktop);
  const { user, isAuthenticated } = useAppSelector((s) => s.auth);
  const { permissions } = useAppSelector((s) => s.erp);

  const [query, setQuery] = useState('');
  const [mpiHits, setMpiHits] = useState<MpiHit[]>([]);

  const role = user?.role || '';
  const hasWildcard = permissions.includes('*') || role === 'Admin' || role === 'SuperAdmin';

  const baseActions = useMemo<PaletteAction[]>(() => {
    const items: PaletteAction[] = [
      { id: 'home', label: 'Dashboard & ERP Command Center', category: 'Navigation', href: '/', icon: LayoutDashboard },
      { id: 'mpi', label: 'Global Patient MPI Registry', category: 'Core HIMS', href: '/erp/patients', permission: 'patients.mpi.read', icon: Users },
      { id: 'opd', label: 'OPD & Live SignalR Queue', category: 'Core HIMS', href: '/erp/opd', permission: 'opd.queue.read', icon: ListOrdered },
      { id: 'clinical', label: 'Clinical EMR & e-Rx Workbench', category: 'Core HIMS', href: '/erp/clinical', permission: 'clinical.encounter.read', icon: FileText },
      { id: 'pharmacy', label: 'Pharmacy FEFO & Dispense Desk', category: 'Core HIMS', href: '/erp/pharmacy', permission: 'pharmacy.formulary.read', icon: Package },
      { id: 'lab', label: 'Laboratory LIS & Results', category: 'Core HIMS', href: '/erp/laboratory', permission: 'lab.order.read', icon: FlaskConical },
      { id: 'billing', label: 'ERP Billing & Cashier Shifts', category: 'Core HIMS', href: '/erp/billing', permission: 'billing.invoice.read', icon: Receipt },
      { id: 'ipd', label: 'IPD Bed Census & eMAR', category: 'Acute', href: '/erp/ipd', permission: 'ipd.ward.read', icon: BedDouble },
      { id: 'er', label: 'Emergency Department (ESI 1-5)', category: 'Acute', href: '/erp/emergency', permission: 'er.visit.read', icon: Siren },
      { id: 'radiology', label: 'Radiology RIS / DICOM PACS', category: 'Acute', href: '/erp/radiology', permission: 'radiology.order.read', icon: ScanLine },
      { id: 'fhir', label: 'HL7 FHIR R4 & Audit Logs', category: 'Interop', href: '/erp/fhir', permission: 'fhir.resource.read', icon: ShieldCheck },
      { id: 'finance', label: 'Finance Double-Entry GL', category: 'Enterprise ERP', href: '/erp/finance', permission: 'finance.journal.read', icon: Landmark },
      { id: 'insurance', label: 'Insurance & TPA Claims', category: 'Enterprise ERP', href: '/erp/insurance', permission: 'insurance.claim.read', icon: ShieldPlus },
      { id: 'procurement', label: 'Procurement (PR -> PO -> GRN)', category: 'Enterprise ERP', href: '/erp/procurement', permission: 'procurement.pr.create', icon: Truck },
      { id: 'assets', label: 'Biomedical Assets CMMS', category: 'Enterprise ERP', href: '/erp/assets', permission: 'assets.registry.read', icon: Wrench },
      { id: 'hr', label: 'HR Roster & Payroll', category: 'Enterprise ERP', href: '/erp/hr', permission: 'hr.roster.read', icon: Briefcase },
      { id: 'admin', label: 'Multi-Branch & RBAC Admin', category: 'Enterprise ERP', href: '/erp/admin', permission: 'identity.branch.manage', icon: Building2 },
    ];

    if (isDesktop) {
      items.push(
        {
          id: 'desktop-server',
          label: 'Hospital API Server & Printer Settings',
          category: 'Workstation',
          icon: Server,
          onRun: () => dispatch(setServerSettingsOpen(true)),
        },
        {
          id: 'desktop-print',
          label: 'Print Current Clinical View',
          category: 'Workstation',
          icon: Printer,
          onRun: () => void getDesktopBridge()?.printing.printCurrentPage(),
        },
        {
          id: 'desktop-lock',
          label: 'Lock Workstation (HIPAA Screen Lock)',
          category: 'Workstation',
          icon: Lock,
          onRun: () => dispatch(setWorkstationLocked(true)),
        }
      );
    }

    return items.filter((item) => !item.permission || hasWildcard || permissions.includes(item.permission));
  }, [dispatch, hasWildcard, isDesktop, permissions]);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') dispatch(setCommandPaletteOpen(false));
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [dispatch]);

  useEffect(() => {
    const trimmed = query.trim();
    if (!isAuthenticated || trimmed.length < 2) {
      return;
    }
    if (!hasWildcard && !permissions.includes('patients.mpi.read')) return;

    let cancelled = false;
    const timer = setTimeout(async () => {
      try {
        const res = await erpV1Api.searchPatientsMpi({ search: trimmed, pageSize: 5 });
        const items = (res.data?.data?.items ?? []) as MpiHit[];
        if (!cancelled) setMpiHits(items);
      } catch {
        if (!cancelled) setMpiHits([]);
      }
    }, 220);

    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [hasWildcard, isAuthenticated, permissions, query]);

  const q = query.trim().toLowerCase();
  const visibleMpiHits = q.length >= 2 ? mpiHits : [];
  const filteredActions = baseActions.filter(
    (a) => !q || a.label.toLowerCase().includes(q) || a.category.toLowerCase().includes(q)
  );

  const runAction = (action: PaletteAction) => {
    dispatch(setCommandPaletteOpen(false));
    if (action.onRun) {
      action.onRun();
    } else if (action.href) {
      router.push(action.href);
    }
  };

  return (
    <div
      className="fixed inset-0 z-[65] flex items-start justify-center pt-20 p-4 bg-slate-950/60 backdrop-blur-sm"
      onClick={() => dispatch(setCommandPaletteOpen(false))}
    >
      <div
        className="w-full max-w-xl bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-800 rounded-2xl shadow-2xl overflow-hidden"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="flex items-center gap-3 px-4 py-3.5 border-b border-secondary-200/70 dark:border-slate-800">
          <Search className="w-4 h-4 text-primary-600 dark:text-primary-400 shrink-0" />
          <input
            autoFocus
            type="text"
            value={query}
            onChange={(e) => {
              const next = e.target.value;
              setQuery(next);
              if (next.trim().length < 2) setMpiHits([]);
            }}
            placeholder="Type an ERP workspace, workstation command, or MPI patient name/MRN..."
            className="flex-1 bg-transparent text-sm text-secondary-900 dark:text-white outline-none placeholder:text-secondary-400"
          />
          <kbd className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-secondary-100 dark:bg-slate-800 text-secondary-500">
            ESC
          </kbd>
        </div>

        <div className="max-h-[400px] overflow-y-auto p-2 space-y-2">
          {visibleMpiHits.length > 0 && (
            <div>
              <p className="px-3 py-1 text-[10px] font-black uppercase tracking-widest text-secondary-400">
                Global MPI Patients
              </p>
              {visibleMpiHits.map((p) => (
                <button
                  key={p.id}
                  type="button"
                  onClick={() => {
                    dispatch(setCommandPaletteOpen(false));
                    router.push('/erp/patients');
                  }}
                  className="w-full flex items-center justify-between px-3 py-2.5 rounded-xl hover:bg-primary-50/70 dark:hover:bg-slate-800 text-left cursor-pointer"
                >
                  <div className="flex items-center gap-2.5">
                    <UserRound className="w-4 h-4 text-teal-600 dark:text-teal-400" />
                    <div>
                      <p className="text-xs font-extrabold text-secondary-900 dark:text-white">
                        {p.firstName} {p.lastName}
                      </p>
                      <p className="text-[11px] text-secondary-500">{p.mrn}</p>
                    </div>
                  </div>
                  <ArrowRight className="w-3.5 h-3.5 text-secondary-400" />
                </button>
              ))}
            </div>
          )}

          <div>
            <p className="px-3 py-1 text-[10px] font-black uppercase tracking-widest text-secondary-400">
              Workspaces &amp; Commands ({filteredActions.length})
            </p>
            {filteredActions.length === 0 ? (
              <p className="px-3 py-6 text-center text-xs text-secondary-500">
                No matching ERP modules or commands.
              </p>
            ) : (
              filteredActions.map((action) => (
                <button
                  key={action.id}
                  type="button"
                  onClick={() => runAction(action)}
                  className="w-full flex items-center justify-between px-3 py-2.5 rounded-xl hover:bg-primary-50/70 dark:hover:bg-slate-800 text-left cursor-pointer"
                >
                  <div className="flex items-center gap-2.5 min-w-0">
                    <action.icon className="w-4 h-4 text-primary-600 dark:text-primary-400 shrink-0" />
                    <span className="text-xs font-bold text-secondary-900 dark:text-white truncate">
                      {action.label}
                    </span>
                  </div>
                  <span className="text-[10px] font-bold px-2 py-0.5 rounded bg-secondary-100 dark:bg-slate-800 text-secondary-500 shrink-0">
                    {action.category}
                  </span>
                </button>
              ))
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

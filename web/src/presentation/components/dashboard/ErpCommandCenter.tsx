'use client';

import React, { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import {
  AlertTriangle,
  ArrowRight,
  BedDouble,
  Briefcase,
  Building2,
  FlaskConical,
  Landmark,
  ListOrdered,
  Package,
  Receipt,
  ScanLine,
  ShieldCheck,
  ShieldPlus,
  Siren,
  TrendingUp,
  Truck,
  Users,
  Wrench,
} from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';
import { KpiCard } from '@/presentation/components/erp/ErpPrimitives';

interface ErpTelemetry {
  mpiPatients: number;
  occupiedBeds: number;
  totalBeds: number;
  erActiveCount: number;
  netIncome: number;
  trialBalanced: boolean | null;
  pharmacyAlerts: number;
  assetAlerts: number;
}

interface QuickLink {
  label: string;
  desc: string;
  href: string;
  icon: React.ComponentType<{ className?: string }>;
  permission?: string;
}

const ERP_LINKS: QuickLink[] = [
  { label: 'Patient MPI', desc: 'Global MRN, Allergies & Consents', href: '/erp/patients', icon: Users, permission: 'patients.mpi.read' },
  { label: 'OPD & Queue', desc: 'Live SignalR Queue & Slots', href: '/erp/opd', icon: ListOrdered, permission: 'opd.queue.read' },
  { label: 'IPD & Beds', desc: 'Ward Census, eMAR & ADT', href: '/erp/ipd', icon: BedDouble, permission: 'ipd.ward.read' },
  { label: 'Emergency (ER)', desc: 'ESI 1-5 Acuity Board', href: '/erp/emergency', icon: Siren, permission: 'er.visit.read' },
  { label: 'Pharmacy FEFO', desc: 'Batch Stock & Dispensing', href: '/erp/pharmacy', icon: Package, permission: 'pharmacy.formulary.read' },
  { label: 'Laboratory LIS', desc: 'LOINC Orders & Verification', href: '/erp/laboratory', icon: FlaskConical, permission: 'lab.order.read' },
  { label: 'Radiology PACS', desc: 'DICOM & OHIF Reports', href: '/erp/radiology', icon: ScanLine, permission: 'radiology.order.read' },
  { label: 'ERP Billing', desc: 'Invoices, Shifts & Stripe', href: '/erp/billing', icon: Receipt, permission: 'billing.invoice.read' },
  { label: 'Finance GL', desc: 'Trial Balance & P&L', href: '/erp/finance', icon: Landmark, permission: 'finance.journal.read' },
  { label: 'Insurance & TPA', desc: 'Claims & Pre-Auth', href: '/erp/insurance', icon: ShieldPlus, permission: 'insurance.claim.read' },
  { label: 'Procurement', desc: 'PR -> PO -> 3-Way GRN', href: '/erp/procurement', icon: Truck, permission: 'procurement.pr.create' },
  { label: 'Assets CMMS', desc: 'Calibration & Work Orders', href: '/erp/assets', icon: Wrench, permission: 'assets.registry.read' },
  { label: 'HR & Payroll', desc: 'Shifts, Leaves & Payslips', href: '/erp/hr', icon: Briefcase, permission: 'hr.roster.read' },
  { label: 'FHIR & Audit', desc: 'R4 $everything & Break-Glass', href: '/erp/fhir', icon: ShieldCheck, permission: 'fhir.resource.read' },
  { label: 'Branch & RBAC', desc: '12 Roles & Departments', href: '/erp/admin', icon: Building2, permission: 'identity.branch.manage' },
];

export function ErpCommandCenter() {
  const { activeBranchId, branches, permissions } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);
  const [telemetry, setTelemetry] = useState<ErpTelemetry | null>(null);

  const loadTelemetry = useCallback(async () => {
    const [mpiRes, censusRes, erRes, tbRes, pnlRes, pharmRes, assetRes] = await Promise.allSettled([
      erpV1Api.searchPatientsMpi({ pageSize: 1 }),
      erpV1Api.getIpdCensus(),
      erpV1Api.getErTrackingBoard(),
      erpV1Api.getTrialBalance(),
      erpV1Api.getIncomeStatement(),
      erpV1Api.getPharmacyAlerts(30),
      erpV1Api.getAssetComplianceAlerts(14),
    ]);

    const mpiPatients = mpiRes.status === 'fulfilled' ? Number(mpiRes.value.data?.data?.totalCount ?? 0) : 0;
    const censusRows = (censusRes.status === 'fulfilled' ? (censusRes.value.data?.data ?? []) : []) as { totalBeds: number; occupiedBeds: number }[];
    const totalBeds = censusRows.reduce((s, r) => s + (r.totalBeds || 0), 0);
    const occupiedBeds = censusRows.reduce((s, r) => s + (r.occupiedBeds || 0), 0);
    const erData = erRes.status === 'fulfilled' ? erRes.value.data?.data : null;
    const erActiveCount = Array.isArray(erData)
      ? erData.length
      : Number(erData?.totalActive ?? (Array.isArray(erData?.visits) ? erData.visits.length : 0));
    const trialBalanced = tbRes.status === 'fulfilled' ? Boolean(tbRes.value.data?.data?.isBalanced) : null;
    const netIncome = pnlRes.status === 'fulfilled' ? Number(pnlRes.value.data?.data?.netIncome ?? 0) : 0;
    const pharmacyAlerts =
      pharmRes.status === 'fulfilled'
        ? Number(pharmRes.value.data?.data?.lowStockCount ?? 0) +
          Number(pharmRes.value.data?.data?.nearExpiryCount ?? 0) +
          Number(pharmRes.value.data?.data?.expiredCount ?? 0)
        : 0;
    const assetAlerts = assetRes.status === 'fulfilled' ? ((assetRes.value.data?.data?.alerts ?? []) as unknown[]).length : 0;

    setTelemetry({
      mpiPatients,
      occupiedBeds,
      totalBeds,
      erActiveCount,
      netIncome,
      trialBalanced,
      pharmacyAlerts,
      assetAlerts,
    });
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadTelemetry();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadTelemetry, activeBranchId]);

  const role = user?.role || '';
  const hasWildcard = permissions.includes('*') || role === 'Admin' || role === 'SuperAdmin';
  const visibleLinks = ERP_LINKS.filter((l) => !l.permission || hasWildcard || permissions.includes(l.permission));
  const activeBranch = branches.find((b) => b.id === activeBranchId);

  const occupancyPct =
    telemetry && telemetry.totalBeds > 0
      ? `${((telemetry.occupiedBeds * 100) / telemetry.totalBeds).toFixed(0)}%`
      : '0%';

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-secondary-900 dark:text-white tracking-tight">
            Hospital ERP Command Center
          </h2>
          <p className="text-xs text-secondary-500">
            Live branch telemetry {activeBranch ? `· ${activeBranch.code} — ${activeBranch.name}` : ''}
          </p>
        </div>
        <Link
          href="/erp/patients"
          className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-extrabold bg-primary-600 text-white hover:bg-primary-700"
        >
          <Users className="w-3.5 h-3.5" /> Open Global MPI
        </Link>
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-4">
        <KpiCard
          label="Global MPI Patients"
          value={telemetry?.mpiPatients ?? 0}
          sublabel="Enterprise MRN index"
          icon={Users}
          tone="teal"
        />
        <KpiCard
          label="IPD Bed Occupancy"
          value={occupancyPct}
          sublabel={`${telemetry?.occupiedBeds ?? 0} / ${telemetry?.totalBeds ?? 0} beds`}
          icon={BedDouble}
          tone="blue"
        />
        <KpiCard
          label="Emergency Active"
          value={telemetry?.erActiveCount ?? 0}
          sublabel="Live ESI board"
          icon={Siren}
          tone={(telemetry?.erActiveCount ?? 0) > 0 ? 'red' : 'emerald'}
        />
        <KpiCard
          label="GL Net Income (MTD)"
          value={`$${(telemetry?.netIncome ?? 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`}
          sublabel={telemetry?.trialBalanced === false ? 'Trial Balance Alert' : 'Trial Balance Verified'}
          icon={TrendingUp}
          tone="emerald"
        />
        <KpiCard
          label="Compliance Alerts"
          value={(telemetry?.pharmacyAlerts ?? 0) + (telemetry?.assetAlerts ?? 0)}
          sublabel={`Pharm ${telemetry?.pharmacyAlerts ?? 0} · CMMS ${telemetry?.assetAlerts ?? 0}`}
          icon={AlertTriangle}
          tone={(telemetry?.pharmacyAlerts ?? 0) + (telemetry?.assetAlerts ?? 0) > 0 ? 'amber' : 'teal'}
        />
      </div>

      <div className="glass-card rounded-2xl p-5">
        <h3 className="text-xs font-black uppercase tracking-wider text-secondary-500 mb-3">
          Quick-Launch Hospital ERP Workspaces ({visibleLinks.length})
        </h3>
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5 gap-3">
          {visibleLinks.map((item) => (
            <Link
              key={item.href}
              href={item.href}
              className="group p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 hover:border-primary-500/60 hover:bg-primary-50/40 dark:hover:bg-primary-950/20 transition-all flex items-start justify-between gap-2"
            >
              <div className="min-w-0">
                <div className="flex items-center gap-2">
                  <item.icon className="w-4 h-4 text-primary-600 dark:text-primary-400 shrink-0" />
                  <span className="text-xs font-black text-secondary-900 dark:text-white truncate">{item.label}</span>
                </div>
                <p className="text-[11px] text-secondary-500 mt-1 truncate">{item.desc}</p>
              </div>
              <ArrowRight className="w-3.5 h-3.5 text-secondary-400 group-hover:text-primary-600 shrink-0 mt-0.5" />
            </Link>
          ))}
        </div>
      </div>
    </div>
  );
}

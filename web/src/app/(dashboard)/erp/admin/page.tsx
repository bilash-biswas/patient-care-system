'use client';

import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  BedDouble,
  Building2,
  Columns2,
  Download,
  KeyRound,
  Layers,
  Monitor,
  Plus,
  RefreshCw,
  Search,
  Server,
  Shield,
  Siren,
  TrendingUp,
  UserPlus,
  Users,
} from 'lucide-react';
import { adminApi, erpV1Api } from '@/core/api';
import { exportWorkstationTextFile } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  setServerSettingsOpen,
  setSplitPaneRoute,
} from '@/presentation/store/slices/desktopSlice';
import { loadErpContext } from '@/presentation/store/slices/erpSlice';
import { DesktopWorkstationTab } from '@/presentation/components/admin/DesktopWorkstationTab';
import {
  ExecutiveOverviewTab,
  ExecutiveTelemetry,
  WardCensusRow,
} from '@/presentation/components/admin/ExecutiveOverviewTab';
import {
  ErpModal,
  InlineBanner,
  KpiCard,
  StatusBadge,
  TabBar,
  extractApiError,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface BranchSummary {
  id: string;
  code: string;
  name: string;
  address?: string | null;
  phone?: string | null;
  email?: string | null;
  licenseNumber?: string | null;
  isActive: boolean;
}

interface DepartmentSummary {
  id: string;
  branchId: string;
  code: string;
  name: string;
  type: string;
  costCenterCode?: string | null;
  isActive: boolean;
}

interface StaffSummary {
  id: string;
  userId: string;
  employeeCode: string;
  primaryBranchId: string;
  primaryDepartmentId?: string | null;
  designation: string;
  specialization?: string | null;
  medicalLicenseNo?: string | null;
  consultationFee: number;
  followUpFee: number;
  isAvailableForOpd: boolean;
}

interface RoleSummary {
  id: string;
  name: string;
  description: string;
  isSystemRole: boolean;
  permissions: string[];
}

interface AdminUserLite {
  id: string;
  email: string;
  fullName?: string;
  firstName?: string;
  lastName?: string;
  role: string;
}

const EMPTY_TELEMETRY: ExecutiveTelemetry = {
  mpiPatients: 0,
  censusRows: [],
  erTotalActive: 0,
  erEsi1: 0,
  erEsi2: 0,
  erEsi3: 0,
  erEsi45: 0,
  erUntriaged: 0,
  totalRevenue: 0,
  totalExpenses: 0,
  netIncome: 0,
  trialBalanced: null,
  pharmacyAlerts: 0,
  assetAlerts: 0,
};

export default function AdminRbacWorkspacePage() {
  const dispatch = useAppDispatch();
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const splitPaneRoute = useAppSelector((s) => s.desktop?.splitPaneRoute ?? null);
  const canManageBranch = useErpPermission('identity.branch.manage');
  const canManageDept = useErpPermission('identity.department.manage');
  const canCreateStaff = useErpPermission('identity.staff.create');
  const canManageRoles = useErpPermission('identity.role.manage');

  const [tab, setTab] = useState<'overview' | 'branches' | 'staff' | 'rbac' | 'workstation'>('overview');
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [branches, setBranches] = useState<BranchSummary[]>([]);
  const [selectedBranchId, setSelectedBranchId] = useState('');
  const [departments, setDepartments] = useState<DepartmentSummary[]>([]);
  const [staff, setStaff] = useState<StaffSummary[]>([]);
  const [roles, setRoles] = useState<RoleSummary[]>([]);
  const [users, setUsers] = useState<AdminUserLite[]>([]);
  const [telemetry, setTelemetry] = useState<ExecutiveTelemetry>(EMPTY_TELEMETRY);

  // Search & Interactive Filter State
  const [staffQuery, setStaffQuery] = useState('');
  const [selectedRoleName, setSelectedRoleName] = useState('');
  const [permQuery, setPermQuery] = useState('');

  // Create Branch Modal
  const [branchModal, setBranchModal] = useState(false);
  const [bCode, setBCode] = useState('');
  const [bName, setBName] = useState('');
  const [bAddress, setBAddress] = useState('');
  const [bPhone, setBPhone] = useState('');
  const [bEmail, setBEmail] = useState('');
  const [bLicense, setBLicense] = useState('');

  // Create Department Modal
  const [deptModal, setDeptModal] = useState(false);
  const [dCode, setDCode] = useState('');
  const [dName, setDName] = useState('');
  const [dType, setDType] = useState('CLINICAL');
  const [dCostCenter, setDCostCenter] = useState('');

  // Create Staff Profile Modal
  const [staffModal, setStaffModal] = useState(false);
  const [stUserId, setStUserId] = useState('');
  const [stEmpCode, setStEmpCode] = useState('');
  const [stBranchId, setStBranchId] = useState('');
  const [stDesignation, setStDesignation] = useState('Consultant Physician');
  const [stSpec, setStSpec] = useState('Internal Medicine');
  const [stLicense, setStLicense] = useState('');
  const [stConsultFee, setStConsultFee] = useState('150');
  const [stFollowUpFee, setStFollowUpFee] = useState('75');

  // Assign Role Form
  const [assignUserId, setAssignUserId] = useState('');
  const [assignBranchId, setAssignBranchId] = useState('');
  const [assignRoleName, setAssignRoleName] = useState('Doctor');

  const loadDepartments = useCallback(async (branchId: string) => {
    if (!branchId) return;
    try {
      const res = await erpV1Api.getDepartments(branchId);
      setDepartments((res.data?.data ?? []) as DepartmentSummary[]);
    } catch {
      setDepartments([]);
    }
  }, []);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [
        bRes,
        stRes,
        roleRes,
        uRes,
        mpiRes,
        censusRes,
        erRes,
        tbRes,
        pnlRes,
        pharmRes,
        assetRes,
      ] = await Promise.allSettled([
        erpV1Api.getBranches(),
        erpV1Api.getStaff(),
        erpV1Api.getRoles(),
        adminApi.getUsers({ pageSize: 100 }),
        erpV1Api.searchPatientsMpi({ pageSize: 1 }),
        erpV1Api.getIpdCensus(),
        erpV1Api.getErTrackingBoard(),
        erpV1Api.getTrialBalance(),
        erpV1Api.getIncomeStatement(),
        erpV1Api.getPharmacyAlerts(30),
        erpV1Api.getAssetComplianceAlerts(14),
      ]);

      const loadedBranches =
        bRes.status === 'fulfilled' ? ((bRes.value.data?.data ?? []) as BranchSummary[]) : [];
      const loadedRoles =
        roleRes.status === 'fulfilled' ? ((roleRes.value.data?.data ?? []) as RoleSummary[]) : [];
      setBranches(loadedBranches);
      setStaff(stRes.status === 'fulfilled' ? ((stRes.value.data?.data ?? []) as StaffSummary[]) : []);
      setRoles(loadedRoles);
      if (!selectedRoleName && loadedRoles.length > 0) {
        setSelectedRoleName(loadedRoles[0].name);
      }

      const rawUsers =
        uRes.status === 'fulfilled' ? (uRes.value.data?.data?.items ?? uRes.value.data?.data ?? []) : [];
      setUsers(Array.isArray(rawUsers) ? (rawUsers as AdminUserLite[]) : []);

      // Executive Telemetry
      const erData = erRes.status === 'fulfilled' ? erRes.value.data?.data : null;
      const erTotalActive = Array.isArray(erData)
        ? erData.length
        : Number(erData?.totalActive ?? (Array.isArray(erData?.visits) ? erData.visits.length : 0));

      const censusRows = (
        censusRes.status === 'fulfilled' ? (censusRes.value.data?.data ?? []) : []
      ) as WardCensusRow[];

      const pnl = pnlRes.status === 'fulfilled' ? pnlRes.value.data?.data : null;
      const pharm = pharmRes.status === 'fulfilled' ? pharmRes.value.data?.data : null;
      const asset = assetRes.status === 'fulfilled' ? assetRes.value.data?.data : null;

      setTelemetry({
        mpiPatients: mpiRes.status === 'fulfilled' ? Number(mpiRes.value.data?.data?.totalCount ?? 0) : 0,
        censusRows,
        erTotalActive,
        erEsi1: Number(erData?.esi1Count ?? 0),
        erEsi2: Number(erData?.esi2Count ?? 0),
        erEsi3: Number(erData?.esi3Count ?? 0),
        erEsi45: Number(erData?.esi4And5Count ?? 0),
        erUntriaged: Number(erData?.untriagedCount ?? 0),
        totalRevenue: Number(pnl?.totalRevenue ?? 0),
        totalExpenses: Number(pnl?.totalExpenses ?? 0),
        netIncome: Number(pnl?.netIncome ?? 0),
        trialBalanced: tbRes.status === 'fulfilled' ? Boolean(tbRes.value.data?.data?.isBalanced) : null,
        pharmacyAlerts:
          Number(pharm?.lowStockCount ?? 0) +
          Number(pharm?.nearExpiryCount ?? 0) +
          Number(pharm?.expiredCount ?? 0),
        assetAlerts: Array.isArray(asset?.alerts) ? asset.alerts.length : 0,
      });

      const targetBranch = selectedBranchId || activeBranchId || loadedBranches[0]?.id || '';
      if (targetBranch) {
        setSelectedBranchId(targetBranch);
        await loadDepartments(targetBranch);
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load Executive Admin data.') });
    } finally {
      setLoading(false);
    }
  }, [activeBranchId, loadDepartments, selectedBranchId, selectedRoleName]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const handleSelectBranch = (id: string) => {
    setSelectedBranchId(id);
    void loadDepartments(id);
  };

  const handleCreateBranch = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.createBranch({
        code: bCode.trim(),
        name: bName.trim(),
        address: bAddress.trim() || undefined,
        phone: bPhone.trim() || undefined,
        email: bEmail.trim() || undefined,
        licenseNumber: bLicense.trim() || undefined,
      });
      setBranchModal(false);
      setBCode('');
      setBName('');
      setBanner({ tone: 'success', message: 'Hospital branch created and added to branch switcher.' });
      void dispatch(loadErpContext());
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to create branch.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleCreateDepartment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedBranchId) return;
    setSubmitting(true);
    try {
      await erpV1Api.createDepartment(selectedBranchId, {
        code: dCode.trim(),
        name: dName.trim(),
        type: dType,
        costCenterCode: dCostCenter.trim() || undefined,
      });
      setDeptModal(false);
      setDCode('');
      setDName('');
      setBanner({ tone: 'success', message: 'Department created in selected branch.' });
      await loadDepartments(selectedBranchId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to create department.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleCreateStaff = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.createStaffProfile({
        userId: stUserId.trim(),
        employeeCode: stEmpCode.trim(),
        primaryBranchId: stBranchId || selectedBranchId || branches[0]?.id,
        designation: stDesignation.trim(),
        specialization: stSpec.trim() || undefined,
        medicalLicenseNo: stLicense.trim() || undefined,
        consultationFee: parseFloat(stConsultFee) || 0,
        followUpFee: parseFloat(stFollowUpFee) || 0,
        isAvailableForOpd: true,
      });
      setStaffModal(false);
      setStEmpCode('');
      setBanner({ tone: 'success', message: 'Staff clinical profile created.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to create staff profile.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleAssignRole = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.assignBranchRole({
        userId: assignUserId.trim(),
        branchId: assignBranchId || selectedBranchId || branches[0]?.id,
        roleName: assignRoleName,
      });
      setBanner({ tone: 'success', message: `Role '${assignRoleName}' assigned on selected branch.` });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to assign branch role.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleExportRbacJson = async () => {
    const res = await exportWorkstationTextFile({
      defaultName: 'patientcare-rbac-matrix.json',
      extension: 'json',
      content: JSON.stringify({ exportedAt: new Date().toISOString(), branches, roles }, null, 2),
    });
    if (res.saved) {
      setBanner({
        tone: 'success',
        message: res.filePath ? `RBAC matrix exported to ${res.filePath}` : 'RBAC matrix JSON exported.',
      });
    }
  };

  const handleExportStaffCsv = async () => {
    const header = 'EmployeeCode,Designation,Specialization,MedicalLicense,ConsultFee,FollowUpFee,OpdAvailable';
    const rows = staff.map(
      (s) =>
        `"${s.employeeCode}","${s.designation}","${s.specialization || ''}","${s.medicalLicenseNo || ''}",${s.consultationFee},${s.followUpFee},${s.isAvailableForOpd}`
    );
    const res = await exportWorkstationTextFile({
      defaultName: 'patientcare-staff-directory.csv',
      extension: 'csv',
      content: [header, ...rows].join('\n'),
    });
    if (res.saved) {
      setBanner({
        tone: 'success',
        message: res.filePath ? `Staff directory saved to ${res.filePath}` : 'Staff directory CSV exported.',
      });
    }
  };

  const filteredStaff = useMemo(() => {
    const q = staffQuery.trim().toLowerCase();
    if (!q) return staff;
    return staff.filter((s) =>
      `${s.employeeCode} ${s.designation} ${s.specialization || ''} ${s.medicalLicenseNo || ''}`
        .toLowerCase()
        .includes(q)
    );
  }, [staff, staffQuery]);

  const activeRole = useMemo(
    () => roles.find((r) => r.name === selectedRoleName) ?? roles[0] ?? null,
    [roles, selectedRoleName]
  );

  const groupedRolePermissions = useMemo(() => {
    if (!activeRole) return {} as Record<string, string[]>;
    const q = permQuery.trim().toLowerCase();
    const groups: Record<string, string[]> = {};
    for (const perm of activeRole.permissions) {
      if (q && !perm.toLowerCase().includes(q)) continue;
      const domain = perm.includes('.') ? perm.split('.')[0].toUpperCase() : 'SYSTEM';
      if (!groups[domain]) groups[domain] = [];
      groups[domain].push(perm);
    }
    return groups;
  }, [activeRole, permQuery]);

  const totalBeds = telemetry.censusRows.reduce((s, r) => s + (r.totalBeds || 0), 0);
  const occupiedBeds = telemetry.censusRows.reduce((s, r) => s + (r.occupiedBeds || 0), 0);
  const occPct = totalBeds > 0 ? `${Math.round((occupiedBeds / totalBeds) * 100)}%` : '0%';
  const activeBranch = branches.find((b) => b.id === (activeBranchId || selectedBranchId));

  const userDisplay = (u: AdminUserLite) =>
    `${u.fullName || `${u.firstName || ''} ${u.lastName || ''}`.trim() || u.email} (${u.email})`;

  return (
    <div className="space-y-6">
      {/* Executive Glassmorphic Wide Hero Banner */}
      <div className="relative overflow-hidden rounded-3xl bg-gradient-to-br from-slate-900 via-teal-950 to-slate-950 text-white p-6 lg:p-7 border border-teal-800/40 shadow-xl">
        <div className="relative z-10 flex flex-col xl:flex-row xl:items-center xl:justify-between gap-5">
          <div>
            <div className="flex items-center gap-2.5 flex-wrap">
              <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[10px] font-black uppercase tracking-widest bg-teal-500/20 text-teal-300 border border-teal-400/30">
                <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse" />
                Executive Admin Control Plane
              </span>
              {activeBranch && (
                <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-bold bg-white/10 text-slate-200 border border-white/15">
                  <Building2 className="w-3.5 h-3.5 text-teal-300" />
                  {activeBranch.code} — {activeBranch.name}
                </span>
              )}
            </div>
            <h2 className="text-2xl lg:text-3xl font-black tracking-tight mt-2">
              Enterprise Hospital Operations &amp; Governance
            </h2>
            <p className="text-xs lg:text-sm text-slate-300 mt-1 max-w-3xl">
              Wide-screen multi-branch executive telemetry, cost-center departments, credentialed clinical staff,
              12-role RBAC permission governance, and Electron workstation fleet controls.
            </p>
          </div>

          <div className="flex items-center gap-2 flex-wrap">
            <button
              type="button"
              onClick={() => void loadData()}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold bg-white/10 hover:bg-white/20 text-white border border-white/15 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
              Refresh
            </button>
            <button
              type="button"
              onClick={() => dispatch(setSplitPaneRoute(splitPaneRoute ? null : '/erp/emergency'))}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold bg-white/10 hover:bg-white/20 text-white border border-white/15 cursor-pointer"
            >
              <Columns2 className="w-3.5 h-3.5 text-teal-300" />
              {splitPaneRoute ? 'Close Split' : 'Split ER Monitor'}
            </button>
            <button
              type="button"
              onClick={() => void handleExportRbacJson()}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold bg-white/10 hover:bg-white/20 text-white border border-white/15 cursor-pointer"
            >
              <Download className="w-3.5 h-3.5 text-teal-300" />
              Export RBAC
            </button>
            <button
              type="button"
              onClick={() => dispatch(setServerSettingsOpen(true))}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold bg-white/10 hover:bg-white/20 text-white border border-white/15 cursor-pointer"
            >
              <Server className="w-3.5 h-3.5 text-teal-300" />
              Workstation
            </button>
            {canCreateStaff && (
              <button
                type="button"
                onClick={() => {
                  setStBranchId(selectedBranchId || branches[0]?.id || '');
                  setStUserId(users[0]?.id || '');
                  setStaffModal(true);
                }}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-extrabold bg-slate-800 hover:bg-slate-700 text-white border border-slate-700 cursor-pointer"
              >
                <UserPlus className="w-3.5 h-3.5" />
                Add Staff
              </button>
            )}
            {canManageBranch && (
              <button
                type="button"
                onClick={() => setBranchModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-black bg-teal-500 hover:bg-teal-400 text-slate-950 shadow-lg shadow-teal-500/20 cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                New Branch
              </button>
            )}
          </div>
        </div>
      </div>

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      {/* 6-Column Ultra-Wide Executive KPI Strip */}
      <div className="grid grid-cols-2 md:grid-cols-3 2xl:grid-cols-6 gap-4">
        <KpiCard label="Hospital Branches" value={branches.length} sublabel={`${departments.length} branch depts`} icon={Building2} tone="teal" />
        <KpiCard label="Global MPI Index" value={telemetry.mpiPatients} sublabel="Enterprise MRN patients" icon={Users} tone="blue" />
        <KpiCard label="IPD Occupancy" value={occPct} sublabel={`${occupiedBeds} / ${totalBeds} beds`} icon={BedDouble} tone="purple" />
        <KpiCard label="Emergency Active" value={telemetry.erTotalActive} sublabel={`ESI-1: ${telemetry.erEsi1}`} icon={Siren} tone={telemetry.erTotalActive > 0 ? 'red' : 'emerald'} />
        <KpiCard
          label="GL Net Income"
          value={`$${telemetry.netIncome.toLocaleString(undefined, { maximumFractionDigits: 0 })}`}
          sublabel={telemetry.trialBalanced === false ? 'Unbalanced' : 'Trial Balance OK'}
          icon={TrendingUp}
          tone="emerald"
        />
        <KpiCard
          label="Staff & RBAC"
          value={`${staff.length} / ${roles.length}`}
          sublabel="Profiles / System roles"
          icon={Shield}
          tone="amber"
        />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'overview', label: 'Executive Overview' },
          { id: 'branches', label: `Branches (${branches.length}) & Departments` },
          { id: 'staff', label: `Staff Directory (${staff.length})` },
          { id: 'rbac', label: `12-Role RBAC Matrix (${roles.length})` },
          { id: 'workstation', label: 'Desktop Workstation & Monitors' },
        ]}
      />

      {tab === 'overview' && <ExecutiveOverviewTab branches={branches} telemetry={telemetry} />}

      {tab === 'workstation' && <DesktopWorkstationTab />}

      {tab === 'branches' && (
        <div className="grid grid-cols-1 xl:grid-cols-12 gap-6">
          <div className="xl:col-span-5 glass-card rounded-2xl p-5">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-4 flex items-center gap-2">
              <Building2 className="w-4 h-4 text-primary-600" />
              Hospital Campuses ({branches.length})
            </h3>
            <div className="space-y-2.5">
              {branches.map((b) => {
                const selected = b.id === selectedBranchId;
                return (
                  <button
                    key={b.id}
                    type="button"
                    onClick={() => handleSelectBranch(b.id)}
                    className={`w-full text-left p-4 rounded-xl border transition-all cursor-pointer ${
                      selected
                        ? 'border-primary-500 bg-primary-50/50 dark:bg-primary-950/30 shadow-xs'
                        : 'border-secondary-200/70 dark:border-slate-800 hover:bg-secondary-50 dark:hover:bg-slate-900/50'
                    }`}
                  >
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-black text-secondary-900 dark:text-white">
                        <span className="font-mono text-primary-600 dark:text-primary-400 mr-2">{b.code}</span>
                        {b.name}
                      </span>
                      <StatusBadge status={b.isActive ? 'ACTIVE' : 'CANCELLED'} />
                    </div>
                    <p className="text-[11px] text-secondary-500 mt-1">
                      {b.address || 'Main campus'} {b.licenseNumber ? `· License ${b.licenseNumber}` : ''}
                    </p>
                  </button>
                );
              })}
            </div>
          </div>

          <div className="xl:col-span-7 glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-4">
              <div>
                <h3 className="text-sm font-black text-secondary-900 dark:text-white flex items-center gap-2">
                  <Layers className="w-4 h-4 text-primary-600" />
                  Cost-Center Departments ({departments.length})
                </h3>
                <p className="text-xs text-secondary-500">
                  {branches.find((b) => b.id === selectedBranchId)?.name || 'Select a branch'}
                </p>
              </div>
              {canManageDept && selectedBranchId && (
                <button
                  type="button"
                  onClick={() => setDeptModal(true)}
                  className="inline-flex items-center gap-1 px-3 py-1.5 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white cursor-pointer"
                >
                  <Plus className="w-3.5 h-3.5" /> Add Department
                </button>
              )}
            </div>
            {departments.length === 0 ? (
              <p className="text-xs text-secondary-400 py-8 text-center">No departments configured for this branch.</p>
            ) : (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {departments.map((d) => (
                  <div
                    key={d.id}
                    className="p-4 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex items-center justify-between gap-2 bg-secondary-50/40 dark:bg-slate-900/40"
                  >
                    <div className="min-w-0">
                      <p className="text-xs font-black text-secondary-900 dark:text-white truncate">
                        <span className="font-mono text-primary-600 mr-2">{d.code}</span>
                        {d.name}
                      </p>
                      <p className="text-[11px] text-secondary-500 mt-0.5">
                        GL Cost Center: <span className="font-mono">{d.costCenterCode || 'Unassigned'}</span>
                      </p>
                    </div>
                    <StatusBadge status={d.type} />
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      {tab === 'staff' && (
        <div className="glass-card rounded-2xl p-5 space-y-4">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="relative flex-1 min-w-[240px] max-w-md">
              <Search className="w-4 h-4 text-secondary-400 absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={staffQuery}
                onChange={(e) => setStaffQuery(e.target.value)}
                placeholder="Filter staff by employee code, designation, specialty, or license..."
                className="input-field w-full !pl-9 py-2 text-xs"
              />
            </div>
            <button
              type="button"
              onClick={() => void handleExportStaffCsv()}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-100 dark:bg-slate-800 hover:bg-primary-100 text-secondary-800 dark:text-slate-200 cursor-pointer"
            >
              <Download className="w-3.5 h-3.5" />
              Export CSV
            </button>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead>
                <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                  <th className="py-2.5">Emp Code</th>
                  <th className="py-2.5">Designation</th>
                  <th className="py-2.5">Specialization</th>
                  <th className="py-2.5">Medical License</th>
                  <th className="py-2.5 text-right">Consult / Follow-up</th>
                  <th className="py-2.5 text-right">OPD Status</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
                {filteredStaff.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="py-8 text-center text-secondary-400">
                      No matching staff profiles found.
                    </td>
                  </tr>
                ) : (
                  filteredStaff.map((s) => (
                    <tr key={s.id} className="hover:bg-secondary-50/50 dark:hover:bg-slate-900/40">
                      <td className="py-3 font-mono font-black text-primary-600 dark:text-primary-400">{s.employeeCode}</td>
                      <td className="py-3 font-bold text-secondary-900 dark:text-white">{s.designation}</td>
                      <td className="py-3 text-secondary-600 dark:text-slate-300">{s.specialization || '—'}</td>
                      <td className="py-3 font-mono text-secondary-500">{s.medicalLicenseNo || '—'}</td>
                      <td className="py-3 text-right font-mono font-bold">
                        ${s.consultationFee.toFixed(0)} / ${s.followUpFee.toFixed(0)}
                      </td>
                      <td className="py-3 text-right">
                        <StatusBadge status={s.isAvailableForOpd ? 'ACTIVE' : 'DRAFT'} />
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'rbac' && (
        <div className="space-y-6">
          {/* Assign Branch Role Form */}
          {canManageRoles && (
            <div className="glass-card rounded-2xl p-5">
              <div className="flex items-center gap-2 mb-3">
                <KeyRound className="w-4 h-4 text-primary-600" />
                <h3 className="text-sm font-black text-secondary-900 dark:text-white">
                  Assign Branch-Scoped Role to User
                </h3>
              </div>
              <form onSubmit={handleAssignRole} className="grid grid-cols-1 md:grid-cols-4 gap-3 items-end">
                <div>
                  <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">User</label>
                  {users.length > 0 ? (
                    <select value={assignUserId} onChange={(e) => setAssignUserId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                      <option value="">Select user...</option>
                      {users.map((u) => (
                        <option key={u.id} value={u.id}>{userDisplay(u)}</option>
                      ))}
                    </select>
                  ) : (
                    <input value={assignUserId} onChange={(e) => setAssignUserId(e.target.value)} placeholder="User GUID..." className="input-field w-full py-2 text-xs font-mono" required />
                  )}
                </div>
                <div>
                  <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Branch</label>
                  <select value={assignBranchId || selectedBranchId} onChange={(e) => setAssignBranchId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                    {branches.map((b) => (
                      <option key={b.id} value={b.id}>{b.name} ({b.code})</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Role</label>
                  <select value={assignRoleName} onChange={(e) => setAssignRoleName(e.target.value)} className="input-field w-full py-2 text-xs" required>
                    {roles.map((r) => (
                      <option key={r.id} value={r.name}>{r.name}</option>
                    ))}
                  </select>
                </div>
                <button
                  type="submit"
                  disabled={submitting}
                  className="py-2 rounded-xl text-xs font-black bg-primary-600 hover:bg-primary-700 text-white cursor-pointer disabled:opacity-50"
                >
                  Assign Role
                </button>
              </form>
            </div>
          )}

          {/* Wide Interactive 12-Role Split Explorer */}
          <div className="grid grid-cols-1 xl:grid-cols-12 gap-6">
            <div className="xl:col-span-4 glass-card rounded-2xl p-4 space-y-2">
              <h4 className="text-xs font-black uppercase tracking-wider text-secondary-500 px-2 pb-1">
                System Roles ({roles.length})
              </h4>
              {roles.map((role) => {
                const selected = activeRole?.id === role.id;
                return (
                  <button
                    key={role.id}
                    type="button"
                    onClick={() => setSelectedRoleName(role.name)}
                    className={`w-full text-left p-3.5 rounded-xl border transition-all cursor-pointer ${
                      selected
                        ? 'border-primary-500 bg-primary-50/70 dark:bg-primary-950/40'
                        : 'border-secondary-200/60 dark:border-slate-800 hover:bg-secondary-50 dark:hover:bg-slate-900/50'
                    }`}
                  >
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-black text-secondary-900 dark:text-white">{role.name}</span>
                      <span className="text-[10px] font-black px-2 py-0.5 rounded-full bg-primary-100 dark:bg-primary-950/60 text-primary-700 dark:text-primary-300">
                        {role.permissions.length} perms
                      </span>
                    </div>
                    <p className="text-[11px] text-secondary-500 mt-1 line-clamp-1">{role.description}</p>
                  </button>
                );
              })}
            </div>

            <div className="xl:col-span-8 glass-card rounded-2xl p-5">
              {activeRole ? (
                <>
                  <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
                    <div>
                      <h4 className="text-base font-black text-secondary-900 dark:text-white flex items-center gap-2">
                        <Monitor className="w-4 h-4 text-primary-600" />
                        {activeRole.name} Permission Matrix
                      </h4>
                      <p className="text-xs text-secondary-500">{activeRole.description}</p>
                    </div>
                    <div className="relative w-64">
                      <Search className="w-3.5 h-3.5 text-secondary-400 absolute left-3 top-1/2 -translate-y-1/2" />
                      <input
                        type="text"
                        value={permQuery}
                        onChange={(e) => setPermQuery(e.target.value)}
                        placeholder="Filter permissions..."
                        className="input-field w-full !pl-8 py-1.5 text-xs"
                      />
                    </div>
                  </div>

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    {Object.entries(groupedRolePermissions).map(([domain, perms]) => (
                      <div
                        key={domain}
                        className="p-4 rounded-xl border border-secondary-200/70 dark:border-slate-800 bg-secondary-50/40 dark:bg-slate-900/40"
                      >
                        <p className="text-[10px] font-black uppercase tracking-widest text-primary-600 dark:text-primary-400 mb-2">
                          {domain} ({perms.length})
                        </p>
                        <div className="flex flex-wrap gap-1.5">
                          {perms.map((perm) => (
                            <span
                              key={perm}
                              className="px-2 py-0.5 rounded-md bg-white dark:bg-slate-800 border border-secondary-200/70 dark:border-slate-700 text-[10px] font-mono font-bold text-secondary-700 dark:text-slate-300"
                            >
                              {perm}
                            </span>
                          ))}
                        </div>
                      </div>
                    ))}
                  </div>
                </>
              ) : (
                <p className="text-xs text-secondary-400 py-8 text-center">No RBAC roles loaded.</p>
              )}
            </div>
          </div>
        </div>
      )}

      {/* Create Branch Modal */}
      <ErpModal open={branchModal} title="Create Hospital Branch" onClose={() => setBranchModal(false)}>
        <form onSubmit={handleCreateBranch} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Branch Code</label>
              <input value={bCode} onChange={(e) => setBCode(e.target.value)} placeholder="NORTH-02" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">License #</label>
              <input value={bLicense} onChange={(e) => setBLicense(e.target.value)} placeholder="HOSP-LIC-2026" className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Branch Name</label>
            <input value={bName} onChange={(e) => setBName(e.target.value)} placeholder="North Metro Specialty Campus" className="input-field w-full py-2 text-xs" required />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Address</label>
            <input value={bAddress} onChange={(e) => setBAddress(e.target.value)} className="input-field w-full py-2 text-xs" />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Phone</label>
              <input value={bPhone} onChange={(e) => setBPhone(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Email</label>
              <input type="email" value={bEmail} onChange={(e) => setBEmail(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Create Branch
          </button>
        </form>
      </ErpModal>

      {/* Create Department Modal */}
      <ErpModal open={deptModal} title="Add Branch Department" onClose={() => setDeptModal(false)}>
        <form onSubmit={handleCreateDepartment} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Department Code</label>
              <input value={dCode} onChange={(e) => setDCode(e.target.value)} placeholder="CARDIO" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Type</label>
              <select value={dType} onChange={(e) => setDType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="CLINICAL">CLINICAL</option>
                <option value="DIAGNOSTIC">DIAGNOSTIC</option>
                <option value="SUPPORT">SUPPORT</option>
                <option value="ADMIN">ADMIN</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Department Name</label>
            <input value={dName} onChange={(e) => setDName(e.target.value)} placeholder="Cardiology & Cath Lab" className="input-field w-full py-2 text-xs" required />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">GL Cost Center Code</label>
            <input value={dCostCenter} onChange={(e) => setDCostCenter(e.target.value)} placeholder="CC-410" className="input-field w-full py-2 text-xs font-mono" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Create Department
          </button>
        </form>
      </ErpModal>

      {/* Create Staff Profile Modal */}
      <ErpModal open={staffModal} title="Create Staff Clinical Profile" onClose={() => setStaffModal(false)}>
        <form onSubmit={handleCreateStaff} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">User Account</label>
              {users.length > 0 ? (
                <select value={stUserId} onChange={(e) => setStUserId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                  {users.map((u) => (
                    <option key={u.id} value={u.id}>{userDisplay(u)}</option>
                  ))}
                </select>
              ) : (
                <input value={stUserId} onChange={(e) => setStUserId(e.target.value)} placeholder="User GUID..." className="input-field w-full py-2 text-xs font-mono" required />
              )}
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Employee Code</label>
              <input value={stEmpCode} onChange={(e) => setStEmpCode(e.target.value)} placeholder="DOC-204" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Primary Branch</label>
              <select value={stBranchId} onChange={(e) => setStBranchId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                {branches.map((b) => (
                  <option key={b.id} value={b.id}>{b.name}</option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Medical License #</label>
              <input value={stLicense} onChange={(e) => setStLicense(e.target.value)} placeholder="MD-99104" className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Designation</label>
              <input value={stDesignation} onChange={(e) => setStDesignation(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Specialization</label>
              <input value={stSpec} onChange={(e) => setStSpec(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Consultation Fee ($)</label>
              <input type="number" min="0" value={stConsultFee} onChange={(e) => setStConsultFee(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Follow-Up Fee ($)</label>
              <input type="number" min="0" value={stFollowUpFee} onChange={(e) => setStFollowUpFee(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Create Staff Profile
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

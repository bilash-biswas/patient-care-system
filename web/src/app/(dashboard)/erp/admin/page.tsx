'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  Building2,
  KeyRound,
  Layers,
  Plus,
  RefreshCw,
  Shield,
  UserPlus,
  Users,
} from 'lucide-react';
import { adminApi, erpV1Api } from '@/core/api';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { loadErpContext } from '@/presentation/store/slices/erpSlice';
import {
  ErpModal,
  ErpPageHeader,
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

export default function AdminRbacWorkspacePage() {
  const dispatch = useAppDispatch();
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canManageBranch = useErpPermission('identity.branch.manage');
  const canManageDept = useErpPermission('identity.department.manage');
  const canCreateStaff = useErpPermission('identity.staff.create');
  const canManageRoles = useErpPermission('identity.role.manage');

  const [tab, setTab] = useState<'branches' | 'staff' | 'rbac'>('branches');
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [branches, setBranches] = useState<BranchSummary[]>([]);
  const [selectedBranchId, setSelectedBranchId] = useState('');
  const [departments, setDepartments] = useState<DepartmentSummary[]>([]);
  const [staff, setStaff] = useState<StaffSummary[]>([]);
  const [roles, setRoles] = useState<RoleSummary[]>([]);
  const [users, setUsers] = useState<AdminUserLite[]>([]);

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
      const [bRes, stRes, roleRes, uRes] = await Promise.all([
        erpV1Api.getBranches(),
        erpV1Api.getStaff(),
        erpV1Api.getRoles(),
        adminApi.getUsers({ pageSize: 100 }).catch(() => ({ data: { data: { items: [] } } })),
      ]);
      const loadedBranches = (bRes.data?.data ?? []) as BranchSummary[];
      setBranches(loadedBranches);
      setStaff((stRes.data?.data ?? []) as StaffSummary[]);
      setRoles((roleRes.data?.data ?? []) as RoleSummary[]);

      const rawUsers = uRes.data?.data?.items ?? uRes.data?.data ?? [];
      setUsers(Array.isArray(rawUsers) ? (rawUsers as AdminUserLite[]) : []);

      const targetBranch = selectedBranchId || activeBranchId || loadedBranches[0]?.id || '';
      if (targetBranch) {
        setSelectedBranchId(targetBranch);
        await loadDepartments(targetBranch);
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load Branch & RBAC Admin data.') });
    } finally {
      setLoading(false);
    }
  }, [activeBranchId, selectedBranchId, loadDepartments]);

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

  const userDisplay = (u: AdminUserLite) =>
    `${u.fullName || `${u.firstName || ''} ${u.lastName || ''}`.trim() || u.email} (${u.email})`;

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="Branch, Staff & RBAC Admin"
        subtitle="Multi-branch hospital hierarchy, cost-center departments, credentialed staff directory, and 12-role permission governance"
        actions={
          <>
            <button
              type="button"
              onClick={() => void loadData()}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-700 text-secondary-700 dark:text-slate-200 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
              Refresh
            </button>
            {canCreateStaff && (
              <button
                type="button"
                onClick={() => {
                  setStBranchId(selectedBranchId || branches[0]?.id || '');
                  setStUserId(users[0]?.id || '');
                  setStaffModal(true);
                }}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white cursor-pointer"
              >
                <UserPlus className="w-3.5 h-3.5" />
                Add Staff Profile
              </button>
            )}
            {canManageBranch && (
              <button
                type="button"
                onClick={() => setBranchModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                New Branch
              </button>
            )}
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard label="Hospital Branches" value={branches.length} icon={Building2} tone="teal" />
        <KpiCard label="Branch Departments" value={departments.length} icon={Layers} tone="blue" />
        <KpiCard label="Credentialed Staff" value={staff.length} icon={Users} tone="purple" />
        <KpiCard label="RBAC System Roles" value={roles.length} sublabel="Granular permission matrix" icon={Shield} tone="emerald" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'branches', label: `Branches (${branches.length}) & Departments` },
          { id: 'staff', label: `Staff Profiles (${staff.length})` },
          { id: 'rbac', label: `12-Role RBAC Matrix (${roles.length})` },
        ]}
      />

      {tab === 'branches' && (
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
          <div className="glass-card rounded-2xl p-5">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-4">Hospital Branches</h3>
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
                        ? 'border-primary-500 bg-primary-50/50 dark:bg-primary-950/30'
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

          <div className="glass-card rounded-2xl p-5">
            <div className="flex items-center justify-between mb-4">
              <div>
                <h3 className="text-sm font-black text-secondary-900 dark:text-white">Branch Departments</h3>
                <p className="text-xs text-secondary-500">
                  {branches.find((b) => b.id === selectedBranchId)?.name || 'Select a branch'}
                </p>
              </div>
              {canManageDept && selectedBranchId && (
                <button
                  type="button"
                  onClick={() => setDeptModal(true)}
                  className="inline-flex items-center gap-1 px-3 py-1.5 rounded-xl text-xs font-bold bg-primary-600 text-white cursor-pointer"
                >
                  <Plus className="w-3.5 h-3.5" /> Add Department
                </button>
              )}
            </div>
            <div className="space-y-2">
              {departments.length === 0 ? (
                <p className="text-xs text-secondary-400 py-6 text-center">No departments configured for this branch.</p>
              ) : (
                departments.map((d) => (
                  <div key={d.id} className="p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex items-center justify-between">
                    <div>
                      <p className="text-xs font-black text-secondary-900 dark:text-white">
                        <span className="font-mono text-primary-600 mr-2">{d.code}</span>
                        {d.name}
                      </p>
                      <p className="text-[11px] text-secondary-500">
                        Cost Center: {d.costCenterCode || 'Unassigned'}
                      </p>
                    </div>
                    <StatusBadge status={d.type} />
                  </div>
                ))
              )}
            </div>
          </div>
        </div>
      )}

      {tab === 'staff' && (
        <div className="glass-card rounded-2xl p-5 overflow-x-auto">
          <table className="w-full text-xs">
            <thead>
              <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                <th className="py-2">Emp Code</th>
                <th className="py-2">Designation</th>
                <th className="py-2">Specialization</th>
                <th className="py-2">Medical License</th>
                <th className="py-2 text-right">Consult / Follow-up</th>
                <th className="py-2">OPD Status</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
              {staff.length === 0 ? (
                <tr>
                  <td colSpan={6} className="py-8 text-center text-secondary-400">
                    No staff profiles registered yet.
                  </td>
                </tr>
              ) : (
                staff.map((s) => (
                  <tr key={s.id}>
                    <td className="py-2.5 font-mono font-black text-primary-600 dark:text-primary-400">{s.employeeCode}</td>
                    <td className="py-2.5 font-bold text-secondary-900 dark:text-white">{s.designation}</td>
                    <td className="py-2.5 text-secondary-600 dark:text-slate-300">{s.specialization || '—'}</td>
                    <td className="py-2.5 font-mono text-secondary-500">{s.medicalLicenseNo || '—'}</td>
                    <td className="py-2.5 text-right font-mono">
                      ${s.consultationFee.toFixed(0)} / ${s.followUpFee.toFixed(0)}
                    </td>
                    <td className="py-2.5">
                      <StatusBadge status={s.isAvailableForOpd ? 'ACTIVE' : 'DRAFT'} />
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      )}

      {tab === 'rbac' && (
        <div className="space-y-6">
          {/* Assign Branch Role Form */}
          {canManageRoles && (
            <div className="glass-card rounded-2xl p-5">
              <div className="flex items-center gap-2 mb-3">
                <KeyRound className="w-4 h-4 text-primary-600" />
                <h3 className="text-sm font-black text-secondary-900 dark:text-white">Assign Branch-Scoped Role to User</h3>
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

          {/* 12 System Roles Matrix */}
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {roles.map((role) => (
              <div key={role.id} className="glass-card rounded-2xl p-5">
                <div className="flex items-center justify-between mb-1.5">
                  <h4 className="text-sm font-black text-secondary-900 dark:text-white">{role.name}</h4>
                  <span className="text-[11px] font-bold text-primary-600 dark:text-primary-400">
                    {role.permissions.length} permissions
                  </span>
                </div>
                <p className="text-xs text-secondary-500 mb-3">{role.description}</p>
                <div className="flex flex-wrap gap-1.5 max-h-36 overflow-y-auto pr-1">
                  {role.permissions.map((perm) => (
                    <span
                      key={perm}
                      className="px-2 py-0.5 rounded-md bg-secondary-100 dark:bg-slate-800 text-[10px] font-mono font-bold text-secondary-700 dark:text-slate-300"
                    >
                      {perm}
                    </span>
                  ))}
                </div>
              </div>
            ))}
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

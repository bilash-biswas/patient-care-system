'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  Briefcase,
  CalendarClock,
  Check,
  CheckCircle2,
  Clock,
  DollarSign,
  Plus,
  RefreshCw,
  Users,
  X,
} from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';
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

interface ShiftTemplate {
  id: string;
  code: string;
  name: string;
  startTime: string;
  endTime: string;
  nightDifferentialPct: number;
}

interface RosterAssignment {
  id: string;
  staffUserId: string;
  departmentId: string;
  shiftTemplateId: string;
  shiftCode: string;
  shiftDate: string;
  status: string;
  notes?: string | null;
}

interface StaffLeave {
  id: string;
  staffUserId: string;
  leaveType: string;
  fromDate: string;
  toDate: string;
  status: string;
  reason?: string | null;
}

interface Payslip {
  id: string;
  staffUserId: string;
  employeeCode: string;
  employeeName: string;
  baseSalary: number;
  allowances: number;
  shiftDifferentialBonus: number;
  grossPay: number;
  taxDeduction: number;
  unpaidLeaveDeduction: number;
  netPay: number;
}

interface PayrollRun {
  id: string;
  runNumber: string;
  year: number;
  month: number;
  status: string;
  totalGross: number;
  totalDeductions: number;
  totalNet: number;
  glJournalEntryId?: string | null;
  payslips: Payslip[];
}

interface StaffSummary {
  id: string;
  userId: string;
  employeeCode: string;
  designation: string;
  specialization?: string | null;
}

interface DepartmentSummary {
  id: string;
  code: string;
  name: string;
}

const todayIso = () => new Date().toISOString().slice(0, 10);
const plusDaysIso = (days: number) => {
  const d = new Date();
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
};
const fmtMoney = (n: number) =>
  `$${n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function HrPayrollWorkspacePage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);
  const canManageRoster = useErpPermission('hr.roster.manage');
  const canRunPayroll = useErpPermission('hr.payroll.run');

  const [tab, setTab] = useState<'payroll' | 'roster' | 'compensation'>('payroll');
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [shifts, setShifts] = useState<ShiftTemplate[]>([]);
  const [roster, setRoster] = useState<RosterAssignment[]>([]);
  const [payrollRuns, setPayrollRuns] = useState<PayrollRun[]>([]);
  const [staff, setStaff] = useState<StaffSummary[]>([]);
  const [departments, setDepartments] = useState<DepartmentSummary[]>([]);
  const [sessionLeaves, setSessionLeaves] = useState<StaffLeave[]>([]);
  const [expandedRunId, setExpandedRunId] = useState<string | null>(null);

  const [rosterFrom, setRosterFrom] = useState(todayIso());
  const [rosterTo, setRosterTo] = useState(plusDaysIso(14));

  // Generate Payroll Modal
  const now = new Date();
  const [payrollModal, setPayrollModal] = useState(false);
  const [payYear, setPayYear] = useState(String(now.getUTCFullYear()));
  const [payMonth, setPayMonth] = useState(String(now.getUTCMonth() + 1));

  // Assign Shift Modal
  const [shiftModal, setShiftModal] = useState(false);
  const [assignStaffUserId, setAssignStaffUserId] = useState('');
  const [assignDeptId, setAssignDeptId] = useState('');
  const [assignShiftId, setAssignShiftId] = useState('');
  const [assignDate, setAssignDate] = useState(todayIso());
  const [assignNotes, setAssignNotes] = useState('');

  // Leave Modal
  const [leaveModal, setLeaveModal] = useState(false);
  const [leaveStaffUserId, setLeaveStaffUserId] = useState('');
  const [leaveType, setLeaveType] = useState('ANNUAL');
  const [leaveFrom, setLeaveFrom] = useState(plusDaysIso(3));
  const [leaveTo, setLeaveTo] = useState(plusDaysIso(5));
  const [leaveReason, setLeaveReason] = useState('');

  // Compensation Profile Form
  const [compStaffUserId, setCompStaffUserId] = useState('');
  const [compEmpCode, setCompEmpCode] = useState('EMP-1001');
  const [compEmpName, setCompEmpName] = useState('');
  const [compBaseSalary, setCompBaseSalary] = useState('6500');
  const [compHousing, setCompHousing] = useState('800');
  const [compMedical, setCompMedical] = useState('350');
  const [compTaxPct, setCompTaxPct] = useState('12');

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [shiftRes, rosterRes, payRes, staffRes] = await Promise.all([
        erpV1Api.getShiftTemplates(),
        erpV1Api.getStaffRoster(rosterFrom, rosterTo),
        erpV1Api.getPayrollRuns(),
        erpV1Api.getStaff().catch(() => ({ data: { data: [] } })),
      ]);
      setShifts((shiftRes.data?.data ?? []) as ShiftTemplate[]);
      setRoster((rosterRes.data?.data ?? []) as RosterAssignment[]);
      setPayrollRuns((payRes.data?.data ?? []) as PayrollRun[]);
      setStaff((staffRes.data?.data ?? []) as StaffSummary[]);

      if (activeBranchId) {
        const deptRes = await erpV1Api.getDepartments(activeBranchId).catch(() => ({ data: { data: [] } }));
        setDepartments((deptRes.data?.data ?? []) as DepartmentSummary[]);
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load HR & Payroll workspace.') });
    } finally {
      setLoading(false);
    }
  }, [rosterFrom, rosterTo, activeBranchId]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const staffLabel = (uid: string) => {
    const s = staff.find((x) => x.userId === uid);
    return s ? `${s.employeeCode} (${s.designation})` : uid.slice(0, 8);
  };

  const deptLabel = (id: string) => departments.find((d) => d.id === id)?.name || id.slice(0, 8);

  const handleGeneratePayroll = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      const res = await erpV1Api.generatePayrollRun(
        parseInt(payYear, 10),
        parseInt(payMonth, 10),
        activeBranchId || undefined
      );
      const created = res.data?.data as PayrollRun | undefined;
      setPayrollModal(false);
      setBanner({
        tone: 'success',
        message: `Payroll run ${created?.runNumber ?? ''} generated (${created?.payslips.length ?? 0} payslips).`,
      });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to generate payroll run.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleApprovePayroll = async (run: PayrollRun) => {
    try {
      await erpV1Api.approvePayrollRun(run.id);
      setBanner({
        tone: 'success',
        message: `Payroll ${run.runNumber} approved and DR Salaries / CR Payable & Tax posted to Finance GL.`,
      });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to approve payroll run.') });
    }
  };

  const handleAssignShift = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.assignStaffShift({
        branchId: activeBranchId || undefined,
        staffUserId: assignStaffUserId.trim(),
        departmentId: assignDeptId,
        shiftTemplateId: assignShiftId || shifts[0]?.id,
        shiftDate: assignDate,
        notes: assignNotes.trim() || undefined,
      });
      setShiftModal(false);
      setAssignNotes('');
      setBanner({ tone: 'success', message: 'Shift assigned on clinical roster (conflict-free).' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to assign shift.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleRequestLeave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      const res = await erpV1Api.requestStaffLeave({
        branchId: activeBranchId || undefined,
        staffUserId: leaveStaffUserId.trim() || undefined,
        leaveType,
        fromDate: leaveFrom,
        toDate: leaveTo,
        reason: leaveReason.trim() || undefined,
      });
      const created = res.data?.data as StaffLeave | undefined;
      if (created) setSessionLeaves((prev) => [created, ...prev]);
      setLeaveModal(false);
      setLeaveReason('');
      setBanner({ tone: 'success', message: 'Staff leave request submitted.' });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to submit leave request.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleDecideLeave = async (leave: StaffLeave, approve: boolean) => {
    try {
      const res = await erpV1Api.decideStaffLeave(leave.id, approve);
      const updated = res.data?.data as StaffLeave | undefined;
      if (updated) {
        setSessionLeaves((prev) => prev.map((x) => (x.id === updated.id ? updated : x)));
      }
      setBanner({ tone: 'success', message: `Leave request ${approve ? 'approved' : 'rejected'}.` });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to update leave decision.') });
    }
  };

  const handleSaveCompensation = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.upsertCompensationProfile({
        branchId: activeBranchId || undefined,
        staffUserId: compStaffUserId.trim(),
        employeeCode: compEmpCode.trim(),
        employeeName: compEmpName.trim(),
        baseMonthlySalary: parseFloat(compBaseSalary) || 1,
        housingAllowance: parseFloat(compHousing) || 0,
        medicalAllowance: parseFloat(compMedical) || 0,
        taxRatePct: parseFloat(compTaxPct) || 0,
      });
      setBanner({ tone: 'success', message: `Compensation profile saved for ${compEmpName}.` });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to save compensation profile.') });
    } finally {
      setSubmitting(false);
    }
  };

  const latestPayroll = payrollRuns[0];

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="HR, Shift Roster & Payroll"
        subtitle="Clinical shift templates, leave-aware roster scheduling, staff compensation profiles, and GL-integrated monthly payroll"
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
            {canManageRoster && (
              <button
                type="button"
                onClick={() => {
                  setAssignStaffUserId(staff[0]?.userId || user?.id || '');
                  setAssignDeptId(departments[0]?.id || '');
                  setAssignShiftId(shifts[0]?.id || '');
                  setShiftModal(true);
                }}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white cursor-pointer"
              >
                <CalendarClock className="w-3.5 h-3.5" />
                Assign Shift
              </button>
            )}
            {canRunPayroll && (
              <button
                type="button"
                onClick={() => setPayrollModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                Generate Payroll
              </button>
            )}
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard label="Shift Templates" value={shifts.length} sublabel="Day / Evening / Night diff" icon={Clock} tone="teal" />
        <KpiCard label="Scheduled Shifts" value={roster.length} sublabel={`${rosterFrom} to ${rosterTo}`} icon={CalendarClock} tone="blue" />
        <KpiCard label="Staff Profiles" value={staff.length} icon={Users} tone="purple" />
        <KpiCard
          label="Latest Net Payroll"
          value={latestPayroll ? fmtMoney(latestPayroll.totalNet) : '—'}
          sublabel={latestPayroll ? `${latestPayroll.runNumber} (${latestPayroll.status})` : 'No runs yet'}
          icon={DollarSign}
          tone="emerald"
        />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'payroll', label: `Payroll Runs & Payslips (${payrollRuns.length})` },
          { id: 'roster', label: `Shift Roster & Leaves (${roster.length})` },
          { id: 'compensation', label: 'Compensation Profiles' },
        ]}
      />

      {tab === 'payroll' && (
        <div className="space-y-4">
          {payrollRuns.length === 0 ? (
            <div className="glass-card rounded-2xl p-8 text-center text-xs text-secondary-400">
              No payroll runs generated yet. Add staff compensation profiles first, then generate a monthly run.
            </div>
          ) : (
            payrollRuns.map((run) => {
              const expanded = expandedRunId === run.id;
              return (
                <div key={run.id} className="glass-card rounded-2xl overflow-hidden">
                  <div className="p-5 flex flex-wrap items-center justify-between gap-4">
                    <button
                      type="button"
                      onClick={() => setExpandedRunId(expanded ? null : run.id)}
                      className="text-left cursor-pointer"
                    >
                      <div className="flex items-center gap-2.5">
                        <span className="font-mono text-sm font-black text-primary-600 dark:text-primary-400">
                          {run.runNumber}
                        </span>
                        <StatusBadge status={run.status} />
                        <span className="text-xs font-bold text-secondary-500">
                          {run.year}-{String(run.month).padStart(2, '0')} · {run.payslips.length} payslips
                        </span>
                      </div>
                      <p className="text-xs text-secondary-500 mt-1">
                        Gross <strong>{fmtMoney(run.totalGross)}</strong> · Deductions <strong>{fmtMoney(run.totalDeductions)}</strong> · Net <strong className="text-emerald-600 dark:text-emerald-400">{fmtMoney(run.totalNet)}</strong>
                        {run.glJournalEntryId && ` · GL Journal ${run.glJournalEntryId.slice(0, 8)}`}
                      </p>
                    </button>
                    {canRunPayroll && run.status === 'DRAFT' && (
                      <button
                        type="button"
                        onClick={() => void handleApprovePayroll(run)}
                        className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer"
                      >
                        <CheckCircle2 className="w-3.5 h-3.5" />
                        Approve &amp; Post to GL
                      </button>
                    )}
                  </div>
                  {expanded && (
                    <div className="px-5 pb-5 border-t border-secondary-100 dark:border-slate-800 overflow-x-auto">
                      <table className="w-full text-xs mt-3">
                        <thead>
                          <tr className="text-left text-[11px] uppercase text-secondary-500 border-b border-secondary-100 dark:border-slate-800">
                            <th className="py-2">Employee</th>
                            <th className="py-2 text-right">Base</th>
                            <th className="py-2 text-right">Allowances</th>
                            <th className="py-2 text-right">Night Diff</th>
                            <th className="py-2 text-right">Gross</th>
                            <th className="py-2 text-right">Tax / Unpaid</th>
                            <th className="py-2 text-right">Net Pay</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/50">
                          {run.payslips.map((ps) => (
                            <tr key={ps.id}>
                              <td className="py-2 font-bold">
                                <span className="font-mono text-primary-600 mr-2">{ps.employeeCode}</span>
                                {ps.employeeName}
                              </td>
                              <td className="py-2 text-right font-mono">{fmtMoney(ps.baseSalary)}</td>
                              <td className="py-2 text-right font-mono">{fmtMoney(ps.allowances)}</td>
                              <td className="py-2 text-right font-mono text-blue-600">{fmtMoney(ps.shiftDifferentialBonus)}</td>
                              <td className="py-2 text-right font-mono font-bold">{fmtMoney(ps.grossPay)}</td>
                              <td className="py-2 text-right font-mono text-amber-600">
                                {fmtMoney(ps.taxDeduction + ps.unpaidLeaveDeduction)}
                              </td>
                              <td className="py-2 text-right font-mono font-black text-emerald-600 dark:text-emerald-400">
                                {fmtMoney(ps.netPay)}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>
              );
            })
          )}
        </div>
      )}

      {tab === 'roster' && (
        <div className="space-y-5">
          {/* Shift Templates Strip */}
          <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
            {shifts.map((s) => (
              <div key={s.id} className="glass-card rounded-xl p-4 flex items-center justify-between">
                <div>
                  <p className="text-xs font-black text-secondary-900 dark:text-white">
                    <span className="font-mono text-primary-600 mr-1.5">{s.code}</span>
                    {s.name}
                  </p>
                  <p className="text-[11px] text-secondary-500 font-mono">
                    {s.startTime} — {s.endTime}
                  </p>
                </div>
                <span className="px-2 py-0.5 rounded-lg bg-blue-50 dark:bg-blue-950/40 text-blue-700 dark:text-blue-300 text-[11px] font-bold">
                  +{s.nightDifferentialPct}% Diff
                </span>
              </div>
            ))}
          </div>

          <div className="glass-card rounded-2xl p-5">
            <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
              <div className="flex items-center gap-2">
                <input type="date" value={rosterFrom} onChange={(e) => setRosterFrom(e.target.value)} className="input-field py-1.5 text-xs" />
                <span className="text-xs text-secondary-400">to</span>
                <input type="date" value={rosterTo} onChange={(e) => setRosterTo(e.target.value)} className="input-field py-1.5 text-xs" />
              </div>
              <button
                type="button"
                onClick={() => {
                  setLeaveStaffUserId(staff[0]?.userId || user?.id || '');
                  setLeaveModal(true);
                }}
                className="px-3.5 py-2 rounded-xl text-xs font-bold bg-amber-600 text-white cursor-pointer"
              >
                Request Staff Leave
              </button>
            </div>

            <div className="overflow-x-auto">
              <table className="w-full text-xs">
                <thead>
                  <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                    <th className="py-2">Date</th>
                    <th className="py-2">Staff</th>
                    <th className="py-2">Department</th>
                    <th className="py-2">Shift</th>
                    <th className="py-2">Status</th>
                    <th className="py-2">Notes</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
                  {roster.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="py-8 text-center text-secondary-400">
                        No roster assignments in selected date window.
                      </td>
                    </tr>
                  ) : (
                    roster.map((r) => (
                      <tr key={r.id}>
                        <td className="py-2.5 font-mono font-bold">{r.shiftDate}</td>
                        <td className="py-2.5 font-bold">{staffLabel(r.staffUserId)}</td>
                        <td className="py-2.5">{deptLabel(r.departmentId)}</td>
                        <td className="py-2.5"><StatusBadge status={r.shiftCode} /></td>
                        <td className="py-2.5"><StatusBadge status={r.status} /></td>
                        <td className="py-2.5 text-secondary-500">{r.notes || '—'}</td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {sessionLeaves.length > 0 && (
            <div className="glass-card rounded-2xl p-5">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-3">Recent Leave Requests</h3>
              <div className="space-y-2">
                {sessionLeaves.map((lv) => (
                  <div key={lv.id} className="p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3">
                    <div className="text-xs">
                      <p className="font-bold text-secondary-900 dark:text-white">
                        {staffLabel(lv.staffUserId)} · {lv.leaveType} ({lv.fromDate} → {lv.toDate})
                      </p>
                      <p className="text-secondary-500">{lv.reason || 'Standard leave request'}</p>
                    </div>
                    <div className="flex items-center gap-2">
                      <StatusBadge status={lv.status} />
                      {canManageRoster && lv.status === 'PENDING' && (
                        <>
                          <button
                            type="button"
                            onClick={() => void handleDecideLeave(lv, true)}
                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-bold bg-emerald-600 text-white cursor-pointer"
                          >
                            <Check className="w-3 h-3" /> Approve
                          </button>
                          <button
                            type="button"
                            onClick={() => void handleDecideLeave(lv, false)}
                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-bold bg-red-600 text-white cursor-pointer"
                          >
                            <X className="w-3 h-3" /> Reject
                          </button>
                        </>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}
        </div>
      )}

      {tab === 'compensation' && (
        <div className="glass-card rounded-2xl p-6 max-w-2xl">
          <div className="flex items-center gap-2 mb-4">
            <Briefcase className="w-4 h-4 text-primary-600" />
            <h3 className="text-sm font-black text-secondary-900 dark:text-white">Upsert Staff Compensation Profile</h3>
          </div>
          <form onSubmit={handleSaveCompensation} className="space-y-4">
            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              <div>
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Staff Member</label>
                {staff.length > 0 ? (
                  <select
                    value={compStaffUserId}
                    onChange={(e) => {
                      const uid = e.target.value;
                      setCompStaffUserId(uid);
                      const found = staff.find((s) => s.userId === uid);
                      if (found) {
                        setCompEmpCode(found.employeeCode);
                        if (!compEmpName) setCompEmpName(`${found.designation} (${found.employeeCode})`);
                      }
                    }}
                    className="input-field w-full py-2 text-xs"
                    required
                  >
                    <option value="">Select staff profile...</option>
                    {staff.map((s) => (
                      <option key={s.id} value={s.userId}>
                        {s.employeeCode} — {s.designation}
                      </option>
                    ))}
                  </select>
                ) : (
                  <input
                    value={compStaffUserId}
                    onChange={(e) => setCompStaffUserId(e.target.value)}
                    placeholder="Staff User GUID..."
                    className="input-field w-full py-2 text-xs font-mono"
                    required
                  />
                )}
              </div>
              <div>
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Employee Code</label>
                <input value={compEmpCode} onChange={(e) => setCompEmpCode(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
              </div>
            </div>

            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Employee Full Name</label>
              <input value={compEmpName} onChange={(e) => setCompEmpName(e.target.value)} placeholder="Dr. Sarah Chen" className="input-field w-full py-2 text-xs" required />
            </div>

            <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
              <div>
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Base Salary ($)</label>
                <input type="number" min="1" value={compBaseSalary} onChange={(e) => setCompBaseSalary(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
              </div>
              <div>
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Housing ($)</label>
                <input type="number" min="0" value={compHousing} onChange={(e) => setCompHousing(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
              </div>
              <div>
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Medical ($)</label>
                <input type="number" min="0" value={compMedical} onChange={(e) => setCompMedical(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
              </div>
              <div>
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Tax Rate %</label>
                <input type="number" min="0" max="60" value={compTaxPct} onChange={(e) => setCompTaxPct(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
              </div>
            </div>

            <button
              type="submit"
              disabled={submitting || !canRunPayroll}
              className="px-5 py-2.5 rounded-xl text-xs font-black bg-primary-600 hover:bg-primary-700 text-white disabled:opacity-50 cursor-pointer"
            >
              Save Compensation Profile
            </button>
          </form>
        </div>
      )}

      {/* Generate Payroll Modal */}
      <ErpModal open={payrollModal} title="Generate Monthly Payroll Run" onClose={() => setPayrollModal(false)}>
        <form onSubmit={handleGeneratePayroll} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Year</label>
              <input type="number" min="2000" max="2100" value={payYear} onChange={(e) => setPayYear(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Month</label>
              <input type="number" min="1" max="12" value={payMonth} onChange={(e) => setPayMonth(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <p className="text-xs text-secondary-500">
            Calculates base salary, allowances, night shift differentials from the roster, tax withholdings, and unpaid leave deductions for all active staff in this branch.
          </p>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Generate Draft Payroll Run
          </button>
        </form>
      </ErpModal>

      {/* Assign Shift Modal */}
      <ErpModal open={shiftModal} title="Assign Clinical Roster Shift" onClose={() => setShiftModal(false)}>
        <form onSubmit={handleAssignShift} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Staff User</label>
            {staff.length > 0 ? (
              <select value={assignStaffUserId} onChange={(e) => setAssignStaffUserId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                {staff.map((s) => (
                  <option key={s.id} value={s.userId}>{s.employeeCode} — {s.designation}</option>
                ))}
              </select>
            ) : (
              <input value={assignStaffUserId} onChange={(e) => setAssignStaffUserId(e.target.value)} placeholder="Staff User GUID..." className="input-field w-full py-2 text-xs font-mono" required />
            )}
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Department</label>
              <select value={assignDeptId} onChange={(e) => setAssignDeptId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                <option value="">Select department...</option>
                {departments.map((d) => (
                  <option key={d.id} value={d.id}>{d.name} ({d.code})</option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Shift Template</label>
              <select value={assignShiftId} onChange={(e) => setAssignShiftId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                {shifts.map((s) => (
                  <option key={s.id} value={s.id}>{s.code} ({s.startTime} - {s.endTime})</option>
                ))}
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Shift Date</label>
            <input type="date" value={assignDate} onChange={(e) => setAssignDate(e.target.value)} className="input-field w-full py-2 text-xs" required />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Notes</label>
            <input value={assignNotes} onChange={(e) => setAssignNotes(e.target.value)} placeholder="Optional shift handoff notes" className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Assign Shift
          </button>
        </form>
      </ErpModal>

      {/* Request Leave Modal */}
      <ErpModal open={leaveModal} title="Request Staff Leave" onClose={() => setLeaveModal(false)}>
        <form onSubmit={handleRequestLeave} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Staff User (leave blank for self)</label>
            <input value={leaveStaffUserId} onChange={(e) => setLeaveStaffUserId(e.target.value)} placeholder="Optional Staff User GUID" className="input-field w-full py-2 text-xs font-mono" />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Leave Type</label>
            <select value={leaveType} onChange={(e) => setLeaveType(e.target.value)} className="input-field w-full py-2 text-xs">
              <option value="ANNUAL">ANNUAL</option>
              <option value="SICK">SICK</option>
              <option value="EMERGENCY">EMERGENCY</option>
              <option value="UNPAID">UNPAID</option>
            </select>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">From Date</label>
              <input type="date" value={leaveFrom} onChange={(e) => setLeaveFrom(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">To Date</label>
              <input type="date" value={leaveTo} onChange={(e) => setLeaveTo(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Reason</label>
            <input value={leaveReason} onChange={(e) => setLeaveReason(e.target.value)} className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-amber-600 text-white cursor-pointer disabled:opacity-50">
            Submit Leave Request
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

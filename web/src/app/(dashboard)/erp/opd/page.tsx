'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  CalendarPlus,
  CheckCircle2,
  Clock,
  Megaphone,
  RefreshCw,
  Ticket,
  Users,
} from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { signalRService } from '@/core/services/SignalRService';
import { useAppSelector } from '@/presentation/store/hooks';
import {
  ErpModal,
  ErpPageHeader,
  InlineBanner,
  KpiCard,
  PatientMpiPicker,
  PickedPatient,
  StatusBadge,
  TabBar,
  extractApiError,
} from '@/presentation/components/erp/ErpPrimitives';

interface DepartmentItem {
  id: string;
  code: string;
  name: string;
}

interface StaffItem {
  id: string;
  userId: string;
  employeeCode: string;
  designation: string;
  specialization?: string | null;
}

interface OpdQueueToken {
  id: string;
  branchId: string;
  departmentId: string;
  patientId: string;
  appointmentId?: string | null;
  tokenNumber: string;
  priority: number;
  status: string;
  roomLabel?: string | null;
  issuedAtUtc: string;
  calledAtUtc?: string | null;
}

interface OpdAppointment {
  id: string;
  patientId: string;
  doctorStaffId: string;
  departmentId: string;
  appointmentDate: string;
  startTime: string;
  endTime: string;
  visitType: string;
  status: string;
  chiefComplaint?: string | null;
  invoiceId?: string | null;
}

interface DoctorScheduleItem {
  id: string;
  dayOfWeek: number;
  startTime: string;
  endTime: string;
  slotDurationMinutes: number;
  maxWalkInsPerSession: number;
}

interface AvailableSlotItem {
  date: string;
  startTime: string;
  endTime: string;
  isAvailable: boolean;
  unavailableReason?: string | null;
}

const DAY_NAMES = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

export default function OpdWorkspacePage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { token } = useAppSelector((s) => s.auth);

  const [activeTab, setActiveTab] = useState<'queue' | 'appointments' | 'schedules'>('queue');
  const [departments, setDepartments] = useState<DepartmentItem[]>([]);
  const [staff, setStaff] = useState<StaffItem[]>([]);
  const [selectedDeptId, setSelectedDeptId] = useState<string>('');
  const [queue, setQueue] = useState<OpdQueueToken[]>([]);
  const [appointments, setAppointments] = useState<OpdAppointment[]>([]);
  const [loading, setLoading] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Modals
  const [checkInOpen, setCheckInOpen] = useState(false);
  const [bookOpen, setBookOpen] = useState(false);
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [checkInPriority, setCheckInPriority] = useState(3);
  const [roomInput, setRoomInput] = useState('Room 101');

  // Booking form
  const [bookDoctorId, setBookDoctorId] = useState('');
  const [bookDate, setBookDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [bookStart, setBookStart] = useState('09:00:00');
  const [bookEnd, setBookEnd] = useState('09:30:00');
  const [bookVisitType, setBookVisitType] = useState('NEW');
  const [bookComplaint, setBookComplaint] = useState('');
  const [requirePrepayment, setRequirePrepayment] = useState(false);

  // Schedule, Leave & Available Slots state
  const [schedDoctorId, setSchedDoctorId] = useState('');
  const [schedDay, setSchedDay] = useState(1);
  const [schedStart, setSchedStart] = useState('09:00:00');
  const [schedEnd, setSchedEnd] = useState('13:00:00');
  const [schedDuration, setSchedDuration] = useState(20);
  const [doctorSchedules, setDoctorSchedules] = useState<DoctorScheduleItem[]>([]);
  const [slotCheckDate, setSlotCheckDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [availableSlots, setAvailableSlots] = useState<AvailableSlotItem[]>([]);
  const [leaveFrom, setLeaveFrom] = useState(() => new Date().toISOString().slice(0, 10));
  const [leaveTo, setLeaveTo] = useState(() => new Date().toISOString().slice(0, 10));
  const [leaveReason, setLeaveReason] = useState('Medical conference');

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [queueRes, apptRes, staffRes] = await Promise.all([
        erpV1Api.getOpdQueueBoard({ departmentId: selectedDeptId || undefined }),
        erpV1Api.getOpdAppointments({ pageSize: 50 }),
        erpV1Api.getStaff({ opdOnly: true }).catch(() => ({ data: { data: [] } })),
      ]);

      setQueue((queueRes.data?.data ?? []) as OpdQueueToken[]);
      setAppointments((apptRes.data?.data?.items ?? []) as OpdAppointment[]);
      const staffList = (staffRes.data?.data ?? []) as StaffItem[];
      setStaff(staffList);
      if (staffList.length > 0) {
        setBookDoctorId((prev) => prev || staffList[0].id);
        setSchedDoctorId((prev) => prev || staffList[0].id);
      }

      if (activeBranchId) {
        const deptRes = await erpV1Api.getDepartments(activeBranchId);
        const deptList = (deptRes.data?.data ?? []) as DepartmentItem[];
        setDepartments(deptList);
        if (deptList.length > 0) {
          setSelectedDeptId((prev) => prev || deptList[0].id);
        }
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed loading OPD data.') });
    } finally {
      setLoading(false);
    }
  }, [activeBranchId, selectedDeptId]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  // Subscribe to real-time SignalR /hubs/queue updates for active branch & department
  useEffect(() => {
    if (!token || !activeBranchId || !selectedDeptId) return;
    let active = true;
    signalRService
      .subscribeOpdQueueBoard(
        token,
        activeBranchId,
        selectedDeptId,
        () => {
          if (active) void loadData();
        },
        (payload) => {
          if (active) {
            const num = typeof payload.tokenNumber === 'string' ? payload.tokenNumber : '';
            const room = typeof payload.roomLabel === 'string' ? payload.roomLabel : 'Consultation Room';
            setBanner({ tone: 'success', message: `Now Calling Token ${num} -> ${room}` });
            void loadData();
          }
        }
      )
      .catch(() => {
        // Real-time fallback to manual refresh if hub unavailable
      });

    return () => {
      active = false;
    };
  }, [token, activeBranchId, selectedDeptId, loadData]);

  const handleCheckIn = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient || !selectedDeptId) {
      setBanner({ tone: 'warning', message: 'Select a patient and department first.' });
      return;
    }
    try {
      const res = await erpV1Api.checkInOpdQueue({
        branchId: activeBranchId || undefined,
        departmentId: selectedDeptId,
        doctorStaffId: bookDoctorId || undefined,
        patientId: pickedPatient.id,
        priority: checkInPriority,
      });
      const tok = res.data?.data?.tokenNumber as string;
      setBanner({ tone: 'success', message: `Checked in ${pickedPatient.firstName} — Issued Token ${tok}` });
      setCheckInOpen(false);
      setPickedPatient(null);
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleBookAppointment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient || !selectedDeptId) {
      setBanner({ tone: 'warning', message: 'Please select a patient and department.' });
      return;
    }
    try {
      await erpV1Api.bookOpdAppointment({
        branchId: activeBranchId || undefined,
        patientId: pickedPatient.id,
        doctorStaffId: bookDoctorId || crypto.randomUUID(),
        departmentId: selectedDeptId,
        appointmentDate: bookDate,
        startTime: bookStart,
        endTime: bookEnd,
        visitType: bookVisitType,
        chiefComplaint: bookComplaint,
        requirePrepayment,
      });
      setBanner({ tone: 'success', message: 'OPD appointment booked and consultation fee posted to Billing.' });
      setBookOpen(false);
      setPickedPatient(null);
      setBookComplaint('');
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleCallToken = async (tokenId: string) => {
    try {
      await erpV1Api.callOpdQueueToken(tokenId, roomInput);
      setBanner({ tone: 'success', message: `Token called to ${roomInput}.` });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleUpdateTokenStatus = async (tokenId: string, status: string) => {
    try {
      await erpV1Api.updateOpdQueueTokenStatus(tokenId, status);
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const loadDoctorSchedule = useCallback(async (doctorId: string) => {
    if (!doctorId) {
      setDoctorSchedules([]);
      return;
    }
    try {
      const res = await erpV1Api.getDoctorSchedule(doctorId);
      setDoctorSchedules((res.data?.data ?? []) as DoctorScheduleItem[]);
    } catch {
      setDoctorSchedules([]);
    }
  }, []);

  useEffect(() => {
    if (!schedDoctorId) return;
    const timer = setTimeout(() => {
      void loadDoctorSchedule(schedDoctorId);
    }, 0);
    return () => clearTimeout(timer);
  }, [schedDoctorId, loadDoctorSchedule]);

  const handleLoadSlots = async (doctorId: string, date: string) => {
    if (!doctorId || !date) return;
    try {
      const res = await erpV1Api.getDoctorAvailableSlots(doctorId, date);
      setAvailableSlots((res.data?.data ?? []) as AvailableSlotItem[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load available slots.') });
    }
  };

  const handleAddDoctorLeave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!schedDoctorId) {
      setBanner({ tone: 'warning', message: 'Select a doctor profile first.' });
      return;
    }
    try {
      await erpV1Api.addDoctorLeave(schedDoctorId, {
        branchId: activeBranchId || undefined,
        fromDate: leaveFrom,
        toDate: leaveTo,
        reason: leaveReason.trim() || undefined,
      });
      setBanner({ tone: 'success', message: `Recorded doctor leave (${leaveFrom} to ${leaveTo}). Slots automatically blocked.` });
      await handleLoadSlots(schedDoctorId, slotCheckDate);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!schedDoctorId || !selectedDeptId) {
      setBanner({ tone: 'warning', message: 'Select a doctor profile and department.' });
      return;
    }
    try {
      await erpV1Api.upsertDoctorSchedule(schedDoctorId, {
        branchId: activeBranchId || undefined,
        departmentId: selectedDeptId,
        dayOfWeek: schedDay,
        startTime: schedStart,
        endTime: schedEnd,
        slotDurationMinutes: schedDuration,
        isActive: true,
      });
      setBanner({ tone: 'success', message: 'Doctor OPD schedule saved.' });
      await loadDoctorSchedule(schedDoctorId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const waitingCount = queue.filter((q) => q.status === 'WAITING' || q.status === 'TRIAGED').length;
  const activeCount = queue.filter((q) => q.status === 'CALLED' || q.status === 'IN_ROOM').length;
  const completedCount = queue.filter((q) => q.status === 'COMPLETED').length;

  return (
    <div>
      <ErpPageHeader
        title="OPD & Live Queue Board"
        subtitle="Outpatient scheduling, SignalR real-time token calling, and auto-billed consultations"
        actions={
          <>
            <select
              value={selectedDeptId}
              onChange={(e) => setSelectedDeptId(e.target.value)}
              className="input-field py-2 text-xs font-bold"
            >
              <option value="">All Departments</option>
              {departments.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.code} — {d.name}
                </option>
              ))}
            </select>
            <button
              type="button"
              onClick={() => setCheckInOpen(true)}
              className="px-4 py-2 rounded-xl bg-primary-600 hover:bg-primary-700 text-white text-xs font-extrabold inline-flex items-center gap-2 cursor-pointer shadow-sm"
            >
              <Ticket className="w-4 h-4" />
              Check-In Token
            </button>
            <button
              type="button"
              onClick={() => setBookOpen(true)}
              className="px-4 py-2 rounded-xl bg-secondary-900 dark:bg-white text-white dark:text-slate-900 text-xs font-extrabold inline-flex items-center gap-2 cursor-pointer"
            >
              <CalendarPlus className="w-4 h-4" />
              Book Appointment
            </button>
            <button
              type="button"
              onClick={() => void loadData()}
              className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 text-secondary-600 dark:text-slate-300 cursor-pointer"
            >
              <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin' : ''}`} />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4 mb-6">
        <KpiCard label="Waiting Queue" value={waitingCount} sublabel="Ready for triage/call" icon={Clock} tone="amber" />
        <KpiCard label="Called / In Room" value={activeCount} sublabel="Active consultations" icon={Megaphone} tone="blue" />
        <KpiCard label="Completed Today" value={completedCount} sublabel="Tokens served" icon={CheckCircle2} tone="emerald" />
        <KpiCard label="OPD Appointments" value={appointments.length} sublabel="Branch schedule" icon={Users} tone="teal" />
      </div>

      <TabBar
        active={activeTab}
        onChange={setActiveTab}
        tabs={[
          { id: 'queue', label: 'Live Queue Board', badge: waitingCount },
          { id: 'appointments', label: 'OPD Appointments' },
          { id: 'schedules', label: 'Doctor Schedules' },
        ]}
      />

      {activeTab === 'queue' && (
        <div className="space-y-4">
          <div className="flex items-center gap-3 glass-card rounded-2xl p-4">
            <span className="text-xs font-bold text-secondary-500">Default Call Room:</span>
            <input
              value={roomInput}
              onChange={(e) => setRoomInput(e.target.value)}
              className="input-field py-1.5 text-xs w-44"
              placeholder="Room 101"
            />
          </div>

          {queue.length === 0 ? (
            <div className="glass-card rounded-2xl p-12 text-center text-sm text-secondary-500">
              No queue tokens issued today. Click <strong>Check-In Token</strong> to issue the first OPD token.
            </div>
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-4">
              {queue.map((item) => (
                <div key={item.id} className="glass-card rounded-2xl p-5 flex flex-col justify-between gap-4">
                  <div className="flex items-start justify-between">
                    <div>
                      <span className="text-2xl font-black text-primary-600 dark:text-primary-400">
                        {item.tokenNumber}
                      </span>
                      <p className="text-xs text-secondary-500 mt-0.5">
                        Priority P{item.priority} {item.roomLabel ? `· ${item.roomLabel}` : ''}
                      </p>
                    </div>
                    <StatusBadge status={item.status} />
                  </div>
                  <div className="text-xs text-secondary-500 font-mono">
                    Patient: {item.patientId.slice(0, 8)}...
                  </div>
                  <div className="flex items-center gap-2 flex-wrap pt-2 border-t border-secondary-100 dark:border-slate-800">
                    {item.status !== 'COMPLETED' && (
                      <>
                        <button
                          type="button"
                          onClick={() => void handleCallToken(item.id)}
                          className="px-3 py-1.5 rounded-lg bg-primary-600 text-white text-xs font-bold cursor-pointer hover:bg-primary-700"
                        >
                          Call Now
                        </button>
                        <button
                          type="button"
                          onClick={() => void handleUpdateTokenStatus(item.id, 'TRIAGED')}
                          className="px-2.5 py-1.5 rounded-lg bg-amber-50 dark:bg-amber-950/40 text-amber-700 dark:text-amber-300 text-xs font-bold cursor-pointer"
                        >
                          Triaged
                        </button>
                        <button
                          type="button"
                          onClick={() => void handleUpdateTokenStatus(item.id, 'COMPLETED')}
                          className="px-2.5 py-1.5 rounded-lg bg-emerald-50 dark:bg-emerald-950/40 text-emerald-700 dark:text-emerald-300 text-xs font-bold cursor-pointer"
                        >
                          Complete
                        </button>
                      </>
                    )}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {activeTab === 'appointments' && (
        <div className="glass-card rounded-2xl overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase tracking-wider font-extrabold">
              <tr>
                <th className="px-4 py-3">Date & Slot</th>
                <th className="px-4 py-3">Visit Type</th>
                <th className="px-4 py-3">Chief Complaint</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
              {appointments.map((a) => (
                <tr key={a.id} className="hover:bg-secondary-50/40 dark:hover:bg-slate-900/30">
                  <td className="px-4 py-3 font-bold text-secondary-900 dark:text-white">
                    {a.appointmentDate} · {a.startTime.slice(0, 5)}–{a.endTime.slice(0, 5)}
                  </td>
                  <td className="px-4 py-3">{a.visitType}</td>
                  <td className="px-4 py-3 text-secondary-500">{a.chiefComplaint || '—'}</td>
                  <td className="px-4 py-3">
                    <StatusBadge status={a.status} />
                  </td>
                  <td className="px-4 py-3 text-right space-x-2">
                    {a.status === 'SCHEDULED' && (
                      <button
                        type="button"
                        onClick={async () => {
                          try {
                            await erpV1Api.checkInOpdQueue({
                              departmentId: a.departmentId,
                              doctorStaffId: a.doctorStaffId,
                              patientId: a.patientId,
                              appointmentId: a.id,
                              priority: 3,
                            });
                            setBanner({ tone: 'success', message: 'Patient checked in and token issued.' });
                            await loadData();
                          } catch (err) {
                            setBanner({ tone: 'error', message: extractApiError(err) });
                          }
                        }}
                        className="px-2.5 py-1 rounded-lg bg-primary-600 text-white font-bold cursor-pointer"
                      >
                        Check In
                      </button>
                    )}
                    {a.status === 'PENDING_PAYMENT' && (
                      <button
                        type="button"
                        onClick={async () => {
                          try {
                            await erpV1Api.transitionOpdAppointmentStatus(a.id, 'SCHEDULED');
                            await loadData();
                          } catch (err) {
                            setBanner({ tone: 'error', message: extractApiError(err) });
                          }
                        }}
                        className="px-2.5 py-1 rounded-lg bg-emerald-600 text-white font-bold cursor-pointer"
                      >
                        Confirm
                      </button>
                    )}
                  </td>
                </tr>
              ))}
              {appointments.length === 0 && (
                <tr>
                  <td colSpan={5} className="px-4 py-10 text-center text-secondary-400">
                    No OPD appointments booked yet.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {activeTab === 'schedules' && (
        <div className="grid grid-cols-1 xl:grid-cols-2 gap-6">
          <div className="space-y-5">
            <form onSubmit={handleSaveSchedule} className="glass-card rounded-2xl p-6 space-y-4">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white">Configure Doctor OPD Roster Slot</h3>
              <div>
                <label className="block text-xs font-bold mb-1">Doctor Staff Profile</label>
                <select value={schedDoctorId} onChange={(e) => setSchedDoctorId(e.target.value)} className="input-field w-full py-2 text-xs">
                  <option value="">Select Doctor</option>
                  {staff.map((s) => (
                    <option key={s.id} value={s.id}>
                      {s.employeeCode} — {s.designation} {s.specialization ? `(${s.specialization})` : ''}
                    </option>
                  ))}
                </select>
              </div>
              <div className="grid grid-cols-3 gap-3">
                <div>
                  <label className="block text-xs font-bold mb-1">Day of Week</label>
                  <select value={schedDay} onChange={(e) => setSchedDay(Number(e.target.value))} className="input-field w-full py-2 text-xs">
                    {DAY_NAMES.map((d, i) => (
                      <option key={d} value={i}>{i} — {d}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="block text-xs font-bold mb-1">Start (HH:mm:ss)</label>
                  <input value={schedStart} onChange={(e) => setSchedStart(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
                </div>
                <div>
                  <label className="block text-xs font-bold mb-1">End (HH:mm:ss)</label>
                  <input value={schedEnd} onChange={(e) => setSchedEnd(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
                </div>
              </div>
              <div>
                <label className="block text-xs font-bold mb-1">Slot Duration (Minutes)</label>
                <input type="number" min={5} max={120} value={schedDuration} onChange={(e) => setSchedDuration(Number(e.target.value))} className="input-field w-40 py-2 text-xs" />
              </div>
              <button type="submit" className="px-5 py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
                Save OPD Schedule
              </button>
            </form>

            <form onSubmit={handleAddDoctorLeave} className="glass-card rounded-2xl p-6 space-y-4">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white">Record Doctor Leave / Blackout</h3>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-bold mb-1">From Date</label>
                  <input type="date" value={leaveFrom} onChange={(e) => setLeaveFrom(e.target.value)} className="input-field w-full py-2 text-xs" required />
                </div>
                <div>
                  <label className="block text-xs font-bold mb-1">To Date</label>
                  <input type="date" value={leaveTo} onChange={(e) => setLeaveTo(e.target.value)} className="input-field w-full py-2 text-xs" required />
                </div>
              </div>
              <div>
                <label className="block text-xs font-bold mb-1">Reason</label>
                <input value={leaveReason} onChange={(e) => setLeaveReason(e.target.value)} className="input-field w-full py-2 text-xs" />
              </div>
              <button type="submit" className="px-5 py-2.5 rounded-xl bg-amber-600 text-white text-xs font-extrabold cursor-pointer">
                Block Leave Dates
              </button>
            </form>
          </div>

          <div className="space-y-5">
            <div className="glass-card rounded-2xl p-6">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-3">
                Active Weekly Sessions ({doctorSchedules.length})
              </h3>
              {doctorSchedules.length === 0 ? (
                <p className="text-xs text-secondary-400">No weekly OPD sessions configured for selected doctor.</p>
              ) : (
                <div className="space-y-2">
                  {doctorSchedules.map((sc) => (
                    <div key={sc.id} className="p-3 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex items-center justify-between text-xs">
                      <span className="font-black text-primary-600">{DAY_NAMES[sc.dayOfWeek] ?? `Day ${sc.dayOfWeek}`}</span>
                      <span className="font-mono font-bold">{sc.startTime.slice(0, 5)} – {sc.endTime.slice(0, 5)}</span>
                      <span className="text-secondary-500">{sc.slotDurationMinutes}m slots · max {sc.maxWalkInsPerSession} walk-ins</span>
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div className="glass-card rounded-2xl p-6 space-y-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 className="text-sm font-black text-secondary-900 dark:text-white">Available Booking Slots</h3>
                <div className="flex items-center gap-2">
                  <input type="date" value={slotCheckDate} onChange={(e) => setSlotCheckDate(e.target.value)} className="input-field py-1.5 text-xs" />
                  <button
                    type="button"
                    onClick={() => void handleLoadSlots(schedDoctorId, slotCheckDate)}
                    className="px-3 py-1.5 rounded-lg bg-primary-600 text-white text-xs font-bold cursor-pointer"
                  >
                    Check Slots
                  </button>
                </div>
              </div>
              {availableSlots.length === 0 ? (
                <p className="text-xs text-secondary-400">Click &ldquo;Check Slots&rdquo; to compute conflict-free appointment slots for this date.</p>
              ) : (
                <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                  {availableSlots.map((sl) => (
                    <button
                      key={`${sl.startTime}-${sl.endTime}`}
                      type="button"
                      disabled={!sl.isAvailable}
                      onClick={() => {
                        setBookDoctorId(schedDoctorId);
                        setBookDate(sl.date);
                        setBookStart(sl.startTime);
                        setBookEnd(sl.endTime);
                        setBookOpen(true);
                      }}
                      className={`p-2 rounded-xl text-xs font-mono font-bold border transition-all ${
                        sl.isAvailable
                          ? 'border-emerald-300 dark:border-emerald-800 bg-emerald-50/50 dark:bg-emerald-950/30 text-emerald-800 dark:text-emerald-300 hover:bg-emerald-100 cursor-pointer'
                          : 'border-secondary-200 dark:border-slate-800 bg-secondary-50 dark:bg-slate-900 text-secondary-400 line-through cursor-not-allowed'
                      }`}
                      title={sl.unavailableReason || 'Click to book this slot'}
                    >
                      {sl.startTime.slice(0, 5)}–{sl.endTime.slice(0, 5)}
                    </button>
                  ))}
                </div>
              )}
            </div>
          </div>
        </div>
      )}

      <ErpModal open={checkInOpen} title="OPD Queue Check-In" onClose={() => setCheckInOpen(false)}>
        <form onSubmit={handleCheckIn} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (Global MPI)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Priority</label>
            <select value={checkInPriority} onChange={(e) => setCheckInPriority(Number(e.target.value))} className="input-field w-full py-2 text-xs">
              <option value={1}>P1 — Emergency / Critical</option>
              <option value={2}>P2 — Senior / Urgent</option>
              <option value={3}>P3 — Normal Walk-In</option>
            </select>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Issue Queue Token
          </button>
        </form>
      </ErpModal>

      <ErpModal open={bookOpen} title="Book OPD Appointment" onClose={() => setBookOpen(false)}>
        <form onSubmit={handleBookAppointment} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (Global MPI)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Date</label>
              <input type="date" value={bookDate} onChange={(e) => setBookDate(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Visit Type</label>
              <select value={bookVisitType} onChange={(e) => setBookVisitType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="NEW">NEW</option>
                <option value="FOLLOW_UP">FOLLOW_UP</option>
                <option value="WALK_IN">WALK_IN</option>
                <option value="TELEHEALTH">TELEHEALTH</option>
              </select>
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Start Time</label>
              <input value={bookStart} onChange={(e) => setBookStart(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">End Time</label>
              <input value={bookEnd} onChange={(e) => setBookEnd(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Chief Complaint</label>
            <input value={bookComplaint} onChange={(e) => setBookComplaint(e.target.value)} className="input-field w-full py-2 text-xs" placeholder="e.g., Fever and sore throat x2d" />
          </div>
          <label className="flex items-center gap-2 text-xs font-bold">
            <input type="checkbox" checked={requirePrepayment} onChange={(e) => setRequirePrepayment(e.target.checked)} />
            Require prepayment before confirming (auto-confirms when Billing invoice is paid)
          </label>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Confirm Booking & Post Consultation Charge
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

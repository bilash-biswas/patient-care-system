'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { Activity, AlertOctagon, Ambulance, BedDouble, RefreshCw, UserCheck } from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';
import {
  ErpModal,
  ErpPageHeader,
  InlineBanner,
  KpiCard,
  PatientMpiPicker,
  PickedPatient,
  StatusBadge,
  extractApiError,
} from '@/presentation/components/erp/ErpPrimitives';

interface ErVisit {
  id: string;
  visitNumber: string;
  patientId?: string | null;
  temporaryAlias?: string | null;
  isUnknownPatient: boolean;
  arrivalMode: string;
  chiefComplaint: string;
  esiTriageLevel?: number | null;
  assignedBay?: string | null;
  status: string;
  waitMinutes: number;
}

interface ErBoard {
  totalActive: number;
  esi1Count: number;
  esi2Count: number;
  esi3Count: number;
  untriagedCount: number;
  visits: ErVisit[];
}

interface AvailableBed {
  id: string;
  wardName: string;
  bedNumber: string;
}

export default function EmergencyErPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);

  const [board, setBoard] = useState<ErBoard | null>(null);
  const [availableBeds, setAvailableBeds] = useState<AvailableBed[]>([]);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Rapid Arrival Modal
  const [arrivalOpen, setArrivalOpen] = useState(false);
  const [isUnknown, setIsUnknown] = useState(false);
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [alias, setAlias] = useState('JOHN-DOE-TRAUMA');
  const [arrivalMode, setArrivalMode] = useState('AMBULANCE');
  const [complaint, setComplaint] = useState('');
  const [bay, setBay] = useState('RESUS-1');

  // Triage Modal
  const [triageVisit, setTriageVisit] = useState<ErVisit | null>(null);
  const [esiLevel, setEsiLevel] = useState(2);
  const [gcs, setGcs] = useState(15);
  const [triageBay, setTriageBay] = useState('TRAUMA-1');

  // Identify Modal
  const [identifyVisit, setIdentifyVisit] = useState<ErVisit | null>(null);
  const [identifyPatient, setIdentifyPatient] = useState<PickedPatient | null>(null);

  // Disposition Modal
  const [dispVisit, setDispVisit] = useState<ErVisit | null>(null);
  const [disposition, setDisposition] = useState('DISCHARGED');
  const [targetBedId, setTargetBedId] = useState('');

  const loadBoard = useCallback(async () => {
    try {
      const [bRes, wRes] = await Promise.all([
        erpV1Api.getErTrackingBoard(),
        erpV1Api.getIpdWards().catch(() => ({ data: { data: [] } })),
      ]);
      setBoard(bRes.data?.data as ErBoard);
      const wards = (wRes.data?.data ?? []) as { name: string; beds: { id: string; bedNumber: string; status: string }[] }[];
      const avail = wards.flatMap((w) =>
        w.beds.filter((b) => b.status === 'AVAILABLE').map((b) => ({ id: b.id, wardName: w.name, bedNumber: b.bedNumber }))
      );
      setAvailableBeds(avail);
      if (avail.length > 0) setTargetBedId((prev) => prev || avail[0].id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load ER tracking board.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadBoard();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadBoard]);

  const handleRegisterArrival = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!isUnknown && !pickedPatient) {
      setBanner({ tone: 'warning', message: 'Select an MPI patient or toggle Unknown Trauma Arrival.' });
      return;
    }
    try {
      const res = await erpV1Api.registerErArrival({
        branchId: activeBranchId || undefined,
        patientId: isUnknown ? null : pickedPatient?.id,
        temporaryAlias: isUnknown ? alias : null,
        arrivalMode,
        chiefComplaint: complaint,
        assignedBay: bay || null,
      });
      setBanner({ tone: 'success', message: `Registered ER Visit ${res.data?.data?.visitNumber}.` });
      setArrivalOpen(false);
      setComplaint('');
      setPickedPatient(null);
      await loadBoard();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleTriage = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!triageVisit) return;
    try {
      await erpV1Api.recordErTriage(triageVisit.id, {
        esiLevel,
        gcsScore: gcs,
        assignedBay: triageBay,
        attendingDoctorId: user?.id,
      });
      setBanner({ tone: 'success', message: `Assigned ESI-${esiLevel} triage to ${triageVisit.visitNumber}.` });
      setTriageVisit(null);
      await loadBoard();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleIdentify = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!identifyVisit || !identifyPatient) return;
    try {
      await erpV1Api.identifyErPatient(identifyVisit.id, identifyPatient.id);
      setBanner({ tone: 'success', message: `Linked ${identifyVisit.visitNumber} to ${identifyPatient.firstName} ${identifyPatient.lastName} (${identifyPatient.mrn}).` });
      setIdentifyVisit(null);
      setIdentifyPatient(null);
      await loadBoard();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleDisposition = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!dispVisit) return;
    try {
      const res = await erpV1Api.executeErDisposition(dispVisit.id, {
        disposition,
        targetBedId: disposition === 'ADMITTED_IPD' ? targetBedId : null,
        admittingDoctorId: user?.id,
        admittingDiagnosis: dispVisit.chiefComplaint,
      });
      const admId = res.data?.data?.admittedIpdAdmissionId as string | null;
      setBanner({
        tone: 'success',
        message: admId
          ? `Patient seamlessly admitted from ER to IPD Bed (Admission ${admId.slice(0, 8)}).`
          : `ER Disposition ${disposition} completed.`,
      });
      setDispVisit(null);
      await loadBoard();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  return (
    <div>
      <ErpPageHeader
        title="Emergency Department (ER) Tracking Board"
        subtitle="Acuity-sorted ESI 1–5 live board, rapid John/Jane Doe ambulance intake & one-click ER-to-IPD admission"
        actions={
          <>
            <button
              type="button"
              onClick={() => setArrivalOpen(true)}
              className="px-4 py-2 rounded-xl bg-red-600 hover:bg-red-700 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <Ambulance className="w-4 h-4" /> Register ER Arrival
            </button>
            <button type="button" onClick={() => void loadBoard()} className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 cursor-pointer">
              <RefreshCw className="w-4 h-4" />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3.5 mb-6">
        <KpiCard label="ESI-1 Resuscitation" value={board?.esi1Count ?? 0} sublabel="Immediate life-saving" icon={AlertOctagon} tone="red" />
        <KpiCard label="ESI-2 Emergent" value={board?.esi2Count ?? 0} sublabel="High-risk acuity" icon={Activity} tone="amber" />
        <KpiCard label="Untriaged Arrivals" value={board?.untriagedCount ?? 0} sublabel="Awaiting triage nurse" icon={Ambulance} tone="purple" />
        <KpiCard label="Total Active in ER" value={board?.totalActive ?? 0} sublabel="Sorted by acuity" icon={BedDouble} tone="blue" />
      </div>

      <div className="space-y-3">
        {(board?.visits ?? []).map((v) => (
          <div
            key={v.id}
            className={`glass-card rounded-2xl p-5 border-l-4 flex flex-wrap items-center justify-between gap-4 ${
              v.esiTriageLevel === 1
                ? 'border-l-red-600'
                : v.esiTriageLevel === 2
                  ? 'border-l-amber-500'
                  : 'border-l-blue-500'
            }`}
          >
            <div>
              <div className="flex items-center gap-2 flex-wrap">
                <span className="text-base font-black text-secondary-900 dark:text-white">{v.visitNumber}</span>
                {v.esiTriageLevel ? <StatusBadge status={`ESI-${v.esiTriageLevel}`} /> : <StatusBadge status="PENDING" />}
                <StatusBadge status={v.status} />
                {v.isUnknownPatient && (
                  <span className="px-2 py-0.5 rounded-full text-[10px] font-black bg-purple-100 text-purple-800 dark:bg-purple-950/50 dark:text-purple-300">
                    UNKNOWN: {v.temporaryAlias}
                  </span>
                )}
              </div>
              <p className="text-sm font-bold text-secondary-900 dark:text-slate-100 mt-1">{v.chiefComplaint}</p>
              <p className="text-xs text-secondary-500 dark:text-slate-400 mt-0.5">
                {v.arrivalMode} · Bay: {v.assignedBay || 'Waiting'} · Wait: {v.waitMinutes} min
              </p>
            </div>
            <div className="flex items-center gap-2 flex-wrap">
              <button
                type="button"
                onClick={() => {
                  setTriageVisit(v);
                  setEsiLevel(v.esiTriageLevel ?? 2);
                  setTriageBay(v.assignedBay || 'TRAUMA-1');
                }}
                className="px-3 py-1.5 rounded-lg bg-amber-600 text-white text-xs font-bold cursor-pointer"
              >
                ESI Triage
              </button>
              {v.isUnknownPatient && (
                <button
                  type="button"
                  onClick={() => setIdentifyVisit(v)}
                  className="px-3 py-1.5 rounded-lg bg-purple-600 text-white text-xs font-bold inline-flex items-center gap-1 cursor-pointer"
                >
                  <UserCheck className="w-3.5 h-3.5" /> Identify MPI
                </button>
              )}
              <button
                type="button"
                onClick={() => setDispVisit(v)}
                className="px-3 py-1.5 rounded-lg bg-primary-600 text-white text-xs font-bold cursor-pointer"
              >
                Disposition / Admit IPD
              </button>
            </div>
          </div>
        ))}
        {(!board || board.visits.length === 0) && (
          <div className="glass-card rounded-2xl p-12 text-center text-sm text-secondary-400">
            ER tracking board is clear. Click <strong>Register ER Arrival</strong> to log an incoming patient or trauma alert.
          </div>
        )}
      </div>

      <ErpModal open={arrivalOpen} title="Register Emergency Department Arrival" onClose={() => setArrivalOpen(false)}>
        <form onSubmit={handleRegisterArrival} className="space-y-4">
          <label className="flex items-center gap-2 text-xs font-bold text-red-600">
            <input type="checkbox" checked={isUnknown} onChange={(e) => setIsUnknown(e.target.checked)} />
            Rapid Unidentified Trauma Patient (John/Jane Doe — bypass MPI lookup now)
          </label>
          {isUnknown ? (
            <input value={alias} onChange={(e) => setAlias(e.target.value)} placeholder="Temporary Trauma Alias" className="input-field w-full py-2 text-xs" required />
          ) : (
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          )}
          <div className="grid grid-cols-2 gap-3">
            <select value={arrivalMode} onChange={(e) => setArrivalMode(e.target.value)} className="input-field py-2 text-xs">
              <option value="AMBULANCE">AMBULANCE</option>
              <option value="WALK_IN">WALK_IN</option>
              <option value="POLICE">POLICE</option>
              <option value="HELICOPTER">HELICOPTER</option>
            </select>
            <input value={bay} onChange={(e) => setBay(e.target.value)} placeholder="Assigned Bay (RESUS-1)" className="input-field py-2 text-xs" />
          </div>
          <input value={complaint} onChange={(e) => setComplaint(e.target.value)} placeholder="Chief Complaint / Mechanism of Injury" className="input-field w-full py-2 text-xs" required />
          <button type="submit" className="w-full py-2.5 rounded-xl bg-red-600 text-white text-xs font-extrabold cursor-pointer">
            Register ER Arrival
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!triageVisit} title={`ESI Triage — ${triageVisit?.visitNumber}`} onClose={() => setTriageVisit(null)}>
        <form onSubmit={handleTriage} className="space-y-3">
          <div className="grid grid-cols-3 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">ESI Level (1–5)</label>
              <input type="number" min={1} max={5} value={esiLevel} onChange={(e) => setEsiLevel(Number(e.target.value))} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">GCS (3–15)</label>
              <input type="number" min={3} max={15} value={gcs} onChange={(e) => setGcs(Number(e.target.value))} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Bay</label>
              <input value={triageBay} onChange={(e) => setTriageBay(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-amber-600 text-white text-xs font-extrabold cursor-pointer">
            Save ESI Triage Assessment
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!identifyVisit} title={`Link Identified Patient — ${identifyVisit?.visitNumber}`} onClose={() => setIdentifyVisit(null)}>
        <form onSubmit={handleIdentify} className="space-y-4">
          <PatientMpiPicker selected={identifyPatient} onSelect={setIdentifyPatient} />
          <button type="submit" className="w-full py-2.5 rounded-xl bg-purple-600 text-white text-xs font-extrabold cursor-pointer">
            Link MPI Patient & Post ER Charge
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!dispVisit} title={`ER Disposition — ${dispVisit?.visitNumber}`} onClose={() => setDispVisit(null)}>
        <form onSubmit={handleDisposition} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Disposition Outcome</label>
            <select value={disposition} onChange={(e) => setDisposition(e.target.value)} className="input-field w-full py-2 text-xs">
              <option value="DISCHARGED">DISCHARGED HOME</option>
              <option value="ADMITTED_IPD">ADMIT TO IPD BED (Seamless Transfer)</option>
              <option value="TRANSFERRED_OUT">TRANSFERRED OUT</option>
              <option value="LWBS">LEFT WITHOUT BEING SEEN (LWBS)</option>
            </select>
          </div>
          {disposition === 'ADMITTED_IPD' && (
            <div>
              <label className="block text-xs font-bold mb-1">Select Target IPD Bed</label>
              <select value={targetBedId} onChange={(e) => setTargetBedId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                <option value="">Select Available Bed</option>
                {availableBeds.map((b) => (
                  <option key={b.id} value={b.id}>{b.wardName} — {b.bedNumber}</option>
                ))}
              </select>
            </div>
          )}
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Execute ER Disposition
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

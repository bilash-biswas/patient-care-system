'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { Activity, FileSignature, Pencil, Pill, Plus, ShieldAlert, Stethoscope } from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';
import {
  ErpModal,
  ErpPageHeader,
  InlineBanner,
  PatientMpiPicker,
  PdfActionButton,
  PickedPatient,
  StatusBadge,
  TabBar,
  extractApiError,
} from '@/presentation/components/erp/ErpPrimitives';

interface EncounterSummary {
  id: string;
  encounterNumber: string;
  patientId: string;
  encounterType: string;
  status: string;
  startedAtUtc: string;
}

interface VitalsRow {
  id: string;
  heightCm?: number | null;
  weightKg?: number | null;
  bmi?: number | null;
  tempC?: number | null;
  heartRateBpm?: number | null;
  bpSystolic?: number | null;
  bpDiastolic?: number | null;
  spo2Pct?: number | null;
  recordedAtUtc: string;
}

interface ClinicalNoteRow {
  id: string;
  noteType: string;
  subjective?: string | null;
  objective?: string | null;
  assessment?: string | null;
  plan?: string | null;
  isSigned: boolean;
  signedAtUtc?: string | null;
  addenda: { id: string; addendumText: string; createdAtUtc: string }[];
}

interface DiagnosisRow {
  id: string;
  icd10Code: string;
  icd10Description?: string | null;
  diagnosisType: string;
  clinicalNotes?: string | null;
}

interface PrescriptionRow {
  id: string;
  prescriptionNumber: string;
  status: string;
  issuedAtUtc: string;
  items: { id: string; medicationName: string; dosage: string; frequency: string; durationDays: number; quantityPrescribed: number }[];
}

interface EncounterDetail {
  encounter: EncounterSummary;
  vitals: VitalsRow[];
  notes: ClinicalNoteRow[];
  diagnoses: DiagnosisRow[];
  prescriptions: PrescriptionRow[];
}

export default function ClinicalEmrPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);

  const [encounters, setEncounters] = useState<EncounterSummary[]>([]);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<EncounterDetail | null>(null);
  const [subTab, setSubTab] = useState<'vitals' | 'soap' | 'diagnoses' | 'rx'>('soap');
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Open encounter modal
  const [openModal, setOpenModal] = useState(false);
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [encType, setEncType] = useState('OPD');

  // Vitals form
  const [heightCm, setHeightCm] = useState('175');
  const [weightKg, setWeightKg] = useState('72');
  const [tempC, setTempC] = useState('37.0');
  const [hr, setHr] = useState('76');
  const [bpSys, setBpSys] = useState('120');
  const [bpDia, setBpDia] = useState('80');
  const [spo2, setSpo2] = useState('98');

  // SOAP form & Draft Edit modal
  const [subj, setSubj] = useState('');
  const [obj, setObj] = useState('');
  const [assess, setAssess] = useState('');
  const [plan, setPlan] = useState('');
  const [addendumText, setAddendumText] = useState('');
  const [editNote, setEditNote] = useState<ClinicalNoteRow | null>(null);
  const [editSubj, setEditSubj] = useState('');
  const [editObj, setEditObj] = useState('');
  const [editAssess, setEditAssess] = useState('');
  const [editPlan, setEditPlan] = useState('');

  // ICD-10
  const [icdSearch, setIcdSearch] = useState('');
  const [icdResults, setIcdResults] = useState<{ code: string; description: string; category: string }[]>([]);

  // e-Rx
  const [medName, setMedName] = useState('Paracetamol 500mg Tablet');
  const [dosage, setDosage] = useState('500mg');
  const [freq, setFreq] = useState('TID');
  const [days, setDays] = useState(5);
  const [qty, setQty] = useState(15);
  const [allergyWarnings, setAllergyWarnings] = useState<{ medicationName: string; allergenSubstance: string; severity: string }[]>([]);

  const loadEncounters = useCallback(async () => {
    try {
      const res = await erpV1Api.getEncounters({ pageSize: 30 });
      const items = (res.data?.data?.items ?? []) as EncounterSummary[];
      setEncounters(items);
      if (items.length > 0) {
        setSelectedId((prev) => prev || items[0].id);
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load encounters.') });
    }
  }, []);

  const loadDetail = useCallback(async (id: string) => {
    try {
      const res = await erpV1Api.getEncounterById(id);
      setDetail(res.data?.data as EncounterDetail);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadEncounters();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadEncounters]);

  useEffect(() => {
    if (!selectedId) return;
    const timer = setTimeout(() => {
      void loadDetail(selectedId);
    }, 0);
    return () => clearTimeout(timer);
  }, [selectedId, loadDetail]);

  const handleOpenEncounter = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient) return;
    try {
      const res = await erpV1Api.openEncounter({
        branchId: activeBranchId || undefined,
        patientId: pickedPatient.id,
        departmentId: crypto.randomUUID(),
        attendingDoctorId: user?.id || crypto.randomUUID(),
        encounterType: encType,
      });
      const created = res.data?.data as EncounterSummary;
      setBanner({ tone: 'success', message: `Opened Encounter ${created.encounterNumber}` });
      setOpenModal(false);
      setPickedPatient(null);
      await loadEncounters();
      setSelectedId(created.id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleRecordVitals = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedId) return;
    try {
      await erpV1Api.recordVitals(selectedId, {
        heightCm: Number(heightCm) || null,
        weightKg: Number(weightKg) || null,
        tempC: Number(tempC) || null,
        heartRateBpm: Number(hr) || null,
        bpSystolic: Number(bpSys) || null,
        bpDiastolic: Number(bpDia) || null,
        spo2Pct: Number(spo2) || null,
      });
      setBanner({ tone: 'success', message: 'Vitals recorded with automatic BMI calculation.' });
      await loadDetail(selectedId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveSoap = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedId) return;
    try {
      await erpV1Api.createClinicalNote(selectedId, {
        noteType: 'SOAP',
        subjective: subj,
        objective: obj,
        assessment: assess,
        plan,
      });
      setSubj('');
      setObj('');
      setAssess('');
      setPlan('');
      setBanner({ tone: 'success', message: 'SOAP note saved as draft.' });
      await loadDetail(selectedId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleUpdateDraftNote = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editNote || !selectedId) return;
    try {
      await erpV1Api.updateClinicalNote(editNote.id, {
        subjective: editSubj,
        objective: editObj,
        assessment: editAssess,
        plan: editPlan,
      });
      setEditNote(null);
      setBanner({ tone: 'success', message: 'Draft SOAP note updated.' });
      await loadDetail(selectedId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSignNote = async (noteId: string) => {
    if (!selectedId) return;
    try {
      await erpV1Api.signClinicalNote(noteId, user?.id);
      setBanner({ tone: 'success', message: 'SOAP note digitally signed and locked (immutable).' });
      await loadDetail(selectedId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSearchIcd = async () => {
    try {
      const res = await erpV1Api.searchIcd10(icdSearch);
      setIcdResults((res.data?.data ?? []) as { code: string; description: string; category: string }[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleIssueRx = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedId) return;
    try {
      const res = await erpV1Api.issueClinicalPrescription({
        branchId: activeBranchId || undefined,
        encounterId: selectedId,
        prescribingDoctorId: user?.id,
        items: [{ medicationName: medName, dosage, route: 'ORAL', frequency: freq, durationDays: days, quantityPrescribed: qty }],
      });
      const warnings = (res.data?.data?.allergyWarnings ?? []) as { medicationName: string; allergenSubstance: string; severity: string }[];
      setAllergyWarnings(warnings);
      setBanner({
        tone: warnings.length > 0 ? 'warning' : 'success',
        message: warnings.length > 0
          ? `e-Rx issued with ${warnings.length} drug-allergy warning(s)! Review below.`
          : 'Electronic prescription issued cleanly.',
      });
      await loadDetail(selectedId);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const computedBmi = Number(heightCm) > 0 && Number(weightKg) > 0
    ? (Number(weightKg) / Math.pow(Number(heightCm) / 100, 2)).toFixed(1)
    : '—';

  return (
    <div>
      <ErpPageHeader
        title="Clinical EMR Workbench"
        subtitle="Encounters, auto-BMI vitals, immutable signed SOAP notes, ICD-10 coding, and allergy-checked e-Rx"
        actions={
          <button
            type="button"
            onClick={() => setOpenModal(true)}
            className="px-4 py-2 rounded-xl bg-primary-600 hover:bg-primary-700 text-white text-xs font-extrabold inline-flex items-center gap-2 cursor-pointer"
          >
            <Plus className="w-4 h-4" />
            Open Encounter
          </button>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        {/* Encounter List */}
        <div className="lg:col-span-4 space-y-2.5">
          <h3 className="text-xs font-black uppercase tracking-wider text-secondary-400 px-1">Recent Encounters</h3>
          {encounters.map((enc) => (
            <button
              key={enc.id}
              type="button"
              onClick={() => setSelectedId(enc.id)}
              className={`w-full text-left glass-card rounded-2xl p-4 cursor-pointer border-2 transition-all ${
                selectedId === enc.id ? 'border-primary-500' : 'border-transparent'
              }`}
            >
              <div className="flex items-center justify-between">
                <span className="text-sm font-black text-secondary-900 dark:text-white">{enc.encounterNumber}</span>
                <StatusBadge status={enc.status} />
              </div>
              <p className="text-xs text-secondary-500 mt-1">
                {enc.encounterType} · {new Date(enc.startedAtUtc).toLocaleString()}
              </p>
            </button>
          ))}
          {encounters.length === 0 && (
            <div className="glass-card rounded-2xl p-8 text-center text-xs text-secondary-400">
              No encounters yet. Click <strong>Open Encounter</strong> to start charting.
            </div>
          )}
        </div>

        {/* Active Encounter Chart */}
        <div className="lg:col-span-8">
          {!detail ? (
            <div className="glass-card rounded-2xl p-12 text-center text-sm text-secondary-400">
              <Stethoscope className="w-8 h-8 mx-auto mb-2 opacity-40" />
              Select an encounter from the left panel to view or chart clinical records.
            </div>
          ) : (
            <div className="glass-card rounded-2xl p-6">
              <div className="flex items-center justify-between pb-4 mb-4 border-b border-secondary-200/50 dark:border-slate-800">
                <div>
                  <h3 className="text-lg font-black text-secondary-900 dark:text-white">
                    {detail.encounter.encounterNumber} ({detail.encounter.encounterType})
                  </h3>
                  <p className="text-xs text-secondary-500 font-mono">Patient ID: {detail.encounter.patientId}</p>
                </div>
                <StatusBadge status={detail.encounter.status} />
              </div>

              <TabBar
                active={subTab}
                onChange={setSubTab}
                tabs={[
                  { id: 'soap', label: `SOAP Notes (${detail.notes.length})` },
                  { id: 'vitals', label: `Vitals (${detail.vitals.length})` },
                  { id: 'diagnoses', label: `ICD-10 (${detail.diagnoses.length})` },
                  { id: 'rx', label: `e-Rx (${detail.prescriptions.length})` },
                ]}
              />

              {subTab === 'soap' && (
                <div className="space-y-6">
                  <form onSubmit={handleSaveSoap} className="grid grid-cols-1 md:grid-cols-2 gap-3">
                    <textarea value={subj} onChange={(e) => setSubj(e.target.value)} placeholder="Subjective (chief complaint, HPI)..." className="input-field text-xs min-h-[76px]" />
                    <textarea value={obj} onChange={(e) => setObj(e.target.value)} placeholder="Objective (exam findings)..." className="input-field text-xs min-h-[76px]" />
                    <textarea value={assess} onChange={(e) => setAssess(e.target.value)} placeholder="Assessment..." className="input-field text-xs min-h-[76px]" />
                    <textarea value={plan} onChange={(e) => setPlan(e.target.value)} placeholder="Plan & follow-up..." className="input-field text-xs min-h-[76px]" />
                    <div className="md:col-span-2">
                      <button type="submit" className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
                        Save Draft SOAP Note
                      </button>
                    </div>
                  </form>

                  <div className="space-y-3">
                    {detail.notes.map((n) => (
                      <div key={n.id} className="p-4 rounded-xl border border-secondary-200 dark:border-slate-800 space-y-2">
                        <div className="flex items-center justify-between">
                          <span className="text-xs font-black uppercase text-primary-600">{n.noteType}</span>
                          <div className="flex items-center gap-2">
                            <StatusBadge status={n.isSigned ? 'SIGNED' : 'DRAFT'} />
                            {!n.isSigned && (
                              <>
                                <button
                                  type="button"
                                  onClick={() => {
                                    setEditNote(n);
                                    setEditSubj(n.subjective || '');
                                    setEditObj(n.objective || '');
                                    setEditAssess(n.assessment || '');
                                    setEditPlan(n.plan || '');
                                  }}
                                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-secondary-100 dark:bg-slate-800 text-secondary-700 dark:text-slate-200 text-xs font-bold cursor-pointer"
                                >
                                  <Pencil className="w-3 h-3" /> Edit Draft
                                </button>
                                <button
                                  type="button"
                                  onClick={() => void handleSignNote(n.id)}
                                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-emerald-600 text-white text-xs font-bold cursor-pointer"
                                >
                                  <FileSignature className="w-3.5 h-3.5" /> Sign & Lock
                                </button>
                              </>
                            )}
                          </div>
                        </div>
                        <div className="grid grid-cols-2 gap-2 text-xs">
                          <p><strong>S:</strong> {n.subjective || '—'}</p>
                          <p><strong>O:</strong> {n.objective || '—'}</p>
                          <p><strong>A:</strong> {n.assessment || '—'}</p>
                          <p><strong>P:</strong> {n.plan || '—'}</p>
                        </div>
                        {n.addenda.length > 0 && (
                          <div className="pt-2 border-t border-secondary-100 dark:border-slate-800 space-y-1">
                            {n.addenda.map((ad) => (
                              <p key={ad.id} className="text-[11px] text-amber-700 dark:text-amber-300">
                                <strong>Addendum:</strong> {ad.addendumText}
                              </p>
                            ))}
                          </div>
                        )}
                        {n.isSigned && (
                          <div className="flex gap-2 pt-2">
                            <input
                              value={addendumText}
                              onChange={(e) => setAddendumText(e.target.value)}
                              placeholder="Append immutable addendum..."
                              className="input-field py-1.5 text-xs flex-1"
                            />
                            <button
                              type="button"
                              onClick={async () => {
                                if (!addendumText.trim() || !selectedId) return;
                                await erpV1Api.addNoteAddendum(n.id, addendumText);
                                setAddendumText('');
                                await loadDetail(selectedId);
                              }}
                              className="px-3 py-1.5 rounded-lg bg-secondary-800 text-white text-xs font-bold cursor-pointer"
                            >
                              Add Addendum
                            </button>
                          </div>
                        )}
                      </div>
                    ))}
                  </div>
                </div>
              )}

              {subTab === 'vitals' && (
                <div className="space-y-5">
                  <form onSubmit={handleRecordVitals} className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                    <div><label className="text-[11px] font-bold">Height (cm)</label><input value={heightCm} onChange={(e) => setHeightCm(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div><label className="text-[11px] font-bold">Weight (kg)</label><input value={weightKg} onChange={(e) => setWeightKg(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div><label className="text-[11px] font-bold">Temp (°C)</label><input value={tempC} onChange={(e) => setTempC(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div><label className="text-[11px] font-bold">HR (bpm)</label><input value={hr} onChange={(e) => setHr(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div><label className="text-[11px] font-bold">BP Systolic</label><input value={bpSys} onChange={(e) => setBpSys(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div><label className="text-[11px] font-bold">BP Diastolic</label><input value={bpDia} onChange={(e) => setBpDia(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div><label className="text-[11px] font-bold">SpO2 (%)</label><input value={spo2} onChange={(e) => setSpo2(e.target.value)} className="input-field w-full py-1.5 text-xs" /></div>
                    <div className="flex flex-col justify-end">
                      <span className="text-[11px] font-bold text-primary-600 mb-1">Auto BMI: {computedBmi}</span>
                      <button type="submit" className="py-1.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer inline-flex items-center justify-center gap-1">
                        <Activity className="w-3.5 h-3.5" /> Record
                      </button>
                    </div>
                  </form>
                  <div className="space-y-2">
                    {detail.vitals.map((v) => (
                      <div key={v.id} className="p-3 rounded-xl bg-secondary-50 dark:bg-slate-900/50 text-xs flex flex-wrap gap-4 justify-between">
                        <span><strong>BMI:</strong> {v.bmi ?? '—'}</span>
                        <span><strong>BP:</strong> {v.bpSystolic ?? '—'}/{v.bpDiastolic ?? '—'}</span>
                        <span><strong>HR:</strong> {v.heartRateBpm ?? '—'} bpm</span>
                        <span><strong>Temp:</strong> {v.tempC ?? '—'} °C</span>
                        <span><strong>SpO2:</strong> {v.spo2Pct ?? '—'}%</span>
                      </div>
                    ))}
                  </div>
                </div>
              )}

              {subTab === 'diagnoses' && (
                <div className="space-y-4">
                  <div className="flex gap-2">
                    <input value={icdSearch} onChange={(e) => setIcdSearch(e.target.value)} placeholder="Search ICD-10 (e.g., J06, hypertension, diabetes)..." className="input-field flex-1 py-2 text-xs" />
                    <button type="button" onClick={() => void handleSearchIcd()} className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
                      Search ICD-10
                    </button>
                  </div>
                  {icdResults.length > 0 && (
                    <div className="max-h-48 overflow-y-auto divide-y divide-secondary-100 dark:divide-slate-800 border rounded-xl border-secondary-200 dark:border-slate-800">
                      {icdResults.map((c) => (
                        <div key={c.code} className="px-3 py-2 flex items-center justify-between text-xs">
                          <span><strong className="text-primary-600">{c.code}</strong> — {c.description}</span>
                          <button
                            type="button"
                            onClick={async () => {
                              if (!selectedId) return;
                              await erpV1Api.addEncounterDiagnosis(selectedId, { icd10Code: c.code, diagnosisType: 'PRIMARY' });
                              await loadDetail(selectedId);
                            }}
                            className="px-2.5 py-1 rounded-lg bg-primary-600 text-white font-bold cursor-pointer"
                          >
                            Assign
                          </button>
                        </div>
                      ))}
                    </div>
                  )}
                  <div className="space-y-2">
                    {detail.diagnoses.map((d) => (
                      <div key={d.id} className="p-3 rounded-xl border border-secondary-200 dark:border-slate-800 flex items-center justify-between text-xs">
                        <span><strong>{d.icd10Code}</strong> — {d.icd10Description}</span>
                        <StatusBadge status={d.diagnosisType} />
                      </div>
                    ))}
                  </div>
                </div>
              )}

              {subTab === 'rx' && (
                <div className="space-y-5">
                  {allergyWarnings.length > 0 && (
                    <div className="p-3.5 rounded-xl bg-red-50 dark:bg-red-950/40 border border-red-300 dark:border-red-800 text-xs text-red-800 dark:text-red-200 space-y-1">
                      <div className="font-black flex items-center gap-1.5">
                        <ShieldAlert className="w-4 h-4" /> Clinical Allergy Alert Detected
                      </div>
                      {allergyWarnings.map((w, idx) => (
                        <p key={idx}>• {w.medicationName} matches active {w.severity} allergy to <strong>{w.allergenSubstance}</strong></p>
                      ))}
                    </div>
                  )}

                  <form onSubmit={handleIssueRx} className="grid grid-cols-2 sm:grid-cols-6 gap-2.5">
                    <input value={medName} onChange={(e) => setMedName(e.target.value)} placeholder="Medication" className="input-field py-2 text-xs sm:col-span-2" required />
                    <input value={dosage} onChange={(e) => setDosage(e.target.value)} placeholder="Dosage" className="input-field py-2 text-xs" required />
                    <input value={freq} onChange={(e) => setFreq(e.target.value)} placeholder="Freq (TID)" className="input-field py-2 text-xs" required />
                    <input type="number" value={days} onChange={(e) => setDays(Number(e.target.value))} placeholder="Days" className="input-field py-2 text-xs" min={1} />
                    <input type="number" value={qty} onChange={(e) => setQty(Number(e.target.value))} placeholder="Qty" className="input-field py-2 text-xs" min={1} />
                    <div className="col-span-2 sm:col-span-6">
                      <button type="submit" className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer">
                        <Pill className="w-3.5 h-3.5" /> Issue e-Rx (Auto Allergy Check)
                      </button>
                    </div>
                  </form>

                  <div className="space-y-2.5">
                    {detail.prescriptions.map((rx) => (
                      <div key={rx.id} className="p-4 rounded-xl border border-secondary-200 dark:border-slate-800 flex items-center justify-between gap-3">
                        <div className="text-xs">
                          <p className="font-black text-secondary-900 dark:text-white">{rx.prescriptionNumber}</p>
                          <p className="text-secondary-500 mt-0.5">
                            {rx.items.map((i) => `${i.medicationName} (${i.dosage} ${i.frequency} × ${i.durationDays}d)`).join(', ')}
                          </p>
                        </div>
                        <div className="flex items-center gap-2">
                          <StatusBadge status={rx.status} />
                          <PdfActionButton
                            label="Rx PDF"
                            fileName={`${rx.prescriptionNumber}.pdf`}
                            fetchPdf={() => erpV1Api.downloadPrescriptionPdf(rx.id)}
                          />
                        </div>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>
          )}
        </div>
      </div>

      <ErpModal open={openModal} title="Open Clinical Encounter" onClose={() => setOpenModal(false)}>
        <form onSubmit={handleOpenEncounter} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (Global MPI)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Encounter Type</label>
            <select value={encType} onChange={(e) => setEncType(e.target.value)} className="input-field w-full py-2 text-xs">
              <option value="OPD">OPD</option>
              <option value="IPD">IPD</option>
              <option value="ER">ER</option>
              <option value="DAYCARE">DAYCARE</option>
            </select>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Create Encounter
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!editNote} title="Edit Draft SOAP Note" onClose={() => setEditNote(null)}>
        <form onSubmit={handleUpdateDraftNote} className="space-y-3">
          <div>
            <label className="block text-xs font-bold mb-1">Subjective</label>
            <textarea value={editSubj} onChange={(e) => setEditSubj(e.target.value)} className="input-field w-full text-xs min-h-[70px]" />
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Objective</label>
            <textarea value={editObj} onChange={(e) => setEditObj(e.target.value)} className="input-field w-full text-xs min-h-[70px]" />
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Assessment</label>
            <textarea value={editAssess} onChange={(e) => setEditAssess(e.target.value)} className="input-field w-full text-xs min-h-[70px]" />
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Plan</label>
            <textarea value={editPlan} onChange={(e) => setEditPlan(e.target.value)} className="input-field w-full text-xs min-h-[70px]" />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Save Draft Changes
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { ArrowRightLeft, BedDouble, CheckCircle2, ClipboardPlus, Eye, FilePenLine, Plus, RefreshCw, Sparkles } from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';
import {
  ErpModal,
  ErpPageHeader,
  InlineBanner,
  KpiCard,
  PatientMpiPicker,
  PdfActionButton,
  PickedPatient,
  StatusBadge,
  TabBar,
  extractApiError,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface BedRow {
  id: string;
  wardId: string;
  wardCode: string;
  wardName: string;
  bedNumber: string;
  bedType: string;
  effectiveDailyRate: number;
  status: string;
  currentAdmissionId?: string | null;
}

interface WardRow {
  id: string;
  code: string;
  name: string;
  wardType: string;
  floorLabel?: string | null;
  defaultDailyRate: number;
  beds: BedRow[];
}

interface CensusRow {
  wardId: string;
  wardCode: string;
  wardName: string;
  totalBeds: number;
  occupiedBeds: number;
  availableBeds: number;
  cleaningBeds: number;
  occupancyRatePct: number;
}

interface AdmissionRow {
  id: string;
  admissionNumber: string;
  patientId: string;
  currentWardName?: string | null;
  currentBedNumber?: string | null;
  admissionType: string;
  status: string;
  admittingDiagnosis: string;
  admittedAtUtc: string;
  dischargedAtUtc?: string | null;
  dischargeSummary?: { finalDiagnosis: string; disposition: string } | null;
}

interface AdmissionDetail extends AdmissionRow {
  transfers: { id: string; reason: string; transferredAtUtc: string }[];
  marEntries: { id: string; medicationName: string; dosage: string; route: string; status: string; scheduledTimeUtc: string }[];
  nursingNotes: { id: string; shift: string; category: string; noteText: string; recordedAtUtc: string }[];
}

export default function IpdBedCensusPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);
  const canManageWards = useErpPermission('ipd.ward.manage');
  const canTransfer = useErpPermission('ipd.bed.transfer');
  const canWriteNote = useErpPermission('ipd.nursing.write');

  const [tab, setTab] = useState<'beds' | 'admissions'>('beds');
  const [wards, setWards] = useState<WardRow[]>([]);
  const [census, setCensus] = useState<CensusRow[]>([]);
  const [admissions, setAdmissions] = useState<AdmissionRow[]>([]);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Admit modal
  const [admitOpen, setAdmitOpen] = useState(false);
  const [admitBedId, setAdmitBedId] = useState('');
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [admType, setAdmType] = useState('ELECTIVE');
  const [admDiag, setAdmDiag] = useState('');

  // Discharge modal
  const [dischargeAdm, setDischargeAdm] = useState<AdmissionRow | null>(null);
  const [finalDiag, setFinalDiag] = useState('');
  const [courseSummary, setCourseSummary] = useState('');
  const [dischargeMeds, setDischargeMeds] = useState('');
  const [disposition, setDisposition] = useState('HOME');

  // eMAR modal
  const [marAdm, setMarAdm] = useState<AdmissionRow | null>(null);
  const [marMed, setMarMed] = useState('Ceftriaxone');
  const [marDose, setMarDose] = useState('1g');
  const [marRoute, setMarRoute] = useState('IV');

  // Create Ward modal
  const [wardModal, setWardModal] = useState(false);
  const [wCode, setWCode] = useState('');
  const [wName, setWName] = useState('');
  const [wType, setWType] = useState('GENERAL');
  const [wFloor, setWFloor] = useState('3rd Floor');
  const [wRate, setWRate] = useState('180');

  // Add Bed modal
  const [bedModalWard, setBedModalWard] = useState<WardRow | null>(null);
  const [bNumber, setBNumber] = useState('');
  const [bType, setBType] = useState('STANDARD');
  const [bRateOverride, setBRateOverride] = useState('');

  // Bed Transfer modal
  const [transferAdm, setTransferAdm] = useState<AdmissionRow | null>(null);
  const [transferBedId, setTransferBedId] = useState('');
  const [transferReason, setTransferReason] = useState('Step-down clinical transfer');

  // Nursing Note modal
  const [noteAdm, setNoteAdm] = useState<AdmissionRow | null>(null);
  const [noteShift, setNoteShift] = useState('MORNING');
  const [noteCategory, setNoteCategory] = useState('ASSESSMENT');
  const [noteText, setNoteText] = useState('');

  // Admission Detail modal
  const [detailAdm, setDetailAdm] = useState<AdmissionDetail | null>(null);

  const loadAll = useCallback(async () => {
    try {
      const [wRes, cRes, aRes] = await Promise.all([
        erpV1Api.getIpdWards(),
        erpV1Api.getIpdCensus(),
        erpV1Api.getIpdAdmissions({ pageSize: 30 }),
      ]);
      setWards((wRes.data?.data ?? []) as WardRow[]);
      setCensus((cRes.data?.data ?? []) as CensusRow[]);
      setAdmissions((aRes.data?.data?.items ?? []) as AdmissionRow[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed loading IPD census.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadAll();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadAll]);

  const allBeds = wards.flatMap((w) => w.beds);
  const availableBeds = allBeds.filter((b) => b.status === 'AVAILABLE');
  const totalBeds = census.reduce((s, c) => s + c.totalBeds, 0);
  const totalOccupied = census.reduce((s, c) => s + c.occupiedBeds, 0);
  const totalCleaning = census.reduce((s, c) => s + c.cleaningBeds, 0);
  const avgOccupancy = totalBeds > 0 ? ((totalOccupied * 100) / totalBeds).toFixed(1) : '0.0';

  const handleAdmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient || !admitBedId) return;
    try {
      const res = await erpV1Api.admitPatient({
        branchId: activeBranchId || undefined,
        patientId: pickedPatient.id,
        bedId: admitBedId,
        admittingDoctorId: user?.id || crypto.randomUUID(),
        admissionType: admType,
        admittingDiagnosis: admDiag,
      });
      setBanner({ tone: 'success', message: `Admitted ${pickedPatient.firstName} (${res.data?.data?.admissionNumber}) with Day-1 bed charge posted.` });
      setAdmitOpen(false);
      setPickedPatient(null);
      setAdmDiag('');
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleDischarge = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!dischargeAdm) return;
    try {
      await erpV1Api.dischargeIpdPatient(dischargeAdm.id, {
        signedByDoctorId: user?.id,
        disposition,
        finalDiagnosis: finalDiag,
        hospitalCourseSummary: courseSummary,
        dischargeMedications: dischargeMeds || undefined,
      });
      setBanner({ tone: 'success', message: `Discharged ${dischargeAdm.admissionNumber}; bed moved to CLEANING.` });
      setDischargeAdm(null);
      setFinalDiag('');
      setCourseSummary('');
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleRecordMar = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!marAdm) return;
    try {
      await erpV1Api.recordIpdMar(marAdm.id, {
        medicationName: marMed,
        dosage: marDose,
        route: marRoute,
        status: 'GIVEN',
      });
      setBanner({ tone: 'success', message: `eMAR dose (${marMed} ${marDose} ${marRoute}) charted on ${marAdm.admissionNumber}.` });
      setMarAdm(null);
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleCreateWard = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await erpV1Api.createIpdWard({
        branchId: activeBranchId || undefined,
        code: wCode.trim(),
        name: wName.trim(),
        wardType: wType,
        floorLabel: wFloor.trim() || undefined,
        defaultDailyRate: Number(wRate) || 120,
      });
      setWardModal(false);
      setWCode('');
      setWName('');
      setBanner({ tone: 'success', message: 'New inpatient ward created.' });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleAddBed = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!bedModalWard) return;
    try {
      await erpV1Api.addIpdBed(bedModalWard.id, {
        bedNumber: bNumber.trim(),
        bedType: bType,
        dailyRateOverride: bRateOverride ? Number(bRateOverride) : undefined,
      });
      setBedModalWard(null);
      setBNumber('');
      setBRateOverride('');
      setBanner({ tone: 'success', message: `Added bed ${bNumber.trim()} to ${bedModalWard.name}.` });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleTransferBed = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!transferAdm || !transferBedId) return;
    try {
      await erpV1Api.transferIpdBed(transferAdm.id, transferBedId, transferReason.trim() || 'Clinical transfer');
      setTransferAdm(null);
      setBanner({ tone: 'success', message: `Transferred ${transferAdm.admissionNumber}; prior bed moved to CLEANING.` });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleAddNursingNote = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!noteAdm) return;
    try {
      await erpV1Api.addIpdNursingNote(noteAdm.id, {
        shift: noteShift,
        category: noteCategory,
        noteText: noteText.trim(),
      });
      setNoteAdm(null);
      setNoteText('');
      setBanner({ tone: 'success', message: `Nursing note charted on ${noteAdm.admissionNumber}.` });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleViewAdmissionDetail = async (id: string) => {
    try {
      const res = await erpV1Api.getIpdAdmissionById(id);
      setDetailAdm((res.data?.data ?? null) as AdmissionDetail | null);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  return (
    <div>
      <ErpPageHeader
        title="IPD & Real-Time Bed Census"
        subtitle="Visual ward & bed occupancy map, ADT admissions/transfers, housekeeping turnover, eMAR & QuestPDF Discharge Summaries"
        actions={
          <>
            {canManageWards && (
              <button
                type="button"
                onClick={() => setWardModal(true)}
                className="px-3.5 py-2 rounded-xl bg-secondary-900 dark:bg-slate-800 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" /> New Ward
              </button>
            )}
            <button
              type="button"
              onClick={() => {
                setAdmitBedId(availableBeds[0]?.id || '');
                setAdmitOpen(true);
              }}
              className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <Plus className="w-4 h-4" /> Admit Patient
            </button>
            <button type="button" onClick={() => void loadAll()} className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 cursor-pointer">
              <RefreshCw className="w-4 h-4" />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4 mb-6">
        <KpiCard label="Total Beds" value={totalBeds} sublabel={`${wards.length} active wards`} icon={BedDouble} tone="teal" />
        <KpiCard label="Occupancy Rate" value={`${avgOccupancy}%`} sublabel={`${totalOccupied} occupied`} icon={ClipboardPlus} tone="blue" />
        <KpiCard label="Available Beds" value={availableBeds.length} sublabel="Ready for ADT" icon={CheckCircle2} tone="emerald" />
        <KpiCard label="Housekeeping Queue" value={totalCleaning} sublabel="Turnover cleaning" icon={Sparkles} tone="amber" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'beds', label: `Visual Ward & Bed Map (${totalBeds})` },
          { id: 'admissions', label: `Inpatient Admissions (${admissions.length})` },
        ]}
      />

      {tab === 'beds' && (
        <div className="space-y-6">
          {wards.map((ward) => {
            const c = census.find((x) => x.wardId === ward.id);
            return (
              <div key={ward.id} className="glass-card rounded-2xl p-5">
                <div className="flex flex-wrap items-center justify-between gap-2 mb-4">
                  <div>
                    <h3 className="text-base font-black text-secondary-900 dark:text-white">
                      {ward.name} <span className="text-xs font-mono text-primary-600">({ward.code})</span>
                    </h3>
                    <p className="text-xs text-secondary-500">
                      {ward.wardType} · {ward.floorLabel || 'Main Floor'} · ${ward.defaultDailyRate.toFixed(2)}/day
                    </p>
                  </div>
                  <div className="flex items-center gap-3">
                    <span className="text-xs font-black text-secondary-600 dark:text-secondary-300">
                      Occupancy: {c?.occupancyRatePct ?? 0}% ({c?.occupiedBeds ?? 0}/{c?.totalBeds ?? ward.beds.length})
                    </span>
                    {canManageWards && (
                      <button
                        type="button"
                        onClick={() => setBedModalWard(ward)}
                        className="px-2.5 py-1 rounded-lg bg-secondary-100 dark:bg-slate-800 text-secondary-700 dark:text-slate-200 text-[11px] font-bold inline-flex items-center gap-1 cursor-pointer"
                      >
                        <Plus className="w-3 h-3" /> Add Bed
                      </button>
                    )}
                  </div>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                  {ward.beds.map((bed) => {
                    const borderColor =
                      bed.status === 'AVAILABLE'
                        ? 'border-emerald-300 dark:border-emerald-800 bg-emerald-50/40 dark:bg-emerald-950/20'
                        : bed.status === 'OCCUPIED'
                          ? 'border-blue-300 dark:border-blue-800 bg-blue-50/40 dark:bg-blue-950/20'
                          : 'border-amber-300 dark:border-amber-800 bg-amber-50/40 dark:bg-amber-950/20';

                    return (
                      <div key={bed.id} className={`rounded-xl border-2 p-3.5 flex flex-col justify-between gap-2.5 ${borderColor}`}>
                        <div className="flex items-center justify-between">
                          <span className="font-black text-sm text-secondary-900 dark:text-white">{bed.bedNumber}</span>
                          <StatusBadge status={bed.status} />
                        </div>
                        <p className="text-[11px] text-secondary-500">
                          {bed.bedType} · ${bed.effectiveDailyRate.toFixed(0)}/day
                        </p>
                        <div className="flex gap-1.5 pt-1">
                          {bed.status === 'AVAILABLE' && (
                            <button
                              type="button"
                              onClick={() => {
                                setAdmitBedId(bed.id);
                                setAdmitOpen(true);
                              }}
                              className="px-2.5 py-1 rounded-lg bg-primary-600 text-white text-[11px] font-bold cursor-pointer"
                            >
                              Admit Here
                            </button>
                          )}
                          {bed.status === 'CLEANING' && (
                            <button
                              type="button"
                              onClick={async () => {
                                await erpV1Api.updateIpdBedStatus(bed.id, 'AVAILABLE');
                                setBanner({ tone: 'success', message: `Bed ${bed.bedNumber} cleared by housekeeping -> AVAILABLE.` });
                                await loadAll();
                              }}
                              className="px-2.5 py-1 rounded-lg bg-emerald-600 text-white text-[11px] font-bold cursor-pointer"
                            >
                              Mark Clean
                            </button>
                          )}
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>
            );
          })}
        </div>
      )}

      {tab === 'admissions' && (
        <div className="glass-card rounded-2xl overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
              <tr>
                <th className="px-4 py-3">Admission #</th>
                <th className="px-4 py-3">Ward / Bed</th>
                <th className="px-4 py-3">Diagnosis</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
              {admissions.map((a) => (
                <tr key={a.id}>
                  <td className="px-4 py-3 font-black">{a.admissionNumber} <span className="text-secondary-400">({a.admissionType})</span></td>
                  <td className="px-4 py-3 font-bold">{a.currentWardName} / {a.currentBedNumber}</td>
                  <td className="px-4 py-3 text-secondary-500">{a.admittingDiagnosis}</td>
                  <td className="px-4 py-3"><StatusBadge status={a.status} /></td>
                  <td className="px-4 py-3 text-right">
                    <div className="inline-flex items-center gap-1.5 flex-wrap justify-end">
                      <button
                        type="button"
                        onClick={() => void handleViewAdmissionDetail(a.id)}
                        className="px-2 py-1 rounded-lg bg-secondary-100 dark:bg-slate-800 text-secondary-700 dark:text-slate-200 font-bold cursor-pointer inline-flex items-center gap-1"
                      >
                        <Eye className="w-3 h-3" /> Chart
                      </button>
                      {a.status === 'ADMITTED' && (
                        <>
                          {canTransfer && availableBeds.length > 0 && (
                            <button
                              type="button"
                              onClick={() => {
                                setTransferAdm(a);
                                setTransferBedId(availableBeds[0].id);
                              }}
                              className="px-2 py-1 rounded-lg bg-purple-600 text-white font-bold cursor-pointer inline-flex items-center gap-1"
                            >
                              <ArrowRightLeft className="w-3 h-3" /> Transfer
                            </button>
                          )}
                          {canWriteNote && (
                            <button
                              type="button"
                              onClick={() => setNoteAdm(a)}
                              className="px-2 py-1 rounded-lg bg-teal-600 text-white font-bold cursor-pointer inline-flex items-center gap-1"
                            >
                              <FilePenLine className="w-3 h-3" /> Note
                            </button>
                          )}
                          <button
                            type="button"
                            onClick={() => setMarAdm(a)}
                            className="px-2 py-1 rounded-lg bg-blue-600 text-white font-bold cursor-pointer"
                          >
                            eMAR
                          </button>
                          <button
                            type="button"
                            onClick={() => {
                              setDischargeAdm(a);
                              setFinalDiag(a.admittingDiagnosis);
                            }}
                            className="px-2 py-1 rounded-lg bg-amber-600 text-white font-bold cursor-pointer"
                          >
                            Discharge
                          </button>
                        </>
                      )}
                      {a.dischargeSummary && (
                        <PdfActionButton
                          label="Summary PDF"
                          fileName={`${a.admissionNumber}-discharge.pdf`}
                          fetchPdf={() => erpV1Api.downloadDischargeSummaryPdf(a.id)}
                        />
                      )}
                    </div>
                  </td>
                </tr>
              ))}
              {admissions.length === 0 && (
                <tr><td colSpan={5} className="px-4 py-8 text-center text-secondary-400">No admissions recorded yet.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      <ErpModal open={admitOpen} title="Admit Inpatient (ADT)" onClose={() => setAdmitOpen(false)}>
        <form onSubmit={handleAdmit} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (MPI)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Available Bed</label>
              <select value={admitBedId} onChange={(e) => setAdmitBedId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                <option value="">Select Bed</option>
                {availableBeds.map((b) => (
                  <option key={b.id} value={b.id}>{b.wardName} — {b.bedNumber} (${b.effectiveDailyRate}/day)</option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Admission Type</label>
              <select value={admType} onChange={(e) => setAdmType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="ELECTIVE">ELECTIVE</option>
                <option value="EMERGENCY">EMERGENCY</option>
                <option value="MATERNITY">MATERNITY</option>
                <option value="DAYCARE">DAYCARE</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Admitting Diagnosis</label>
            <input value={admDiag} onChange={(e) => setAdmDiag(e.target.value)} className="input-field w-full py-2 text-xs" required placeholder="e.g., Community-acquired pneumonia" />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Confirm Admission & Post Day-1 Bed Charge
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!marAdm} title={`Chart eMAR — ${marAdm?.admissionNumber}`} onClose={() => setMarAdm(null)}>
        <form onSubmit={handleRecordMar} className="space-y-3">
          <input value={marMed} onChange={(e) => setMarMed(e.target.value)} placeholder="Medication" className="input-field w-full py-2 text-xs" required />
          <div className="grid grid-cols-2 gap-3">
            <input value={marDose} onChange={(e) => setMarDose(e.target.value)} placeholder="Dosage" className="input-field w-full py-2 text-xs" required />
            <input value={marRoute} onChange={(e) => setMarRoute(e.target.value)} placeholder="Route (IV/ORAL)" className="input-field w-full py-2 text-xs" required />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-blue-600 text-white text-xs font-extrabold cursor-pointer">
            Record Administered Dose
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!dischargeAdm} title={`Discharge Patient — ${dischargeAdm?.admissionNumber}`} onClose={() => setDischargeAdm(null)}>
        <form onSubmit={handleDischarge} className="space-y-3">
          <div>
            <label className="block text-xs font-bold mb-1">Disposition</label>
            <select value={disposition} onChange={(e) => setDisposition(e.target.value)} className="input-field w-full py-2 text-xs">
              <option value="HOME">HOME</option>
              <option value="TRANSFER_FACILITY">TRANSFER_FACILITY</option>
              <option value="LAMA">LAMA</option>
              <option value="EXPIRED">EXPIRED</option>
            </select>
          </div>
          <input value={finalDiag} onChange={(e) => setFinalDiag(e.target.value)} placeholder="Final Diagnosis" className="input-field w-full py-2 text-xs" required />
          <textarea value={courseSummary} onChange={(e) => setCourseSummary(e.target.value)} placeholder="Hospital course & clinical summary..." className="input-field w-full text-xs min-h-[90px]" required />
          <input value={dischargeMeds} onChange={(e) => setDischargeMeds(e.target.value)} placeholder="Discharge medications (optional)" className="input-field w-full py-2 text-xs" />
          <button type="submit" className="w-full py-2.5 rounded-xl bg-emerald-600 text-white text-xs font-extrabold cursor-pointer">
            Sign Discharge Summary & Release Bed
          </button>
        </form>
      </ErpModal>

      <ErpModal open={wardModal} title="Create Inpatient Ward" onClose={() => setWardModal(false)}>
        <form onSubmit={handleCreateWard} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Ward Code</label>
              <input value={wCode} onChange={(e) => setWCode(e.target.value)} placeholder="MAT-01" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Ward Type</label>
              <select value={wType} onChange={(e) => setWType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="GENERAL">GENERAL</option>
                <option value="ICU">ICU</option>
                <option value="NICU">NICU</option>
                <option value="MATERNITY">MATERNITY</option>
                <option value="PRIVATE">PRIVATE</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Ward Name</label>
            <input value={wName} onChange={(e) => setWName(e.target.value)} placeholder="Maternity & Postpartum Ward" className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Floor Label</label>
              <input value={wFloor} onChange={(e) => setWFloor(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Daily Bed Rate ($)</label>
              <input type="number" min="0" value={wRate} onChange={(e) => setWRate(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Create Ward
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!bedModalWard} title={`Add Bed to ${bedModalWard?.name ?? ''}`} onClose={() => setBedModalWard(null)}>
        <form onSubmit={handleAddBed} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Bed Number</label>
              <input value={bNumber} onChange={(e) => setBNumber(e.target.value)} placeholder="W1-B05" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Bed Type</label>
              <select value={bType} onChange={(e) => setBType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="STANDARD">STANDARD</option>
                <option value="ICU_VENTILATOR">ICU_VENTILATOR</option>
                <option value="ISOLATION">ISOLATION</option>
                <option value="VIP_SUITE">VIP_SUITE</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Daily Rate Override (Optional $)</label>
            <input type="number" min="0" value={bRateOverride} onChange={(e) => setBRateOverride(e.target.value)} placeholder="Leave blank to inherit ward rate" className="input-field w-full py-2 text-xs font-mono" />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Add Available Bed
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!transferAdm} title={`Transfer Bed — ${transferAdm?.admissionNumber}`} onClose={() => setTransferAdm(null)}>
        <form onSubmit={handleTransferBed} className="space-y-3.5">
          <div>
            <label className="block text-xs font-bold mb-1">Target Available Bed</label>
            <select value={transferBedId} onChange={(e) => setTransferBedId(e.target.value)} className="input-field w-full py-2 text-xs" required>
              {availableBeds.map((b) => (
                <option key={b.id} value={b.id}>{b.wardName} — {b.bedNumber} (${b.effectiveDailyRate}/day)</option>
              ))}
            </select>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Clinical Transfer Reason</label>
            <input value={transferReason} onChange={(e) => setTransferReason(e.target.value)} className="input-field w-full py-2 text-xs" required />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-purple-600 text-white text-xs font-extrabold cursor-pointer">
            Execute Bed Transfer
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!noteAdm} title={`Nursing Shift Note — ${noteAdm?.admissionNumber}`} onClose={() => setNoteAdm(null)}>
        <form onSubmit={handleAddNursingNote} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Shift</label>
              <select value={noteShift} onChange={(e) => setNoteShift(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="MORNING">MORNING</option>
                <option value="EVENING">EVENING</option>
                <option value="NIGHT">NIGHT</option>
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Category</label>
              <select value={noteCategory} onChange={(e) => setNoteCategory(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="ASSESSMENT">ASSESSMENT</option>
                <option value="PROGRESS">PROGRESS</option>
                <option value="HANDOFF">HANDOFF</option>
                <option value="INTAKE_OUTPUT">INTAKE_OUTPUT</option>
              </select>
            </div>
          </div>
          <textarea value={noteText} onChange={(e) => setNoteText(e.target.value)} placeholder="Patient vitals stable, IV site patent, ambulated..." className="input-field w-full text-xs min-h-[90px]" required />
          <button type="submit" className="w-full py-2.5 rounded-xl bg-teal-600 text-white text-xs font-extrabold cursor-pointer">
            Save Nursing Note
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!detailAdm} title={`Inpatient Chart — ${detailAdm?.admissionNumber ?? ''}`} onClose={() => setDetailAdm(null)}>
        {detailAdm && (
          <div className="space-y-4 text-xs">
            <div className="flex items-center justify-between">
              <span className="font-bold">{detailAdm.currentWardName} / {detailAdm.currentBedNumber}</span>
              <StatusBadge status={detailAdm.status} />
            </div>
            <div>
              <h4 className="font-black uppercase text-[11px] text-secondary-500 mb-1.5">eMAR Administrations ({detailAdm.marEntries.length})</h4>
              {detailAdm.marEntries.length === 0 ? (
                <p className="text-secondary-400">No eMAR entries recorded.</p>
              ) : (
                <div className="space-y-1">
                  {detailAdm.marEntries.map((m) => (
                    <div key={m.id} className="p-2 rounded-lg bg-secondary-50 dark:bg-slate-950 flex justify-between">
                      <span><strong>{m.medicationName}</strong> {m.dosage} ({m.route})</span>
                      <StatusBadge status={m.status} />
                    </div>
                  ))}
                </div>
              )}
            </div>
            <div>
              <h4 className="font-black uppercase text-[11px] text-secondary-500 mb-1.5">Nursing Notes ({detailAdm.nursingNotes.length})</h4>
              {detailAdm.nursingNotes.length === 0 ? (
                <p className="text-secondary-400">No nursing notes charted.</p>
              ) : (
                <div className="space-y-1.5">
                  {detailAdm.nursingNotes.map((n) => (
                    <div key={n.id} className="p-2.5 rounded-lg border border-secondary-200 dark:border-slate-800">
                      <p className="font-bold text-primary-600">{n.shift} · {n.category}</p>
                      <p className="mt-0.5">{n.noteText}</p>
                    </div>
                  ))}
                </div>
              )}
            </div>
            <div>
              <h4 className="font-black uppercase text-[11px] text-secondary-500 mb-1.5">Bed Transfers ({detailAdm.transfers.length})</h4>
              {detailAdm.transfers.length === 0 ? (
                <p className="text-secondary-400">No bed transfers recorded.</p>
              ) : (
                detailAdm.transfers.map((t) => (
                  <p key={t.id} className="text-secondary-600 dark:text-slate-300">
                    • {new Date(t.transferredAtUtc).toLocaleString()} — {t.reason}
                  </p>
                ))
              )}
            </div>
          </div>
        )}
      </ErpModal>
    </div>
  );
}

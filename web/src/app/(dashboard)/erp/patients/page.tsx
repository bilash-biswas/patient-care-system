'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  AlertTriangle,
  Archive,
  FileCheck2,
  GitMerge,
  Lock,
  Pencil,
  Plus,
  RefreshCw,
  Search,
  ShieldAlert,
  Trash2,
  UserPlus,
  Users,
} from 'lucide-react';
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
  TabBar,
  extractApiError,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface PatientMpi {
  id: string;
  mrn: string;
  firstName: string;
  middleName?: string | null;
  lastName: string;
  dateOfBirth: string;
  gender: string;
  bloodGroup?: string | null;
  phone?: string | null;
  email?: string | null;
  primaryPayerType: string;
  isDeceased: boolean;
  isMerged: boolean;
  mergedIntoPatientId?: string | null;
  createdAtUtc: string;
}

interface PatientAllergy {
  id: string;
  patientId: string;
  allergenType: string;
  substanceName: string;
  severity: string;
  reaction?: string | null;
  isActive: boolean;
  createdAtUtc: string;
}

interface PatientConsent {
  id: string;
  patientId: string;
  branchId: string;
  consentType: string;
  signedAtUtc: string;
  signedByName: string;
  documentUrl?: string | null;
}

export default function EnterprisePatientMpiPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canCreate = useErpPermission('patients.mpi.create');
  const canUpdate = useErpPermission('patients.mpi.update');
  const canMerge = useErpPermission('patients.mpi.merge');
  const canManageAllergy = useErpPermission('patients.allergy.manage');
  const canManageConsent = useErpPermission('patients.consent.manage');

  const [patients, setPatients] = useState<PatientMpi[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [search, setSearch] = useState('');
  const [mrnLookup, setMrnLookup] = useState('');
  const [includeMerged, setIncludeMerged] = useState(false);
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Selected patient & detail tabs
  const [selected, setSelected] = useState<PatientMpi | null>(null);
  const [detailTab, setDetailTab] = useState<'demographics' | 'allergies' | 'consents'>('demographics');
  const [allergies, setAllergies] = useState<PatientAllergy[]>([]);
  const [consents, setConsents] = useState<PatientConsent[]>([]);

  // Register Modal
  const [registerModal, setRegisterModal] = useState(false);
  const [regFirst, setRegFirst] = useState('');
  const [regMiddle, setRegMiddle] = useState('');
  const [regLast, setRegLast] = useState('');
  const [regDob, setRegDob] = useState('1990-01-15');
  const [regGender, setRegGender] = useState('Female');
  const [regBlood, setRegBlood] = useState('O+');
  const [regPhone, setRegPhone] = useState('');
  const [regEmail, setRegEmail] = useState('');
  const [regPayerType, setRegPayerType] = useState('SELF');
  const [regNationalId, setRegNationalId] = useState('');

  // Edit Modal
  const [editModal, setEditModal] = useState(false);
  const [editFirst, setEditFirst] = useState('');
  const [editLast, setEditLast] = useState('');
  const [editPhone, setEditPhone] = useState('');
  const [editEmail, setEditEmail] = useState('');
  const [editBlood, setEditBlood] = useState('');
  const [editPayerType, setEditPayerType] = useState('SELF');
  const [editNationalId, setEditNationalId] = useState('');

  // Merge Modal
  const [mergeModal, setMergeModal] = useState(false);
  const [mergeTarget, setMergeTarget] = useState<PickedPatient | null>(null);

  // Allergy Modal
  const [allergyModal, setAllergyModal] = useState(false);
  const [allType, setAllType] = useState('DRUG');
  const [allSubstance, setAllSubstance] = useState('');
  const [allSeverity, setAllSeverity] = useState('SEVERE');
  const [allReaction, setAllReaction] = useState('');

  // Consent Modal
  const [consentModal, setConsentModal] = useState(false);
  const [conType, setConType] = useState('GENERAL_TREATMENT');
  const [conSignedBy, setConSignedBy] = useState('');
  const [conDocUrl, setConDocUrl] = useState('');

  const loadPatients = useCallback(async () => {
    setLoading(true);
    try {
      const res = await erpV1Api.searchPatientsMpi({
        search: search.trim() || undefined,
        includeMerged,
        page: 1,
        pageSize: 50,
      });
      const data = res.data?.data;
      setPatients((data?.items ?? []) as PatientMpi[]);
      setTotalCount(Number(data?.totalCount ?? 0));
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load Global MPI directory.') });
    } finally {
      setLoading(false);
    }
  }, [search, includeMerged]);

  const loadPatientDetail = useCallback(async (patientId: string) => {
    try {
      const [patRes, allRes, conRes] = await Promise.all([
        erpV1Api.getPatientMpiById(patientId),
        erpV1Api.getPatientAllergies(patientId),
        erpV1Api.getPatientConsents(patientId),
      ]);
      setSelected((patRes.data?.data ?? null) as PatientMpi | null);
      setAllergies((allRes.data?.data ?? []) as PatientAllergy[]);
      setConsents((conRes.data?.data ?? []) as PatientConsent[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load MPI patient details.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadPatients();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadPatients]);

  const handleLookupMrn = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!mrnLookup.trim()) return;
    try {
      const res = await erpV1Api.getPatientMpiByMrn(mrnLookup.trim());
      const found = res.data?.data as PatientMpi | undefined;
      if (found) {
        await loadPatientDetail(found.id);
        setBanner({ tone: 'success', message: `Loaded Global MRN ${found.mrn} (PHI view logged).` });
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'MRN not found.') });
    }
  };

  const handleRegister = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      const res = await erpV1Api.registerPatientMpi({
        registeredBranchId: activeBranchId || undefined,
        firstName: regFirst.trim(),
        middleName: regMiddle.trim() || undefined,
        lastName: regLast.trim(),
        dateOfBirth: regDob,
        gender: regGender,
        bloodGroup: regBlood || undefined,
        phone: regPhone.trim() || undefined,
        email: regEmail.trim() || undefined,
        primaryPayerType: regPayerType,
        nationalId: regNationalId.trim() || undefined,
      });
      const created = res.data?.data as PatientMpi | undefined;
      setRegisterModal(false);
      setRegFirst('');
      setRegMiddle('');
      setRegLast('');
      setRegPhone('');
      setRegEmail('');
      setRegNationalId('');
      setBanner({
        tone: 'success',
        message: `Registered Global MPI Patient ${created?.mrn ?? ''}${regNationalId.trim() ? ' (National ID encrypted with AES-256-GCM)' : ''}.`,
      });
      await loadPatients();
      if (created) await loadPatientDetail(created.id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to register MPI patient.') });
    } finally {
      setSubmitting(false);
    }
  };

  const openEditModal = (p: PatientMpi) => {
    setEditFirst(p.firstName);
    setEditLast(p.lastName);
    setEditPhone(p.phone || '');
    setEditEmail(p.email || '');
    setEditBlood(p.bloodGroup || '');
    setEditPayerType(p.primaryPayerType || 'SELF');
    setEditNationalId('');
    setEditModal(true);
  };

  const handleUpdate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selected) return;
    setSubmitting(true);
    try {
      await erpV1Api.updatePatientMpi(selected.id, {
        firstName: editFirst.trim(),
        lastName: editLast.trim(),
        phone: editPhone.trim(),
        email: editEmail.trim() || undefined,
        bloodGroup: editBlood.trim() || undefined,
        primaryPayerType: editPayerType,
        nationalId: editNationalId.trim() || undefined,
      });
      setEditModal(false);
      setBanner({ tone: 'success', message: `Updated demographics for ${selected.mrn}.` });
      await Promise.all([loadPatients(), loadPatientDetail(selected.id)]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to update patient.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleMerge = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selected || !mergeTarget) return;
    setSubmitting(true);
    try {
      await erpV1Api.mergePatientMpi(selected.id, mergeTarget.id);
      setMergeModal(false);
      setMergeTarget(null);
      setBanner({ tone: 'success', message: `Merged ${selected.mrn} into ${mergeTarget.mrn} (allergies consolidated).` });
      await Promise.all([loadPatients(), loadPatientDetail(mergeTarget.id)]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to merge duplicate patient.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleArchive = async (p: PatientMpi) => {
    try {
      await erpV1Api.softDeletePatientMpi(p.id);
      setSelected(null);
      setAllergies([]);
      setConsents([]);
      setBanner({ tone: 'warning', message: `Archived (soft-deleted) ${p.mrn} with audit trail.` });
      await loadPatients();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to archive patient.') });
    }
  };

  const handleAddAllergy = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selected) return;
    setSubmitting(true);
    try {
      await erpV1Api.addPatientAllergy(selected.id, {
        allergenType: allType,
        substanceName: allSubstance.trim(),
        severity: allSeverity,
        reaction: allReaction.trim() || undefined,
      });
      setAllergyModal(false);
      setAllSubstance('');
      setAllReaction('');
      setBanner({ tone: 'success', message: 'Allergy recorded on Global MPI (active in Clinical e-Rx & Pharmacy checks).' });
      await loadPatientDetail(selected.id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to add allergy.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleRemoveAllergy = async (allergyId: string) => {
    if (!selected) return;
    try {
      await erpV1Api.removePatientAllergy(selected.id, allergyId);
      setBanner({ tone: 'success', message: 'Allergy archived.' });
      await loadPatientDetail(selected.id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to remove allergy.') });
    }
  };

  const handleRecordConsent = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selected) return;
    setSubmitting(true);
    try {
      await erpV1Api.recordPatientConsent(selected.id, {
        branchId: activeBranchId || undefined,
        consentType: conType,
        signedByName: conSignedBy.trim(),
        documentUrl: conDocUrl.trim() || undefined,
      });
      setConsentModal(false);
      setConSignedBy('');
      setConDocUrl('');
      setBanner({ tone: 'success', message: 'Signed patient consent recorded.' });
      await loadPatientDetail(selected.id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to record consent.') });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="Enterprise Patient MPI Registry"
        subtitle="Organization-wide Master Patient Index (Global MRN), AES-256-GCM encrypted National IDs, duplicate merge, allergies, and consents"
        actions={
          <>
            <button
              type="button"
              onClick={() => void loadPatients()}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-700 text-secondary-700 dark:text-slate-200 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
              Refresh
            </button>
            {canCreate && (
              <button
                type="button"
                onClick={() => setRegisterModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <UserPlus className="w-3.5 h-3.5" />
                Register MPI Patient
              </button>
            )}
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard label="Global MPI Patients" value={totalCount} sublabel="Shared across all branches" icon={Users} tone="teal" />
        <KpiCard label="Selected MRN" value={selected?.mrn || 'None'} sublabel={selected ? `${selected.firstName} ${selected.lastName}` : 'Click a patient row'} icon={Lock} tone="blue" />
        <KpiCard label="Active Allergies" value={selected ? allergies.length : '—'} sublabel="Checked at e-Rx & Pharmacy" icon={ShieldAlert} tone={allergies.some((a) => a.severity === 'SEVERE') ? 'red' : 'amber'} />
        <KpiCard label="Signed Consents" value={selected ? consents.length : '—'} sublabel="HIPAA / Surgical / Data" icon={FileCheck2} tone="emerald" />
      </div>

      {/* Search & Exact MRN Lookup */}
      <div className="glass-card rounded-2xl p-4 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3 flex-1 min-w-[240px]">
          <div className="relative flex-1 max-w-md">
            <Search className="w-4 h-4 text-secondary-400 absolute left-3 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Search MPI by MRN, name, phone, or email..."
              className="input-field w-full !pl-9 py-2 text-xs"
            />
          </div>
          <label className="inline-flex items-center gap-1.5 text-xs font-bold text-secondary-600 dark:text-slate-300 cursor-pointer">
            <input
              type="checkbox"
              checked={includeMerged}
              onChange={(e) => setIncludeMerged(e.target.checked)}
              className="rounded border-secondary-300"
            />
            Include Merged
          </label>
        </div>

        <form onSubmit={handleLookupMrn} className="flex items-center gap-2">
          <input
            type="text"
            value={mrnLookup}
            onChange={(e) => setMrnLookup(e.target.value)}
            placeholder="Exact MRN (e.g. HSP-2026-000001)"
            className="input-field py-2 text-xs font-mono w-56"
          />
          <button
            type="submit"
            className="px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white cursor-pointer"
          >
            Lookup MRN
          </button>
        </form>
      </div>

      <div className="grid grid-cols-1 xl:grid-cols-12 gap-6">
        {/* MPI Directory */}
        <div className="xl:col-span-7 glass-card rounded-2xl p-5 overflow-x-auto">
          <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-4">
            Global Master Patient Index ({patients.length})
          </h3>
          <table className="w-full text-xs">
            <thead>
              <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                <th className="py-2 pr-3">MRN</th>
                <th className="py-2 pr-3">Patient</th>
                <th className="py-2 pr-3">DOB / Gender</th>
                <th className="py-2 pr-3">Payer</th>
                <th className="py-2">Status</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
              {patients.length === 0 ? (
                <tr>
                  <td colSpan={5} className="py-10 text-center text-secondary-400">
                    No Global MPI patients registered yet. Click &ldquo;Register MPI Patient&rdquo; above to create the first Global MRN.
                  </td>
                </tr>
              ) : (
                patients.map((p) => {
                  const isSel = selected?.id === p.id;
                  return (
                    <tr
                      key={p.id}
                      onClick={() => void loadPatientDetail(p.id)}
                      className={`cursor-pointer transition-colors ${
                        isSel
                          ? 'bg-primary-50/70 dark:bg-primary-950/30'
                          : 'hover:bg-secondary-50/70 dark:hover:bg-slate-800/40'
                      }`}
                    >
                      <td className="py-2.5 pr-3 font-mono font-black text-primary-600 dark:text-primary-400 whitespace-nowrap">
                        {p.mrn}
                      </td>
                      <td className="py-2.5 pr-3">
                        <p className="font-bold text-secondary-900 dark:text-white">
                          {p.firstName} {p.middleName ? `${p.middleName} ` : ''}{p.lastName}
                        </p>
                        <p className="text-[11px] text-secondary-400">{p.phone || p.email || '—'}</p>
                      </td>
                      <td className="py-2.5 pr-3 whitespace-nowrap">
                        {p.dateOfBirth} · {p.gender} {p.bloodGroup ? `· ${p.bloodGroup}` : ''}
                      </td>
                      <td className="py-2.5 pr-3"><StatusBadge status={p.primaryPayerType} /></td>
                      <td className="py-2.5">
                        <StatusBadge status={p.isMerged ? 'VOID' : p.isDeceased ? 'CRITICAL' : 'ACTIVE'} />
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>

        {/* Selected Patient Detail Panel */}
        <div className="xl:col-span-5 glass-card rounded-2xl p-5">
          {!selected ? (
            <div className="py-16 text-center text-xs text-secondary-400">
              Select a patient from the Global MPI table or look up an MRN to manage demographics, allergies, consents, or duplicate merges.
            </div>
          ) : (
            <div className="space-y-4">
              <div className="flex items-start justify-between gap-3">
                <div>
                  <span className="font-mono text-xs font-black text-primary-600 dark:text-primary-400">
                    {selected.mrn}
                  </span>
                  <h3 className="text-lg font-black text-secondary-900 dark:text-white">
                    {selected.firstName} {selected.lastName}
                  </h3>
                  <p className="text-xs text-secondary-500">
                    DOB {selected.dateOfBirth} · {selected.gender} · Blood {selected.bloodGroup || 'Unknown'}
                  </p>
                </div>
                <StatusBadge status={selected.isMerged ? 'VOID' : 'ACTIVE'} />
              </div>

              <TabBar
                active={detailTab}
                onChange={setDetailTab}
                tabs={[
                  { id: 'demographics', label: 'Demographics & Merge' },
                  { id: 'allergies', label: `Allergies (${allergies.length})`, badge: allergies.filter((a) => a.severity === 'SEVERE').length },
                  { id: 'consents', label: `Consents (${consents.length})` },
                ]}
              />

              {detailTab === 'demographics' && (
                <div className="space-y-4">
                  <div className="grid grid-cols-2 gap-3 text-xs">
                    <div className="p-3 rounded-xl bg-secondary-50/70 dark:bg-slate-900/50">
                      <p className="text-[10px] uppercase font-bold text-secondary-400">Phone</p>
                      <p className="font-bold mt-0.5">{selected.phone || '—'}</p>
                    </div>
                    <div className="p-3 rounded-xl bg-secondary-50/70 dark:bg-slate-900/50">
                      <p className="text-[10px] uppercase font-bold text-secondary-400">Email</p>
                      <p className="font-bold mt-0.5 truncate">{selected.email || '—'}</p>
                    </div>
                    <div className="p-3 rounded-xl bg-secondary-50/70 dark:bg-slate-900/50">
                      <p className="text-[10px] uppercase font-bold text-secondary-400">Primary Payer</p>
                      <p className="font-bold mt-0.5">{selected.primaryPayerType}</p>
                    </div>
                    <div className="p-3 rounded-xl bg-secondary-50/70 dark:bg-slate-900/50">
                      <p className="text-[10px] uppercase font-bold text-secondary-400">PII Protection</p>
                      <p className="font-bold text-emerald-600 dark:text-emerald-400 mt-0.5">AES-256-GCM Encrypted</p>
                    </div>
                  </div>

                  <div className="flex flex-wrap gap-2 pt-2">
                    {canUpdate && !selected.isMerged && (
                      <button
                        type="button"
                        onClick={() => openEditModal(selected)}
                        className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-primary-600 text-white cursor-pointer"
                      >
                        <Pencil className="w-3.5 h-3.5" /> Edit Demographics
                      </button>
                    )}
                    {canMerge && !selected.isMerged && (
                      <>
                        <button
                          type="button"
                          onClick={() => setMergeModal(true)}
                          className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-amber-600 text-white cursor-pointer"
                        >
                          <GitMerge className="w-3.5 h-3.5" /> Merge Duplicate
                        </button>
                        <button
                          type="button"
                          onClick={() => void handleArchive(selected)}
                          className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-red-600 text-white cursor-pointer"
                        >
                          <Archive className="w-3.5 h-3.5" /> Archive
                        </button>
                      </>
                    )}
                  </div>
                </div>
              )}

              {detailTab === 'allergies' && (
                <div className="space-y-3">
                  {canManageAllergy && (
                    <button
                      type="button"
                      onClick={() => setAllergyModal(true)}
                      className="inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-xl text-xs font-bold bg-red-600 text-white cursor-pointer"
                    >
                      <Plus className="w-3.5 h-3.5" /> Record Allergy
                    </button>
                  )}
                  {allergies.length === 0 ? (
                    <p className="text-xs text-secondary-400 py-4">No known active allergies recorded (NKDA).</p>
                  ) : (
                    allergies.map((al) => (
                      <div key={al.id} className="p-3 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex items-center justify-between gap-3">
                        <div className="text-xs">
                          <div className="flex items-center gap-2">
                            <AlertTriangle className="w-3.5 h-3.5 text-red-500" />
                            <span className="font-black text-secondary-900 dark:text-white">{al.substanceName}</span>
                            <StatusBadge status={al.severity} />
                          </div>
                          <p className="text-[11px] text-secondary-500 mt-0.5">
                            {al.allergenType}{al.reaction ? ` · ${al.reaction}` : ''}
                          </p>
                        </div>
                        {canManageAllergy && (
                          <button
                            type="button"
                            onClick={() => void handleRemoveAllergy(al.id)}
                            className="p-1.5 rounded-lg text-red-500 hover:bg-red-50 dark:hover:bg-red-950/40 cursor-pointer"
                            title="Archive allergy"
                          >
                            <Trash2 className="w-3.5 h-3.5" />
                          </button>
                        )}
                      </div>
                    ))
                  )}
                </div>
              )}

              {detailTab === 'consents' && (
                <div className="space-y-3">
                  {canManageConsent && (
                    <button
                      type="button"
                      onClick={() => {
                        setConSignedBy(`${selected.firstName} ${selected.lastName}`);
                        setConsentModal(true);
                      }}
                      className="inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-xl text-xs font-bold bg-emerald-600 text-white cursor-pointer"
                    >
                      <Plus className="w-3.5 h-3.5" /> Record Signed Consent
                    </button>
                  )}
                  {consents.length === 0 ? (
                    <p className="text-xs text-secondary-400 py-4">No consents recorded for this patient yet.</p>
                  ) : (
                    consents.map((c) => (
                      <div key={c.id} className="p-3 rounded-xl border border-secondary-200/70 dark:border-slate-800 text-xs">
                        <div className="flex items-center justify-between">
                          <StatusBadge status={c.consentType} />
                          <span className="text-[11px] text-secondary-400">
                            {new Date(c.signedAtUtc).toLocaleDateString()}
                          </span>
                        </div>
                        <p className="font-bold text-secondary-900 dark:text-white mt-1.5">
                          Signed by: {c.signedByName}
                        </p>
                        {c.documentUrl && (
                          <a href={c.documentUrl} target="_blank" rel="noreferrer" className="text-[11px] text-primary-600 hover:underline">
                            View Consent Document
                          </a>
                        )}
                      </div>
                    ))
                  )}
                </div>
              )}
            </div>
          )}
        </div>
      </div>

      {/* Register MPI Patient Modal */}
      <ErpModal open={registerModal} title="Register Enterprise MPI Patient" onClose={() => setRegisterModal(false)}>
        <form onSubmit={handleRegister} className="space-y-3.5">
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">First Name</label>
              <input value={regFirst} onChange={(e) => setRegFirst(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Middle</label>
              <input value={regMiddle} onChange={(e) => setRegMiddle(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Last Name</label>
              <input value={regLast} onChange={(e) => setRegLast(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Date of Birth</label>
              <input type="date" value={regDob} onChange={(e) => setRegDob(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Gender</label>
              <select value={regGender} onChange={(e) => setRegGender(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="Female">Female</option>
                <option value="Male">Male</option>
                <option value="Other">Other</option>
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Blood Group</label>
              <select value={regBlood} onChange={(e) => setRegBlood(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="O+">O+</option>
                <option value="O-">O-</option>
                <option value="A+">A+</option>
                <option value="A-">A-</option>
                <option value="B+">B+</option>
                <option value="B-">B-</option>
                <option value="AB+">AB+</option>
                <option value="AB-">AB-</option>
              </select>
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Phone</label>
              <input value={regPhone} onChange={(e) => setRegPhone(e.target.value)} placeholder="+1-555-0199" className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Email</label>
              <input type="email" value={regEmail} onChange={(e) => setRegEmail(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Primary Payer Type</label>
              <select value={regPayerType} onChange={(e) => setRegPayerType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="SELF">SELF PAY</option>
                <option value="INSURANCE">INSURANCE</option>
                <option value="CORPORATE">CORPORATE</option>
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">National ID (AES-256-GCM)</label>
              <input value={regNationalId} onChange={(e) => setRegNationalId(e.target.value)} placeholder="Encrypted at rest" className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Register Patient &amp; Generate Global MRN
          </button>
        </form>
      </ErpModal>

      {/* Edit Demographics Modal */}
      <ErpModal open={editModal} title={`Edit Demographics — ${selected?.mrn ?? ''}`} onClose={() => setEditModal(false)}>
        <form onSubmit={handleUpdate} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">First Name</label>
              <input value={editFirst} onChange={(e) => setEditFirst(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Last Name</label>
              <input value={editLast} onChange={(e) => setEditLast(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Phone</label>
              <input value={editPhone} onChange={(e) => setEditPhone(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Email</label>
              <input type="email" value={editEmail} onChange={(e) => setEditEmail(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Blood Group</label>
              <input value={editBlood} onChange={(e) => setEditBlood(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Payer Type</label>
              <select value={editPayerType} onChange={(e) => setEditPayerType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="SELF">SELF</option>
                <option value="INSURANCE">INSURANCE</option>
                <option value="CORPORATE">CORPORATE</option>
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">New National ID</label>
              <input value={editNationalId} onChange={(e) => setEditNationalId(e.target.value)} placeholder="Optional" className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Save Changes
          </button>
        </form>
      </ErpModal>

      {/* Merge Duplicate Modal */}
      <ErpModal open={mergeModal} title={`Merge ${selected?.mrn ?? ''} Into Master Record`} onClose={() => setMergeModal(false)}>
        <form onSubmit={handleMerge} className="space-y-4">
          <p className="text-xs text-secondary-500">
            Active allergies from <strong>{selected?.mrn}</strong> will be consolidated into the surviving target MPI patient, and <strong>{selected?.mrn}</strong> will be marked merged.
          </p>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Target Surviving Patient</label>
            <PatientMpiPicker selected={mergeTarget} onSelect={setMergeTarget} />
          </div>
          <button type="submit" disabled={submitting || !mergeTarget} className="w-full py-2.5 rounded-xl text-xs font-black bg-amber-600 text-white cursor-pointer disabled:opacity-50">
            Confirm Duplicate Merge
          </button>
        </form>
      </ErpModal>

      {/* Add Allergy Modal */}
      <ErpModal open={allergyModal} title="Record Patient Allergy" onClose={() => setAllergyModal(false)}>
        <form onSubmit={handleAddAllergy} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Allergen Type</label>
              <select value={allType} onChange={(e) => setAllType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="DRUG">DRUG</option>
                <option value="FOOD">FOOD</option>
                <option value="ENVIRONMENTAL">ENVIRONMENTAL</option>
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Severity</label>
              <select value={allSeverity} onChange={(e) => setAllSeverity(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="SEVERE">SEVERE</option>
                <option value="MODERATE">MODERATE</option>
                <option value="MILD">MILD</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Substance Name</label>
            <input value={allSubstance} onChange={(e) => setAllSubstance(e.target.value)} placeholder="e.g. Penicillin / Amoxicillin" className="input-field w-full py-2 text-xs" required />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Clinical Reaction</label>
            <input value={allReaction} onChange={(e) => setAllReaction(e.target.value)} placeholder="e.g. Anaphylaxis / Urticaria" className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-red-600 text-white cursor-pointer disabled:opacity-50">
            Save Allergy
          </button>
        </form>
      </ErpModal>

      {/* Record Consent Modal */}
      <ErpModal open={consentModal} title="Record Signed Patient Consent" onClose={() => setConsentModal(false)}>
        <form onSubmit={handleRecordConsent} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Consent Type</label>
            <select value={conType} onChange={(e) => setConType(e.target.value)} className="input-field w-full py-2 text-xs">
              <option value="GENERAL_TREATMENT">GENERAL TREATMENT</option>
              <option value="SURGERY">SURGERY / PROCEDURE</option>
              <option value="DATA_SHARING">FHIR / DATA SHARING</option>
              <option value="TELEHEALTH">TELEHEALTH</option>
            </select>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Signed By (Patient / Guardian)</label>
            <input value={conSignedBy} onChange={(e) => setConSignedBy(e.target.value)} className="input-field w-full py-2 text-xs" required />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Signed Document URL (Optional)</label>
            <input value={conDocUrl} onChange={(e) => setConDocUrl(e.target.value)} placeholder="https://..." className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-emerald-600 text-white cursor-pointer disabled:opacity-50">
            Record Consent
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

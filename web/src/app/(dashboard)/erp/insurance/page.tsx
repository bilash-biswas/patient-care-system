'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  Building,
  CheckCircle2,
  ClipboardCheck,
  FilePlus2,
  Plus,
  RefreshCw,
  ShieldPlus,
  Wallet,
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
  newIdempotencyKey,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface InsurancePayer {
  id: string;
  payerCode: string;
  name: string;
  payerType: string;
  defaultCoPayPct: number;
  claimSubmissionDays: number;
  contactEmail?: string | null;
  isActive: boolean;
}

interface PatientPolicy {
  id: string;
  patientId: string;
  payerId: string;
  payerName: string;
  policyNumber: string;
  memberId: string;
  groupNumber?: string | null;
  coverageLimit: number;
  coPayPct: number;
  effectiveFrom: string;
  effectiveTo: string;
  isPrimary: boolean;
}

interface PreAuthorization {
  id: string;
  preAuthNumber: string;
  patientId: string;
  policyId: string;
  procedureSummary: string;
  estimatedAmount: number;
  approvedAmount?: number | null;
  status: string;
  externalAuthCode?: string | null;
  decisionNotes?: string | null;
}

interface InsuranceClaim {
  id: string;
  claimNumber: string;
  patientId: string;
  policyId: string;
  payerId: string;
  invoiceId: string;
  primaryIcd10Code?: string | null;
  claimedAmount: number;
  patientCoPayAmount: number;
  approvedAmount: number;
  settledAmount: number;
  writeOffAmount: number;
  status: string;
  remittanceRef?: string | null;
  denialReason?: string | null;
  glJournalEntryId?: string | null;
  submittedAtUtc: string;
}

interface ErpInvoiceLite {
  id: string;
  invoiceNumber: string;
  totalAmount: number;
  status: string;
}

const todayIso = () => new Date().toISOString().slice(0, 10);
const nextYearIso = () => {
  const d = new Date();
  d.setUTCFullYear(d.getUTCFullYear() + 1);
  return d.toISOString().slice(0, 10);
};
const fmtMoney = (n: number) =>
  `$${n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function InsuranceTpaWorkspacePage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canManagePayers = useErpPermission('insurance.payer.manage');
  const canManagePolicies = useErpPermission('insurance.policy.manage');
  const canManagePreAuth = useErpPermission('insurance.preauth.manage');
  const canSubmitClaims = useErpPermission('insurance.claim.submit');
  const canSettleClaims = useErpPermission('insurance.claim.settle');

  const [tab, setTab] = useState<'claims' | 'policies' | 'payers'>('claims');
  const [loading, setLoading] = useState(true);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const [payers, setPayers] = useState<InsurancePayer[]>([]);
  const [claims, setClaims] = useState<InsuranceClaim[]>([]);
  const [claimStatusFilter, setClaimStatusFilter] = useState('');

  // Patient policies & Pre-Auths
  const [selectedPatient, setSelectedPatient] = useState<PickedPatient | null>(null);
  const [patientPolicies, setPatientPolicies] = useState<PatientPolicy[]>([]);
  const [sessionPreAuths, setSessionPreAuths] = useState<PreAuthorization[]>([]);

  // Payer Modal
  const [payerModal, setPayerModal] = useState(false);
  const [payerCode, setPayerCode] = useState('');
  const [payerName, setPayerName] = useState('');
  const [payerType, setPayerType] = useState('INSURER');
  const [defaultCoPayPct, setDefaultCoPayPct] = useState('15');
  const [claimDays, setClaimDays] = useState('90');
  const [payerEmail, setPayerEmail] = useState('');

  // Policy Modal
  const [policyModal, setPolicyModal] = useState(false);
  const [policyPayerId, setPolicyPayerId] = useState('');
  const [policyNumber, setPolicyNumber] = useState('');
  const [memberId, setMemberId] = useState('');
  const [coverageLimit, setCoverageLimit] = useState('100000');
  const [coPayPct, setCoPayPct] = useState('15');
  const [effectiveFrom, setEffectiveFrom] = useState(todayIso());
  const [effectiveTo, setEffectiveTo] = useState(nextYearIso());

  // Pre-Auth Modal
  const [preAuthModal, setPreAuthModal] = useState(false);
  const [paPolicyId, setPaPolicyId] = useState('');
  const [paProcedure, setPaProcedure] = useState('');
  const [paEstimated, setPaEstimated] = useState('2500');

  // Submit Claim Modal
  const [claimModal, setClaimModal] = useState(false);
  const [claimPatient, setClaimPatient] = useState<PickedPatient | null>(null);
  const [claimPatientPolicies, setClaimPatientPolicies] = useState<PatientPolicy[]>([]);
  const [claimPatientInvoices, setClaimPatientInvoices] = useState<ErpInvoiceLite[]>([]);
  const [claimPolicyId, setClaimPolicyId] = useState('');
  const [claimInvoiceId, setClaimInvoiceId] = useState('');
  const [claimIcd10, setClaimIcd10] = useState('J18.9');
  const [claimTotal, setClaimTotal] = useState('500');

  // Settle Claim Modal
  const [settleTarget, setSettleTarget] = useState<InsuranceClaim | null>(null);
  const [settleApproved, setSettleApproved] = useState('');
  const [settlePaid, setSettlePaid] = useState('');
  const [settleWriteOff, setSettleWriteOff] = useState('0');
  const [settleRef, setSettleRef] = useState('');
  const [settleDenial, setSettleDenial] = useState('');

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [payerRes, claimRes] = await Promise.all([
        erpV1Api.getInsurancePayers(),
        erpV1Api.getInsuranceClaims({ status: claimStatusFilter || undefined, page: 1, pageSize: 50 }),
      ]);
      const loadedPayers = (payerRes.data?.data ?? []) as InsurancePayer[];
      setPayers(loadedPayers);
      setClaims((claimRes.data?.data?.items ?? []) as InsuranceClaim[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load Insurance & TPA workspace.') });
    } finally {
      setLoading(false);
    }
  }, [claimStatusFilter]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData, activeBranchId]);

  const loadPatientPolicies = useCallback(async (patientId: string) => {
    try {
      const res = await erpV1Api.getPatientPolicies(patientId);
      setPatientPolicies((res.data?.data ?? []) as PatientPolicy[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load patient policies.') });
    }
  }, []);

  const handleSelectPolicyPatient = (p: PickedPatient | null) => {
    setSelectedPatient(p);
    if (p) {
      void loadPatientPolicies(p.id);
    } else {
      setPatientPolicies([]);
    }
  };

  const handleSelectClaimPatient = async (p: PickedPatient | null) => {
    setClaimPatient(p);
    setClaimPolicyId('');
    setClaimInvoiceId('');
    if (!p) {
      setClaimPatientPolicies([]);
      setClaimPatientInvoices([]);
      return;
    }
    try {
      const [polRes, invRes] = await Promise.all([
        erpV1Api.getPatientPolicies(p.id),
        erpV1Api.getErpInvoices({ patientId: p.id, pageSize: 20 }),
      ]);
      const pols = (polRes.data?.data ?? []) as PatientPolicy[];
      const invs = (invRes.data?.data?.items ?? []) as ErpInvoiceLite[];
      setClaimPatientPolicies(pols);
      setClaimPatientInvoices(invs);
      if (pols[0]) setClaimPolicyId(pols[0].id);
      if (invs[0]) {
        setClaimInvoiceId(invs[0].id);
        setClaimTotal(String(invs[0].totalAmount));
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load patient policies/invoices.') });
    }
  };

  const handleSavePayer = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.upsertInsurancePayer({
        payerCode: payerCode.trim(),
        name: payerName.trim(),
        payerType,
        defaultCoPayPct: parseFloat(defaultCoPayPct) || 0,
        claimSubmissionDays: parseInt(claimDays, 10) || 90,
        contactEmail: payerEmail.trim() || undefined,
      });
      setPayerModal(false);
      setPayerCode('');
      setPayerName('');
      setBanner({ tone: 'success', message: 'Insurance payer saved.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to save payer.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleCreatePolicy = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedPatient) return;
    setSubmitting(true);
    try {
      await erpV1Api.createPatientPolicy({
        patientId: selectedPatient.id,
        payerId: policyPayerId || payers[0]?.id,
        policyNumber: policyNumber.trim(),
        memberId: memberId.trim(),
        coverageLimit: parseFloat(coverageLimit) || 100000,
        coPayPct: parseFloat(coPayPct) || 10,
        effectiveFrom,
        effectiveTo,
        isPrimary: true,
      });
      setPolicyModal(false);
      setPolicyNumber('');
      setMemberId('');
      setBanner({ tone: 'success', message: 'Patient insurance policy linked.' });
      await loadPatientPolicies(selectedPatient.id);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to create patient policy.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleRequestPreAuth = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedPatient) return;
    setSubmitting(true);
    try {
      const res = await erpV1Api.requestPreAuth({
        branchId: activeBranchId || undefined,
        patientId: selectedPatient.id,
        policyId: paPolicyId || patientPolicies[0]?.id,
        procedureSummary: paProcedure.trim(),
        estimatedAmount: parseFloat(paEstimated) || 1000,
      });
      const created = res.data?.data as PreAuthorization | undefined;
      if (created) setSessionPreAuths((prev) => [created, ...prev]);
      setPreAuthModal(false);
      setPaProcedure('');
      setBanner({ tone: 'success', message: `Pre-authorization ${created?.preAuthNumber ?? ''} requested.` });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to request pre-authorization.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleDecidePreAuth = async (pa: PreAuthorization, status: 'APPROVED' | 'DENIED') => {
    try {
      const res = await erpV1Api.decidePreAuth(pa.id, {
        status,
        approvedAmount: status === 'APPROVED' ? pa.estimatedAmount : 0,
        externalAuthCode: status === 'APPROVED' ? newIdempotencyKey('TPA').slice(0, 12).toUpperCase() : undefined,
        decisionNotes: status === 'APPROVED' ? 'Approved per policy benefit schedule' : 'Excluded procedure',
      });
      const updated = res.data?.data as PreAuthorization | undefined;
      if (updated) {
        setSessionPreAuths((prev) => prev.map((x) => (x.id === updated.id ? updated : x)));
      }
      setBanner({ tone: 'success', message: `Pre-authorization ${pa.preAuthNumber} marked ${status}.` });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to decide pre-authorization.') });
    }
  };

  const handleSubmitClaim = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!claimPatient || !claimPolicyId || !claimInvoiceId) {
      setBanner({ tone: 'error', message: 'Select a patient, active policy, and invoice ID.' });
      return;
    }
    setSubmitting(true);
    try {
      await erpV1Api.submitInsuranceClaim({
        branchId: activeBranchId || undefined,
        patientId: claimPatient.id,
        policyId: claimPolicyId,
        invoiceId: claimInvoiceId.trim(),
        primaryIcd10Code: claimIcd10.trim() || undefined,
        totalInvoiceAmount: parseFloat(claimTotal) || 100,
      });
      setClaimModal(false);
      setBanner({ tone: 'success', message: 'Insurance claim submitted with automated co-pay split.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to submit insurance claim.') });
    } finally {
      setSubmitting(false);
    }
  };

  const openSettleModal = (claim: InsuranceClaim) => {
    setSettleTarget(claim);
    setSettleApproved(String(claim.claimedAmount));
    setSettlePaid(String(claim.claimedAmount));
    setSettleWriteOff('0');
    setSettleRef(newIdempotencyKey('ERA').slice(0, 12).toUpperCase());
    setSettleDenial('');
  };

  const handleSettleClaim = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!settleTarget) return;
    setSubmitting(true);
    try {
      const res = await erpV1Api.settleInsuranceClaim(settleTarget.id, {
        approvedAmount: parseFloat(settleApproved) || 0,
        settledAmount: parseFloat(settlePaid) || 0,
        writeOffAmount: parseFloat(settleWriteOff) || 0,
        remittanceRef: settleRef.trim() || undefined,
        denialReason: settleDenial.trim() || undefined,
      });
      const settled = res.data?.data as InsuranceClaim | undefined;
      setSettleTarget(null);
      setBanner({
        tone: 'success',
        message: `Claim ${settled?.claimNumber ?? ''} settled (${settled?.status ?? 'SETTLED'})${settled?.glJournalEntryId ? ` · Finance GL Journal linked` : ''}.`,
      });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to settle claim.') });
    } finally {
      setSubmitting(false);
    }
  };

  const totalClaimed = claims.reduce((sum, c) => sum + c.claimedAmount, 0);
  const totalSettled = claims.reduce((sum, c) => sum + c.settledAmount, 0);
  const openClaims = claims.filter((c) => c.status === 'SUBMITTED' || c.status === 'UNDER_REVIEW').length;

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="Insurance & TPA Claims"
        subtitle="Payer master, patient policy enrollment, pre-authorizations, co-pay split claims, and GL-linked remittance settlement"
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
            {canManagePayers && (
              <button
                type="button"
                onClick={() => setPayerModal(true)}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white cursor-pointer"
              >
                <Building className="w-3.5 h-3.5" />
                Add Payer
              </button>
            )}
            {canSubmitClaims && (
              <button
                type="button"
                onClick={() => setClaimModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <FilePlus2 className="w-3.5 h-3.5" />
                Submit Claim
              </button>
            )}
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard label="Active Payers / TPAs" value={payers.length} icon={ShieldPlus} tone="teal" />
        <KpiCard label="Open Claims" value={openClaims} sublabel={`${claims.length} total claims`} icon={ClipboardCheck} tone="amber" />
        <KpiCard label="Total Claimed" value={fmtMoney(totalClaimed)} icon={Wallet} tone="blue" />
        <KpiCard label="Total Settled" value={fmtMoney(totalSettled)} sublabel="Auto-posted to Finance GL" icon={CheckCircle2} tone="emerald" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'claims', label: `Claims & Settlement (${claims.length})` },
          { id: 'policies', label: 'Patient Policies & Pre-Auth' },
          { id: 'payers', label: `Payers / TPAs (${payers.length})` },
        ]}
      />

      {tab === 'claims' && (
        <div className="glass-card rounded-2xl p-5">
          <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white">Insurance Claims Ledger</h3>
            <select
              value={claimStatusFilter}
              onChange={(e) => setClaimStatusFilter(e.target.value)}
              className="input-field py-1.5 text-xs w-48"
            >
              <option value="">All Statuses</option>
              <option value="SUBMITTED">SUBMITTED</option>
              <option value="SETTLED">SETTLED</option>
              <option value="PARTIALLY_SETTLED">PARTIALLY SETTLED</option>
              <option value="DENIED">DENIED</option>
            </select>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead>
                <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                  <th className="py-2 pr-3">Claim #</th>
                  <th className="py-2 pr-3">ICD-10</th>
                  <th className="py-2 pr-3 text-right">Claimed</th>
                  <th className="py-2 pr-3 text-right">Co-Pay</th>
                  <th className="py-2 pr-3 text-right">Settled / W-Off</th>
                  <th className="py-2 pr-3">Status</th>
                  <th className="py-2 pr-3">GL Journal</th>
                  <th className="py-2 text-right">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
                {claims.length === 0 ? (
                  <tr>
                    <td colSpan={8} className="py-8 text-center text-secondary-400">
                      No insurance claims submitted yet.
                    </td>
                  </tr>
                ) : (
                  claims.map((c) => (
                    <tr key={c.id}>
                      <td className="py-2.5 pr-3">
                        <p className="font-mono font-black text-primary-600 dark:text-primary-400">{c.claimNumber}</p>
                        {c.remittanceRef && <p className="text-[10px] text-secondary-400">Ref: {c.remittanceRef}</p>}
                      </td>
                      <td className="py-2.5 pr-3 font-mono">{c.primaryIcd10Code || '—'}</td>
                      <td className="py-2.5 pr-3 text-right font-mono font-bold">{fmtMoney(c.claimedAmount)}</td>
                      <td className="py-2.5 pr-3 text-right font-mono text-secondary-500">{fmtMoney(c.patientCoPayAmount)}</td>
                      <td className="py-2.5 pr-3 text-right font-mono">
                        <span className="font-bold text-emerald-600 dark:text-emerald-400">{fmtMoney(c.settledAmount)}</span>
                        {c.writeOffAmount > 0 && (
                          <span className="block text-[10px] text-amber-600">W/O {fmtMoney(c.writeOffAmount)}</span>
                        )}
                      </td>
                      <td className="py-2.5 pr-3"><StatusBadge status={c.status} /></td>
                      <td className="py-2.5 pr-3 font-mono text-[11px] text-secondary-500">
                        {c.glJournalEntryId ? c.glJournalEntryId.slice(0, 8) : '—'}
                      </td>
                      <td className="py-2.5 text-right">
                        {canSettleClaims && c.status !== 'SETTLED' && c.status !== 'DENIED' && (
                          <button
                            type="button"
                            onClick={() => openSettleModal(c)}
                            className="px-3 py-1 rounded-lg text-[11px] font-bold bg-primary-600 text-white hover:bg-primary-700 cursor-pointer"
                          >
                            Settle
                          </button>
                        )}
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'policies' && (
        <div className="space-y-5">
          <div className="glass-card rounded-2xl p-5">
            <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 mb-4">
              <div className="w-full md:max-w-md">
                <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1.5">
                  Lookup Patient Policies (Global MPI)
                </label>
                <PatientMpiPicker selected={selectedPatient} onSelect={handleSelectPolicyPatient} />
              </div>
              {selectedPatient && (
                <div className="flex items-center gap-2">
                  {canManagePolicies && (
                    <button
                      type="button"
                      onClick={() => {
                        setPolicyPayerId(payers[0]?.id || '');
                        setPolicyModal(true);
                      }}
                      className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-primary-600 text-white cursor-pointer"
                    >
                      <Plus className="w-3.5 h-3.5" />
                      Link Policy
                    </button>
                  )}
                  {canManagePreAuth && patientPolicies.length > 0 && (
                    <button
                      type="button"
                      onClick={() => {
                        setPaPolicyId(patientPolicies[0].id);
                        setPreAuthModal(true);
                      }}
                      className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white cursor-pointer"
                    >
                      Request Pre-Auth
                    </button>
                  )}
                </div>
              )}
            </div>

            {selectedPatient ? (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                {patientPolicies.length === 0 ? (
                  <p className="text-xs text-secondary-400">No active policies found for this patient.</p>
                ) : (
                  patientPolicies.map((pol) => (
                    <div key={pol.id} className="p-4 rounded-xl border border-secondary-200/70 dark:border-slate-800 bg-secondary-50/40 dark:bg-slate-900/40">
                      <div className="flex items-center justify-between mb-2">
                        <span className="text-xs font-black text-secondary-900 dark:text-white">{pol.payerName}</span>
                        <StatusBadge status={pol.isPrimary ? 'ACTIVE' : 'DRAFT'} />
                      </div>
                      <p className="text-xs font-mono text-primary-600 dark:text-primary-400 font-bold">
                        Policy {pol.policyNumber} · Member {pol.memberId}
                      </p>
                      <p className="text-[11px] text-secondary-500 mt-1">
                        Coverage {fmtMoney(pol.coverageLimit)} · Co-Pay {pol.coPayPct}% · Valid {pol.effectiveFrom} to {pol.effectiveTo}
                      </p>
                    </div>
                  ))
                )}
              </div>
            ) : (
              <p className="text-xs text-secondary-400">Search and select a patient above to inspect policies or request pre-authorizations.</p>
            )}
          </div>

          {sessionPreAuths.length > 0 && (
            <div className="glass-card rounded-2xl p-5">
              <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-3">Recent Pre-Authorizations</h3>
              <div className="space-y-2.5">
                {sessionPreAuths.map((pa) => (
                  <div key={pa.id} className="p-3.5 rounded-xl border border-secondary-200/70 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3">
                    <div className="text-xs">
                      <p className="font-black text-secondary-900 dark:text-white">
                        <span className="font-mono text-primary-600 mr-2">{pa.preAuthNumber}</span>
                        {pa.procedureSummary}
                      </p>
                      <p className="text-secondary-500">
                        Estimated {fmtMoney(pa.estimatedAmount)}
                        {pa.approvedAmount !== undefined && pa.approvedAmount !== null && ` · Approved ${fmtMoney(pa.approvedAmount)}`}
                        {pa.externalAuthCode && ` · Auth #${pa.externalAuthCode}`}
                      </p>
                    </div>
                    <div className="flex items-center gap-2">
                      <StatusBadge status={pa.status} />
                      {pa.status === 'PENDING' && canManagePreAuth && (
                        <>
                          <button
                            type="button"
                            onClick={() => void handleDecidePreAuth(pa, 'APPROVED')}
                            className="px-2.5 py-1 rounded-lg text-[11px] font-bold bg-emerald-600 text-white cursor-pointer"
                          >
                            Approve
                          </button>
                          <button
                            type="button"
                            onClick={() => void handleDecidePreAuth(pa, 'DENIED')}
                            className="px-2.5 py-1 rounded-lg text-[11px] font-bold bg-red-600 text-white cursor-pointer"
                          >
                            Deny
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

      {tab === 'payers' && (
        <div className="glass-card rounded-2xl p-5 overflow-x-auto">
          <table className="w-full text-xs">
            <thead>
              <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                <th className="py-2">Code</th>
                <th className="py-2">Payer / TPA Name</th>
                <th className="py-2">Type</th>
                <th className="py-2 text-right">Default Co-Pay</th>
                <th className="py-2 text-right">Submission Window</th>
                <th className="py-2">Contact Email</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
              {payers.map((p) => (
                <tr key={p.id}>
                  <td className="py-2.5 font-mono font-black text-primary-600 dark:text-primary-400">{p.payerCode}</td>
                  <td className="py-2.5 font-bold text-secondary-900 dark:text-white">{p.name}</td>
                  <td className="py-2.5"><StatusBadge status={p.payerType} /></td>
                  <td className="py-2.5 text-right font-mono">{p.defaultCoPayPct}%</td>
                  <td className="py-2.5 text-right">{p.claimSubmissionDays} days</td>
                  <td className="py-2.5 text-secondary-500">{p.contactEmail || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* Payer Modal */}
      <ErpModal open={payerModal} title="Add / Update Insurance Payer" onClose={() => setPayerModal(false)}>
        <form onSubmit={handleSavePayer} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Payer Code</label>
              <input value={payerCode} onChange={(e) => setPayerCode(e.target.value)} placeholder="e.g. AETNA-01" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Type</label>
              <select value={payerType} onChange={(e) => setPayerType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="INSURER">INSURER</option>
                <option value="TPA">TPA</option>
                <option value="CORPORATE">CORPORATE</option>
                <option value="GOVERNMENT">GOVERNMENT</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Payer Name</label>
            <input value={payerName} onChange={(e) => setPayerName(e.target.value)} placeholder="Aetna Health Plan" className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Default Co-Pay %</label>
              <input type="number" min="0" max="100" value={defaultCoPayPct} onChange={(e) => setDefaultCoPayPct(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Submission Days</label>
              <input type="number" min="1" value={claimDays} onChange={(e) => setClaimDays(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Claims Email</label>
            <input type="email" value={payerEmail} onChange={(e) => setPayerEmail(e.target.value)} placeholder="claims@payer.example" className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Save Payer
          </button>
        </form>
      </ErpModal>

      {/* Link Policy Modal */}
      <ErpModal open={policyModal} title="Enroll Patient Insurance Policy" onClose={() => setPolicyModal(false)}>
        <form onSubmit={handleCreatePolicy} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Insurance Payer</label>
            <select value={policyPayerId} onChange={(e) => setPolicyPayerId(e.target.value)} className="input-field w-full py-2 text-xs" required>
              {payers.map((p) => (
                <option key={p.id} value={p.id}>{p.name} ({p.payerCode})</option>
              ))}
            </select>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Policy Number</label>
              <input value={policyNumber} onChange={(e) => setPolicyNumber(e.target.value)} placeholder="POL-99412" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Member ID</label>
              <input value={memberId} onChange={(e) => setMemberId(e.target.value)} placeholder="MEM-5501" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Coverage Limit ($)</label>
              <input type="number" min="1" value={coverageLimit} onChange={(e) => setCoverageLimit(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Co-Pay %</label>
              <input type="number" min="0" max="100" value={coPayPct} onChange={(e) => setCoPayPct(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Effective From</label>
              <input type="date" value={effectiveFrom} onChange={(e) => setEffectiveFrom(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Effective To</label>
              <input type="date" value={effectiveTo} onChange={(e) => setEffectiveTo(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Save Patient Policy
          </button>
        </form>
      </ErpModal>

      {/* Pre-Auth Modal */}
      <ErpModal open={preAuthModal} title="Request Pre-Authorization" onClose={() => setPreAuthModal(false)}>
        <form onSubmit={handleRequestPreAuth} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Policy</label>
            <select value={paPolicyId} onChange={(e) => setPaPolicyId(e.target.value)} className="input-field w-full py-2 text-xs" required>
              {patientPolicies.map((p) => (
                <option key={p.id} value={p.id}>{p.payerName} — {p.policyNumber}</option>
              ))}
            </select>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Procedure / Treatment Summary</label>
            <input value={paProcedure} onChange={(e) => setPaProcedure(e.target.value)} placeholder="e.g. Laparoscopic Appendectomy + 2-day IPD" className="input-field w-full py-2 text-xs" required />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Estimated Amount ($)</label>
            <input type="number" step="0.01" min="1" value={paEstimated} onChange={(e) => setPaEstimated(e.target.value)} className="input-field w-full py-2 text-xs" required />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Submit Pre-Authorization Request
          </button>
        </form>
      </ErpModal>

      {/* Submit Claim Modal */}
      <ErpModal open={claimModal} title="Submit Insurance Claim" onClose={() => setClaimModal(false)}>
        <form onSubmit={handleSubmitClaim} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Patient (MPI)</label>
            <PatientMpiPicker selected={claimPatient} onSelect={(p) => void handleSelectClaimPatient(p)} />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Active Policy</label>
            <select value={claimPolicyId} onChange={(e) => setClaimPolicyId(e.target.value)} className="input-field w-full py-2 text-xs" required>
              <option value="">Select patient policy...</option>
              {claimPatientPolicies.map((p) => (
                <option key={p.id} value={p.id}>{p.payerName} ({p.policyNumber} · Co-Pay {p.coPayPct}%)</option>
              ))}
            </select>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Invoice</label>
            {claimPatientInvoices.length > 0 ? (
              <select
                value={claimInvoiceId}
                onChange={(e) => {
                  setClaimInvoiceId(e.target.value);
                  const match = claimPatientInvoices.find((inv) => inv.id === e.target.value);
                  if (match) setClaimTotal(String(match.totalAmount));
                }}
                className="input-field w-full py-2 text-xs"
                required
              >
                {claimPatientInvoices.map((inv) => (
                  <option key={inv.id} value={inv.id}>
                    {inv.invoiceNumber} — {fmtMoney(inv.totalAmount)} ({inv.status})
                  </option>
                ))}
              </select>
            ) : (
              <input
                value={claimInvoiceId}
                onChange={(e) => setClaimInvoiceId(e.target.value)}
                placeholder="Paste Invoice GUID..."
                className="input-field w-full py-2 text-xs font-mono"
                required
              />
            )}
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Primary ICD-10</label>
              <input value={claimIcd10} onChange={(e) => setClaimIcd10(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Total Invoice Amount ($)</label>
              <input type="number" step="0.01" min="0.01" value={claimTotal} onChange={(e) => setClaimTotal(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Submit Claim
          </button>
        </form>
      </ErpModal>

      {/* Settle Claim Modal */}
      <ErpModal open={Boolean(settleTarget)} title={`Settle Claim ${settleTarget?.claimNumber ?? ''}`} onClose={() => setSettleTarget(null)}>
        <form onSubmit={handleSettleClaim} className="space-y-3.5">
          <div className="grid grid-cols-3 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Approved ($)</label>
              <input type="number" step="0.01" min="0" value={settleApproved} onChange={(e) => setSettleApproved(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Settled ($)</label>
              <input type="number" step="0.01" min="0" value={settlePaid} onChange={(e) => setSettlePaid(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Write-Off ($)</label>
              <input type="number" step="0.01" min="0" value={settleWriteOff} onChange={(e) => setSettleWriteOff(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Remittance Reference (ERA/EFT)</label>
            <input value={settleRef} onChange={(e) => setSettleRef(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Denial / Adjustment Notes</label>
            <input value={settleDenial} onChange={(e) => setSettleDenial(e.target.value)} placeholder="Optional if denied or partially settled" className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer disabled:opacity-50">
            Post Settlement &amp; Finance GL Entry
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

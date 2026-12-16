'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { Code2, Download, ShieldAlert, ShieldCheck } from 'lucide-react';
import { erpV1Api } from '@/core/api';
import {
  ErpPageHeader,
  InlineBanner,
  PatientMpiPicker,
  PickedPatient,
  StatusBadge,
  TabBar,
  extractApiError,
} from '@/presentation/components/erp/ErpPrimitives';

interface AuditRow {
  id: string;
  moduleName: string;
  entityName: string;
  entityId: string;
  action: string;
  occurredAtUtc: string;
}

interface PhiRow {
  id: string;
  patientId: string;
  resourceType: string;
  accessType: string;
  isBreakGlass: boolean;
  reason?: string | null;
  accessedAtUtc: string;
}

export default function FhirAndAuditPage() {
  const [tab, setTab] = useState<'fhir' | 'audit' | 'phi'>('fhir');
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [fhirJson, setFhirJson] = useState<string>('');
  const [auditLogs, setAuditLogs] = useState<AuditRow[]>([]);
  const [phiLogs, setPhiLogs] = useState<PhiRow[]>([]);
  const [breakGlassReason, setBreakGlassReason] = useState('');
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const loadCompliance = useCallback(async () => {
    try {
      const [audRes, phiRes] = await Promise.all([
        erpV1Api.getAuditLogs({ pageSize: 40 }).catch(() => ({ data: { data: { items: [] } } })),
        erpV1Api.getPhiAccessLogs({ pageSize: 40 }).catch(() => ({ data: { data: { items: [] } } })),
      ]);
      setAuditLogs((audRes.data?.data?.items ?? []) as AuditRow[]);
      setPhiLogs((phiRes.data?.data?.items ?? []) as PhiRow[]);
    } catch {
      // Handled gracefully per permission
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadCompliance();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadCompliance]);

  const fetchCapability = async () => {
    try {
      const res = await erpV1Api.getFhirMetadata();
      setFhirJson(JSON.stringify(res.data, null, 2));
      setBanner({ tone: 'success', message: 'Loaded HL7 FHIR R4 CapabilityStatement (v4.0.1).' });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const fetchEverything = async () => {
    if (!pickedPatient) {
      setBanner({ tone: 'warning', message: 'Select a patient first to export FHIR R4 $everything.' });
      return;
    }
    try {
      const res = await erpV1Api.getFhirPatientEverything(pickedPatient.id);
      setFhirJson(JSON.stringify(res.data, null, 2));
      setBanner({ tone: 'success', message: `Exported FHIR R4 $everything Bundle for ${pickedPatient.mrn} (PHI EXPORT logged).` });
      await loadCompliance();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const downloadFhirBundle = () => {
    if (!fhirJson) return;
    const blob = new Blob([fhirJson], { type: 'application/fhir+json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `${pickedPatient?.mrn || 'fhir-r4'}-bundle.json`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
  };

  return (
    <div>
      <ErpPageHeader
        title="HL7 FHIR R4 Interoperability & HIPAA Audit"
        subtitle="Standard application/fhir+json exchange ($everything), immutable change logs, PHI access & emergency Break-Glass"
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'fhir', label: 'FHIR R4 Inspector & Export' },
          { id: 'audit', label: `Immutable Audit Logs (${auditLogs.length})` },
          { id: 'phi', label: `PHI & Break-Glass Logs (${phiLogs.length})` },
        ]}
      />

      {tab === 'fhir' && (
        <div className="space-y-4">
          <div className="glass-card rounded-2xl p-5 space-y-4">
            <div className="grid grid-cols-1 md:grid-cols-12 gap-3 items-center">
              <div className="md:col-span-6">
                <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
              </div>
              <div className="md:col-span-6 flex items-center gap-2 flex-wrap">
                <button type="button" onClick={() => void fetchEverything()} className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer">
                  <Code2 className="w-4 h-4" /> Export $everything Bundle
                </button>
                <button type="button" onClick={() => void fetchCapability()} className="px-4 py-2 rounded-xl bg-secondary-800 text-white text-xs font-extrabold cursor-pointer">
                  CapabilityStatement
                </button>
                {fhirJson && (
                  <button type="button" onClick={downloadFhirBundle} className="px-3 py-2 rounded-xl bg-emerald-600 text-white text-xs font-bold inline-flex items-center gap-1 cursor-pointer">
                    <Download className="w-3.5 h-3.5" /> Save JSON
                  </button>
                )}
              </div>
            </div>
          </div>

          {fhirJson && (
            <pre className="glass-card rounded-2xl p-5 text-[11px] font-mono overflow-x-auto max-h-[540px] text-secondary-800 dark:text-emerald-300">
              {fhirJson}
            </pre>
          )}
        </div>
      )}

      {tab === 'audit' && (
        <div className="glass-card rounded-2xl overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
              <tr>
                <th className="px-4 py-3">Timestamp</th>
                <th className="px-4 py-3">Module</th>
                <th className="px-4 py-3">Entity</th>
                <th className="px-4 py-3">Action</th>
                <th className="px-4 py-3">Entity ID</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
              {auditLogs.map((l) => (
                <tr key={l.id}>
                  <td className="px-4 py-3">{new Date(l.occurredAtUtc).toLocaleString()}</td>
                  <td className="px-4 py-3 font-bold">{l.moduleName}</td>
                  <td className="px-4 py-3">{l.entityName}</td>
                  <td className="px-4 py-3"><StatusBadge status={l.action} /></td>
                  <td className="px-4 py-3 font-mono text-secondary-500">{l.entityId}</td>
                </tr>
              ))}
              {auditLogs.length === 0 && (
                <tr><td colSpan={5} className="px-4 py-8 text-center text-secondary-400">No audit entries recorded yet.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {tab === 'phi' && (
        <div className="space-y-4">
          <div className="glass-card rounded-2xl p-5 border-l-4 border-red-500 space-y-3">
            <h3 className="text-xs font-black uppercase text-red-600 flex items-center gap-1.5">
              <ShieldAlert className="w-4 h-4" /> Emergency Break-Glass PHI Override
            </h3>
            <div className="grid grid-cols-1 md:grid-cols-12 gap-3">
              <div className="md:col-span-5">
                <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
              </div>
              <input
                value={breakGlassReason}
                onChange={(e) => setBreakGlassReason(e.target.value)}
                placeholder="Mandatory clinical justification (e.g., Unconscious ER patient allergy check)"
                className="input-field py-2 text-xs md:col-span-5"
              />
              <button
                type="button"
                onClick={async () => {
                  if (!pickedPatient || breakGlassReason.trim().length < 5) {
                    setBanner({ tone: 'warning', message: 'Select patient and enter a clinical justification.' });
                    return;
                  }
                  try {
                    await erpV1Api.invokeBreakGlass({
                      patientId: pickedPatient.id,
                      resourceType: 'PatientChart',
                      resourceId: pickedPatient.id,
                      reason: breakGlassReason,
                    });
                    setBreakGlassReason('');
                    setBanner({ tone: 'warning', message: 'Break-Glass emergency PHI access recorded in immutable audit trail.' });
                    await loadCompliance();
                  } catch (err) {
                    setBanner({ tone: 'error', message: extractApiError(err) });
                  }
                }}
                className="md:col-span-2 py-2 rounded-xl bg-red-600 text-white text-xs font-extrabold cursor-pointer"
              >
                Invoke Break-Glass
              </button>
            </div>
          </div>

          <div className="glass-card rounded-2xl overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
                <tr>
                  <th className="px-4 py-3">Timestamp</th>
                  <th className="px-4 py-3">Resource</th>
                  <th className="px-4 py-3">Access Type</th>
                  <th className="px-4 py-3">Reason</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
                {phiLogs.map((p) => (
                  <tr key={p.id}>
                    <td className="px-4 py-3">{new Date(p.accessedAtUtc).toLocaleString()}</td>
                    <td className="px-4 py-3 font-bold flex items-center gap-1.5">
                      <ShieldCheck className="w-3.5 h-3.5 text-primary-500" /> {p.resourceType}
                    </td>
                    <td className="px-4 py-3"><StatusBadge status={p.isBreakGlass ? 'CRITICAL' : p.accessType} /></td>
                    <td className="px-4 py-3 text-secondary-500">{p.reason || 'Standard clinical access'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
}

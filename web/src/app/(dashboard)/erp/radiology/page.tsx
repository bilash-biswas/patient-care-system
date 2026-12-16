'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { ExternalLink, FileCheck2, Link2, Plus, RefreshCw, ScanLine } from 'lucide-react';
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

interface RadProcedure {
  id: string;
  procedureCode: string;
  name: string;
  modality: string;
  bodyPart: string;
  defaultPrice: number;
}

interface RadOrder {
  id: string;
  orderNumber: string;
  accessionNumber: string;
  procedureName: string;
  modality: string;
  priority: string;
  status: string;
  clinicalIndication?: string | null;
  study?: { studyInstanceUid: string; viewerUrl: string; seriesCount: number; instanceCount: number } | null;
  currentReport?: { findings: string; impression: string; isCriticalFinding: boolean; status: string; version: number } | null;
}

export default function RadiologyRisPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);
  const canManageCatalog = useErpPermission('radiology.catalog.manage');
  const canFinalize = useErpPermission('radiology.report.finalize');

  const [tab, setTab] = useState<'orders' | 'catalog'>('orders');
  const [procedures, setProcedures] = useState<RadProcedure[]>([]);
  const [orders, setOrders] = useState<RadOrder[]>([]);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [orderOpen, setOrderOpen] = useState(false);
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [procId, setProcId] = useState('');
  const [priority, setPriority] = useState('ROUTINE');
  const [indication, setIndication] = useState('');

  // DICOM Study modal
  const [studyOrder, setStudyOrder] = useState<RadOrder | null>(null);
  const [studyUid, setStudyUid] = useState('1.2.826.0.1.3680043.8.498.100001');

  // Report modal
  const [reportOrder, setReportOrder] = useState<RadOrder | null>(null);
  const [findings, setFindings] = useState('');
  const [impression, setImpression] = useState('');
  const [isCritical, setIsCritical] = useState(false);

  // Addendum modal
  const [addendumOrder, setAddendumOrder] = useState<RadOrder | null>(null);
  const [addFindings, setAddFindings] = useState('');
  const [addImpression, setAddImpression] = useState('');
  const [addCritical, setAddCritical] = useState(false);
  const [addReason, setAddReason] = useState('');

  // Upsert Procedure modal
  const [procModal, setProcModal] = useState(false);
  const [pCode, setPCode] = useState('');
  const [pName, setPName] = useState('');
  const [pModality, setPModality] = useState('CT');
  const [pBodyPart, setPBodyPart] = useState('CHEST');
  const [pCpt, setPCpt] = useState('');
  const [pPrice, setPPrice] = useState('250');
  const [pTat, setPTat] = useState('4');

  const loadAll = useCallback(async () => {
    try {
      const [pRes, oRes] = await Promise.all([
        erpV1Api.getRadiologyCatalog(),
        erpV1Api.getRadiologyOrders({ pageSize: 30 }),
      ]);
      const procs = (pRes.data?.data ?? []) as RadProcedure[];
      setProcedures(procs);
      if (procs.length > 0) setProcId((prev) => prev || procs[0].id);
      setOrders((oRes.data?.data?.items ?? []) as RadOrder[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load radiology RIS data.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadAll();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadAll]);

  const handleOrder = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient || !procId) return;
    try {
      const res = await erpV1Api.createRadiologyOrder({
        branchId: activeBranchId || undefined,
        patientId: pickedPatient.id,
        orderingDoctorId: user?.id,
        procedureId: procId,
        priority,
        clinicalIndication: indication,
      });
      setBanner({ tone: 'success', message: `Order ${res.data?.data?.orderNumber} (Accession ${res.data?.data?.accessionNumber}) created & billed.` });
      setOrderOpen(false);
      setPickedPatient(null);
      setIndication('');
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleAttachStudy = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!studyOrder) return;
    try {
      await erpV1Api.attachDicomStudy(studyOrder.id, {
        studyInstanceUid: studyUid,
        modality: studyOrder.modality,
        seriesCount: 2,
        instanceCount: 96,
      });
      setBanner({ tone: 'success', message: 'DICOM study linked with OHIF Viewer deep-link.' });
      setStudyOrder(null);
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveDraft = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reportOrder) return;
    try {
      await erpV1Api.saveRadiologyReportDraft(reportOrder.id, {
        findings,
        impression,
        isCriticalFinding: isCritical,
      });
      setBanner({ tone: 'success', message: 'Draft radiology report saved.' });
      setReportOrder(null);
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveAddendum = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!addendumOrder) return;
    try {
      await erpV1Api.addRadiologyReportAddendum(addendumOrder.id, {
        findings: addFindings,
        impression: addImpression,
        isCriticalFinding: addCritical,
        addendumReason: addReason,
      });
      setAddendumOrder(null);
      setAddReason('');
      setBanner({ tone: 'success', message: `Signed report addendum added to ${addendumOrder.orderNumber}.` });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleUpsertProcedure = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await erpV1Api.upsertRadiologyProcedure({
        procedureCode: pCode.trim(),
        name: pName.trim(),
        modality: pModality,
        bodyPart: pBodyPart.trim(),
        cptCode: pCpt.trim() || undefined,
        defaultPrice: Number(pPrice) || 65,
        turnaroundHours: Number(pTat) || 6,
      });
      setProcModal(false);
      setPCode('');
      setPName('');
      setPCpt('');
      setBanner({ tone: 'success', message: 'Imaging procedure saved to RIS catalog.' });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  return (
    <div>
      <ErpPageHeader
        title="Radiology RIS & Orthanc PACS"
        subtitle="DICOM Accession worklist, Orthanc StudyInstanceUID OHIF viewer links, critical-finding alerts & QuestPDF reports"
        actions={
          <>
            <button
              type="button"
              onClick={() => setOrderOpen(true)}
              className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <Plus className="w-4 h-4" /> New Imaging Order
            </button>
            <button type="button" onClick={() => void loadAll()} className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 cursor-pointer">
              <RefreshCw className="w-4 h-4" />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-3 gap-4 mb-6">
        <KpiCard label="Imaging Procedures" value={procedures.length} icon={ScanLine} tone="teal" />
        <KpiCard label="Total Orders" value={orders.length} icon={Link2} tone="blue" />
        <KpiCard label="Finalized Reports" value={orders.filter((o) => o.status === 'FINALIZED' || o.status === 'AMENDED').length} icon={FileCheck2} tone="emerald" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'orders', label: `DICOM Worklist (${orders.length})` },
          { id: 'catalog', label: `Imaging Catalog (${procedures.length})` },
        ]}
      />

      {tab === 'orders' && (
      <div className="space-y-4">
        {orders.map((o) => (
          <div key={o.id} className="glass-card rounded-2xl p-5 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <div className="flex items-center gap-2 flex-wrap">
                  <span className="text-base font-black text-secondary-900 dark:text-white">{o.orderNumber}</span>
                  <span className="text-xs font-mono text-primary-600">{o.accessionNumber}</span>
                  <StatusBadge status={o.modality} />
                  <StatusBadge status={o.priority} />
                  <StatusBadge status={o.status} />
                  {o.currentReport?.isCriticalFinding && <StatusBadge status="CRITICAL" />}
                </div>
                <p className="text-sm font-bold mt-1">{o.procedureName}</p>
                {o.clinicalIndication && <p className="text-xs text-secondary-500">Indication: {o.clinicalIndication}</p>}
              </div>

              <div className="flex items-center gap-2 flex-wrap">
                {!o.study ? (
                  <button
                    type="button"
                    onClick={() => setStudyOrder(o)}
                    className="px-3 py-1.5 rounded-lg bg-blue-600 text-white text-xs font-bold cursor-pointer"
                  >
                    Link DICOM Study
                  </button>
                ) : (
                  <a
                    href={o.study.viewerUrl}
                    target="_blank"
                    rel="noreferrer"
                    className="px-3 py-1.5 rounded-lg bg-indigo-600 text-white text-xs font-bold inline-flex items-center gap-1"
                  >
                    <ExternalLink className="w-3.5 h-3.5" /> Open OHIF Viewer
                  </a>
                )}

                {o.status !== 'FINALIZED' && (
                  <button
                    type="button"
                    onClick={() => {
                      setReportOrder(o);
                      setFindings(o.currentReport?.findings || '');
                      setImpression(o.currentReport?.impression || '');
                      setIsCritical(o.currentReport?.isCriticalFinding || false);
                    }}
                    className="px-3 py-1.5 rounded-lg bg-primary-600 text-white text-xs font-bold cursor-pointer"
                  >
                    Draft Report
                  </button>
                )}

                {o.currentReport && o.currentReport.status === 'DRAFT' && (
                  <button
                    type="button"
                    onClick={async () => {
                      await erpV1Api.finalizeRadiologyReport(o.id);
                      setBanner({ tone: 'success', message: `Report finalized for ${o.orderNumber}.` });
                      await loadAll();
                    }}
                    className="px-3 py-1.5 rounded-lg bg-emerald-600 text-white text-xs font-bold cursor-pointer"
                  >
                    Finalize & Sign
                  </button>
                )}

                {canFinalize && (o.status === 'FINALIZED' || o.status === 'AMENDED') && o.currentReport && (
                  <button
                    type="button"
                    onClick={() => {
                      setAddendumOrder(o);
                      setAddFindings(o.currentReport?.findings || '');
                      setAddImpression(o.currentReport?.impression || '');
                      setAddCritical(o.currentReport?.isCriticalFinding || false);
                    }}
                    className="px-3 py-1.5 rounded-lg bg-amber-600 text-white text-xs font-bold cursor-pointer"
                  >
                    Add Addendum
                  </button>
                )}

                {o.currentReport && (
                  <PdfActionButton
                    label="Report PDF"
                    fileName={`${o.orderNumber}-report.pdf`}
                    fetchPdf={() => erpV1Api.downloadRadiologyReportPdf(o.id)}
                  />
                )}
              </div>
            </div>

            {o.currentReport && (
              <div className="p-3.5 rounded-xl bg-secondary-50 dark:bg-slate-900/50 text-xs space-y-1">
                <p><strong>Findings:</strong> {o.currentReport.findings}</p>
                <p><strong>Impression:</strong> {o.currentReport.impression}</p>
              </div>
            )}
          </div>
        ))}
        {orders.length === 0 && (
          <div className="glass-card rounded-2xl p-10 text-center text-xs text-secondary-400">No radiology orders yet.</div>
        )}
      </div>
      )}

      {tab === 'catalog' && (
        <div className="space-y-4">
          {canManageCatalog && (
            <div className="flex justify-end">
              <button
                type="button"
                onClick={() => setProcModal(true)}
                className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" /> Add / Update Procedure
              </button>
            </div>
          )}
          <div className="glass-card rounded-2xl overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
                <tr>
                  <th className="px-4 py-3">Code</th>
                  <th className="px-4 py-3">Procedure Name</th>
                  <th className="px-4 py-3">Modality</th>
                  <th className="px-4 py-3">Body Part</th>
                  <th className="px-4 py-3 text-right">Price</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
                {procedures.map((p) => (
                  <tr key={p.id}>
                    <td className="px-4 py-3 font-mono font-bold text-primary-600">{p.procedureCode}</td>
                    <td className="px-4 py-3 font-bold">{p.name}</td>
                    <td className="px-4 py-3"><StatusBadge status={p.modality} /></td>
                    <td className="px-4 py-3">{p.bodyPart}</td>
                    <td className="px-4 py-3 text-right font-bold">${p.defaultPrice.toFixed(2)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <ErpModal open={orderOpen} title="Create Radiology Order" onClose={() => setOrderOpen(false)}>
        <form onSubmit={handleOrder} className="space-y-4">
          <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          <div className="grid grid-cols-2 gap-3">
            <select value={procId} onChange={(e) => setProcId(e.target.value)} className="input-field py-2 text-xs">
              {procedures.map((p) => (
                <option key={p.id} value={p.id}>[{p.modality}] {p.name} (${p.defaultPrice})</option>
              ))}
            </select>
            <select value={priority} onChange={(e) => setPriority(e.target.value)} className="input-field py-2 text-xs">
              <option value="ROUTINE">ROUTINE</option>
              <option value="URGENT">URGENT</option>
              <option value="STAT">STAT</option>
            </select>
          </div>
          <input value={indication} onChange={(e) => setIndication(e.target.value)} placeholder="Clinical Indication" className="input-field w-full py-2 text-xs" />
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Create Imaging Order & Post Billing
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!studyOrder} title={`Attach Orthanc DICOM Study — ${studyOrder?.accessionNumber}`} onClose={() => setStudyOrder(null)}>
        <form onSubmit={handleAttachStudy} className="space-y-4">
          <input value={studyUid} onChange={(e) => setStudyUid(e.target.value)} placeholder="DICOM StudyInstanceUID" className="input-field w-full py-2 text-xs font-mono" required />
          <button type="submit" className="w-full py-2.5 rounded-xl bg-blue-600 text-white text-xs font-extrabold cursor-pointer">
            Link DICOM Study & Generate OHIF URL
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!reportOrder} title={`Radiology Report — ${reportOrder?.orderNumber}`} onClose={() => setReportOrder(null)}>
        <form onSubmit={handleSaveDraft} className="space-y-3">
          <textarea value={findings} onChange={(e) => setFindings(e.target.value)} placeholder="Detailed Imaging Findings..." className="input-field w-full text-xs min-h-[90px]" required />
          <textarea value={impression} onChange={(e) => setImpression(e.target.value)} placeholder="Radiologist Impression..." className="input-field w-full text-xs min-h-[60px]" required />
          <label className="flex items-center gap-2 text-xs font-bold text-red-600">
            <input type="checkbox" checked={isCritical} onChange={(e) => setIsCritical(e.target.checked)} />
            Flag as CRITICAL FINDING (triggers real-time clinician alert on sign-off)
          </label>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Save Draft Report
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!addendumOrder} title={`Signed Report Addendum — ${addendumOrder?.orderNumber}`} onClose={() => setAddendumOrder(null)}>
        <form onSubmit={handleSaveAddendum} className="space-y-3">
          <input value={addReason} onChange={(e) => setAddReason(e.target.value)} placeholder="Reason for addendum (immutable audit trail)" className="input-field w-full py-2 text-xs" required />
          <textarea value={addFindings} onChange={(e) => setAddFindings(e.target.value)} placeholder="Updated Findings..." className="input-field w-full text-xs min-h-[85px]" required />
          <textarea value={addImpression} onChange={(e) => setAddImpression(e.target.value)} placeholder="Updated Impression..." className="input-field w-full text-xs min-h-[60px]" required />
          <label className="flex items-center gap-2 text-xs font-bold text-red-600">
            <input type="checkbox" checked={addCritical} onChange={(e) => setAddCritical(e.target.checked)} />
            Flag as CRITICAL FINDING
          </label>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-amber-600 text-white text-xs font-extrabold cursor-pointer">
            Sign Versioned Addendum
          </button>
        </form>
      </ErpModal>

      <ErpModal open={procModal} title="Add / Update Imaging Procedure" onClose={() => setProcModal(false)}>
        <form onSubmit={handleUpsertProcedure} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div><label className="block text-xs font-bold mb-1">Procedure Code</label><input value={pCode} onChange={(e) => setPCode(e.target.value)} placeholder="RAD-CT-ABD" className="input-field w-full py-2 text-xs font-mono" required /></div>
            <div><label className="block text-xs font-bold mb-1">Modality</label><select value={pModality} onChange={(e) => setPModality(e.target.value)} className="input-field w-full py-2 text-xs"><option value="DX">DX (X-Ray)</option><option value="CT">CT</option><option value="MR">MR (MRI)</option><option value="US">US (Ultrasound)</option><option value="MG">MG (Mammography)</option></select></div>
          </div>
          <div><label className="block text-xs font-bold mb-1">Procedure Name</label><input value={pName} onChange={(e) => setPName(e.target.value)} placeholder="CT Abdomen & Pelvis w/ Contrast" className="input-field w-full py-2 text-xs" required /></div>
          <div className="grid grid-cols-3 gap-2">
            <div><label className="block text-xs font-bold mb-1">Body Part</label><input value={pBodyPart} onChange={(e) => setPBodyPart(e.target.value)} className="input-field w-full py-2 text-xs" required /></div>
            <div><label className="block text-xs font-bold mb-1">Price ($)</label><input type="number" step="0.01" min="0" value={pPrice} onChange={(e) => setPPrice(e.target.value)} className="input-field w-full py-2 text-xs font-mono" /></div>
            <div><label className="block text-xs font-bold mb-1">TAT (Hours)</label><input type="number" min="1" value={pTat} onChange={(e) => setPTat(e.target.value)} className="input-field w-full py-2 text-xs" /></div>
          </div>
          <div><label className="block text-xs font-bold mb-1">CPT Code</label><input value={pCpt} onChange={(e) => setPCpt(e.target.value)} placeholder="74177" className="input-field w-full py-2 text-xs font-mono" /></div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Save Imaging Procedure
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

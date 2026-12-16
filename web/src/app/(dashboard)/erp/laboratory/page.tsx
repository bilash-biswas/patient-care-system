'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { CheckCircle2, FlaskConical, Plus, RefreshCw, TestTube2 } from 'lucide-react';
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

interface LabTestItem {
  id: string;
  testCode: string;
  name: string;
  department: string;
  sampleType: string;
  loincCode?: string | null;
  defaultPrice: number;
  unit: string;
}

interface LabResult {
  id: string;
  version: number;
  numericValue?: number | null;
  textValue?: string | null;
  unit: string;
  referenceRangeText: string;
  flag: string;
  isVerified: boolean;
}

interface LabOrder {
  id: string;
  orderNumber: string;
  patientId: string;
  priority: string;
  status: string;
  orderedAtUtc: string;
  items: { id: string; testCode: string; testName: string; unit: string; status: string; currentResult?: LabResult | null }[];
  samples: { id: string; barcode: string; sampleType: string; status: string }[];
}

export default function LaboratoryLisPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const { user } = useAppSelector((s) => s.auth);
  const canManageCatalog = useErpPermission('lab.catalog.manage');

  const [tab, setTab] = useState<'orders' | 'catalog'>('orders');
  const [catalog, setCatalog] = useState<LabTestItem[]>([]);
  const [orders, setOrders] = useState<LabOrder[]>([]);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [orderOpen, setOrderOpen] = useState(false);
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [selectedTestIds, setSelectedTestIds] = useState<string[]>([]);
  const [priority, setPriority] = useState('ROUTINE');
  const [indication, setIndication] = useState('');

  // Result entry modal
  const [resultTarget, setResultTarget] = useState<{ itemId: string; testName: string; unit: string; isAmend: boolean } | null>(null);
  const [resultVal, setResultVal] = useState('');
  const [amendReason, setAmendReason] = useState('');

  // Add / Edit LOINC Catalog Test modal
  const [catModal, setCatModal] = useState(false);
  const [cCode, setCCode] = useState('');
  const [cName, setCName] = useState('');
  const [cDept, setCDept] = useState('BIOCHEMISTRY');
  const [cSample, setCSample] = useState('BLOOD');
  const [cLoinc, setCLoinc] = useState('');
  const [cUnit, setCUnit] = useState('mg/dL');
  const [cPrice, setCPrice] = useState('35');
  const [cTat, setCTat] = useState('6');
  const [cNormLow, setCNormLow] = useState('');
  const [cNormHigh, setCNormHigh] = useState('');
  const [cCritLow, setCCritLow] = useState('');
  const [cCritHigh, setCCritHigh] = useState('');

  const loadData = useCallback(async () => {
    try {
      const [catRes, ordRes] = await Promise.all([
        erpV1Api.getLabCatalog(),
        erpV1Api.getLabOrders({ pageSize: 30 }),
      ]);
      setCatalog((catRes.data?.data ?? []) as LabTestItem[]);
      setOrders((ordRes.data?.data?.items ?? []) as LabOrder[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load laboratory data.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const handleCreateOrder = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient || selectedTestIds.length === 0) {
      setBanner({ tone: 'warning', message: 'Select a patient and at least one test.' });
      return;
    }
    try {
      const res = await erpV1Api.createLabOrder({
        branchId: activeBranchId || undefined,
        patientId: pickedPatient.id,
        orderingDoctorId: user?.id,
        priority,
        clinicalIndication: indication,
        testCatalogItemIds: selectedTestIds,
      });
      setBanner({ tone: 'success', message: `Lab Order ${res.data?.data?.orderNumber} created & auto-billed.` });
      setOrderOpen(false);
      setPickedPatient(null);
      setSelectedTestIds([]);
      setIndication('');
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveResult = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!resultTarget) return;
    const numeric = Number(resultVal);
    const payload = Number.isFinite(numeric) && resultVal.trim() !== ''
      ? { numericValue: numeric, textValue: null, manualFlag: null }
      : { numericValue: null, textValue: resultVal, manualFlag: 'NORMAL' };

    try {
      if (resultTarget.isAmend) {
        await erpV1Api.amendLabResult(resultTarget.itemId, { ...payload, amendmentReason: amendReason });
        setBanner({ tone: 'success', message: 'Verified lab result amended (new immutable version created).' });
      } else {
        await erpV1Api.enterLabResult(resultTarget.itemId, payload);
        setBanner({ tone: 'success', message: 'Result entered with automatic age/sex reference flagging.' });
      }
      setResultTarget(null);
      setResultVal('');
      setAmendReason('');
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveCatalogItem = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      const hasRange = cNormLow !== '' || cNormHigh !== '' || cCritLow !== '' || cCritHigh !== '';
      await erpV1Api.upsertLabCatalogItem({
        testCode: cCode.trim(),
        name: cName.trim(),
        department: cDept,
        sampleType: cSample,
        loincCode: cLoinc.trim() || undefined,
        defaultPrice: Number(cPrice) || 20,
        turnaroundHours: Number(cTat) || 6,
        unit: cUnit.trim(),
        referenceRanges: hasRange
          ? [
              {
                gender: 'ALL',
                minAgeDays: 0,
                maxAgeDays: 50000,
                normalLow: cNormLow !== '' ? Number(cNormLow) : null,
                normalHigh: cNormHigh !== '' ? Number(cNormHigh) : null,
                criticalLow: cCritLow !== '' ? Number(cCritLow) : null,
                criticalHigh: cCritHigh !== '' ? Number(cCritHigh) : null,
                displayText: `${cNormLow || '0'}–${cNormHigh || '∞'} ${cUnit}`,
              },
            ]
          : undefined,
      });
      setCatModal(false);
      setCCode('');
      setCName('');
      setCLoinc('');
      setBanner({ tone: 'success', message: 'LOINC lab test saved to catalog.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const statCount = orders.filter((o) => o.priority === 'STAT' && o.status !== 'VERIFIED').length;
  const verifiedCount = orders.filter((o) => o.status === 'VERIFIED').length;

  return (
    <div>
      <ErpPageHeader
        title="Laboratory Information System (LIS)"
        subtitle="LOINC catalog, barcoded specimen tracking, auto critical-value flagging, Pathologist sign-off & QuestPDF reports"
        actions={
          <>
            <button
              type="button"
              onClick={() => setOrderOpen(true)}
              className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <Plus className="w-4 h-4" /> New Lab Order
            </button>
            <button type="button" onClick={() => void loadData()} className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 cursor-pointer">
              <RefreshCw className="w-4 h-4" />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-3 gap-4 mb-6">
        <KpiCard label="Active Lab Orders" value={orders.length} icon={FlaskConical} tone="blue" />
        <KpiCard label="Pending STAT Orders" value={statCount} icon={TestTube2} tone="red" />
        <KpiCard label="Verified Reports" value={verifiedCount} icon={CheckCircle2} tone="emerald" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'orders', label: `Lab Orders & Worklist (${orders.length})`, badge: statCount },
          { id: 'catalog', label: `LOINC Test Catalog (${catalog.length})` },
        ]}
      />

      {tab === 'orders' && (
        <div className="space-y-4">
          {orders.map((ord) => (
            <div key={ord.id} className="glass-card rounded-2xl p-5 space-y-4">
              <div className="flex flex-wrap items-center justify-between gap-3 pb-3 border-b border-secondary-100 dark:border-slate-800">
                <div>
                  <div className="flex items-center gap-2">
                    <span className="text-base font-black text-secondary-900 dark:text-white">{ord.orderNumber}</span>
                    <StatusBadge status={ord.priority} />
                    <StatusBadge status={ord.status} />
                  </div>
                  <p className="text-xs text-secondary-500 mt-0.5">
                    Ordered {new Date(ord.orderedAtUtc).toLocaleString()} · Samples: {ord.samples.map((s) => `${s.barcode} (${s.status})`).join(', ') || 'None collected'}
                  </p>
                </div>
                <div className="flex items-center gap-2">
                  {ord.samples.length === 0 && (
                    <button
                      type="button"
                      onClick={async () => {
                        await erpV1Api.collectLabSample(ord.id, 'BLOOD');
                        setBanner({ tone: 'success', message: `Barcode specimen collected for ${ord.orderNumber}.` });
                        await loadData();
                      }}
                      className="px-3 py-1.5 rounded-lg bg-blue-600 text-white text-xs font-bold cursor-pointer"
                    >
                      Collect Barcode Sample
                    </button>
                  )}
                  {ord.samples.some((s) => s.status === 'COLLECTED') && (
                    <button
                      type="button"
                      onClick={async () => {
                        const s = ord.samples.find((x) => x.status === 'COLLECTED');
                        if (s) {
                          await erpV1Api.receiveLabSample(s.id, true);
                          await loadData();
                        }
                      }}
                      className="px-3 py-1.5 rounded-lg bg-amber-600 text-white text-xs font-bold cursor-pointer"
                    >
                      Receive in Lab
                    </button>
                  )}
                  <PdfActionButton
                    label="Lab Report PDF"
                    fileName={`${ord.orderNumber}.pdf`}
                    fetchPdf={() => erpV1Api.downloadLabReportPdf(ord.id)}
                  />
                </div>
              </div>

              <div className="divide-y divide-secondary-100 dark:divide-slate-800">
                {ord.items.map((item) => (
                  <div key={item.id} className="py-2.5 flex flex-wrap items-center justify-between gap-3 text-xs">
                    <div>
                      <span className="font-extrabold text-secondary-900 dark:text-white">{item.testName}</span>{' '}
                      <span className="text-secondary-400">({item.testCode})</span>
                      {item.currentResult && (
                        <p className="mt-0.5 text-secondary-600 dark:text-secondary-300">
                          Result: <strong>{item.currentResult.numericValue ?? item.currentResult.textValue} {item.unit}</strong>{' '}
                          (Ref: {item.currentResult.referenceRangeText}) · v{item.currentResult.version}
                        </p>
                      )}
                    </div>
                    <div className="flex items-center gap-2">
                      {item.currentResult && <StatusBadge status={item.currentResult.flag} />}
                      <StatusBadge status={item.status} />
                      {!item.currentResult?.isVerified ? (
                        <>
                          <button
                            type="button"
                            onClick={() => setResultTarget({ itemId: item.id, testName: item.testName, unit: item.unit, isAmend: false })}
                            className="px-2.5 py-1 rounded-lg bg-primary-600 text-white font-bold cursor-pointer"
                          >
                            Enter Result
                          </button>
                          {item.currentResult && (
                            <button
                              type="button"
                              onClick={async () => {
                                await erpV1Api.verifyLabResult(item.id);
                                setBanner({ tone: 'success', message: `${item.testName} verified by Pathologist.` });
                                await loadData();
                              }}
                              className="px-2.5 py-1 rounded-lg bg-emerald-600 text-white font-bold cursor-pointer"
                            >
                              Verify
                            </button>
                          )}
                        </>
                      ) : (
                        <button
                          type="button"
                          onClick={() => setResultTarget({ itemId: item.id, testName: item.testName, unit: item.unit, isAmend: true })}
                          className="px-2.5 py-1 rounded-lg bg-secondary-200 dark:bg-slate-800 font-bold cursor-pointer"
                        >
                          Amend
                        </button>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            </div>
          ))}
          {orders.length === 0 && (
            <div className="glass-card rounded-2xl p-10 text-center text-xs text-secondary-400">No laboratory orders yet.</div>
          )}
        </div>
      )}

      {tab === 'catalog' && (
        <div className="space-y-4">
          {canManageCatalog && (
            <div className="flex justify-end">
              <button
                type="button"
                onClick={() => setCatModal(true)}
                className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" /> Add / Update Lab Test
              </button>
            </div>
          )}
          <div className="glass-card rounded-2xl overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
                <tr>
                  <th className="px-4 py-3">Code</th>
                  <th className="px-4 py-3">Test Name</th>
                  <th className="px-4 py-3">LOINC</th>
                  <th className="px-4 py-3">Sample</th>
                  <th className="px-4 py-3">Unit</th>
                  <th className="px-4 py-3 text-right">Price</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
                {catalog.map((t) => (
                  <tr key={t.id}>
                    <td className="px-4 py-3 font-mono font-bold text-primary-600">{t.testCode}</td>
                    <td className="px-4 py-3 font-bold">{t.name}</td>
                    <td className="px-4 py-3 font-mono">{t.loincCode || '—'}</td>
                    <td className="px-4 py-3">{t.sampleType}</td>
                    <td className="px-4 py-3">{t.unit}</td>
                    <td className="px-4 py-3 text-right font-bold">${t.defaultPrice.toFixed(2)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <ErpModal open={orderOpen} title="Create Laboratory Order" onClose={() => setOrderOpen(false)}>
        <form onSubmit={handleCreateOrder} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (MPI)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Priority</label>
              <select value={priority} onChange={(e) => setPriority(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="ROUTINE">ROUTINE</option>
                <option value="URGENT">URGENT</option>
                <option value="STAT">STAT</option>
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Clinical Indication</label>
              <input value={indication} onChange={(e) => setIndication(e.target.value)} className="input-field w-full py-2 text-xs" placeholder="e.g., Rule out hyperkalemia" />
            </div>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1.5">Select Tests</label>
            <div className="max-h-48 overflow-y-auto space-y-1.5 border rounded-xl p-3 border-secondary-200 dark:border-slate-800">
              {catalog.map((t) => {
                const checked = selectedTestIds.includes(t.id);
                return (
                  <label key={t.id} className="flex items-center justify-between text-xs cursor-pointer">
                    <span className="flex items-center gap-2">
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={() =>
                          setSelectedTestIds((prev) => (checked ? prev.filter((x) => x !== t.id) : [...prev, t.id]))
                        }
                      />
                      <strong>{t.testCode}</strong> — {t.name}
                    </span>
                    <span className="font-bold text-secondary-500">${t.defaultPrice.toFixed(2)}</span>
                  </label>
                );
              })}
            </div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Submit Lab Order & Post Billing Charges
          </button>
        </form>
      </ErpModal>

      <ErpModal
        open={!!resultTarget}
        title={resultTarget ? `${resultTarget.isAmend ? 'Amend Verified Result' : 'Enter Lab Result'} — ${resultTarget.testName}` : ''}
        onClose={() => setResultTarget(null)}
      >
        <form onSubmit={handleSaveResult} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Measured Value ({resultTarget?.unit})</label>
            <input value={resultVal} onChange={(e) => setResultVal(e.target.value)} className="input-field w-full py-2 text-xs" required placeholder="e.g., 6.8" />
          </div>
          {resultTarget?.isAmend && (
            <div>
              <label className="block text-xs font-bold mb-1">Amendment Reason (Immutable Audit Trail)</label>
              <input value={amendReason} onChange={(e) => setAmendReason(e.target.value)} className="input-field w-full py-2 text-xs" required placeholder="Repeat sample verification" />
            </div>
          )}
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            {resultTarget?.isAmend ? 'Sign Versioned Amendment' : 'Save & Auto-Evaluate Reference Range'}
          </button>
        </form>
      </ErpModal>

      <ErpModal open={catModal} title="Add / Update LOINC Lab Test" onClose={() => setCatModal(false)}>
        <form onSubmit={handleSaveCatalogItem} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div><label className="block text-xs font-bold mb-1">Test Code</label><input value={cCode} onChange={(e) => setCCode(e.target.value)} placeholder="LAB-CRP" className="input-field w-full py-2 text-xs font-mono" required /></div>
            <div><label className="block text-xs font-bold mb-1">LOINC Code</label><input value={cLoinc} onChange={(e) => setCLoinc(e.target.value)} placeholder="1988-5" className="input-field w-full py-2 text-xs font-mono" /></div>
          </div>
          <div><label className="block text-xs font-bold mb-1">Test Name</label><input value={cName} onChange={(e) => setCName(e.target.value)} placeholder="C-Reactive Protein (CRP)" className="input-field w-full py-2 text-xs" required /></div>
          <div className="grid grid-cols-3 gap-2">
            <div><label className="block text-xs font-bold mb-1">Department</label><select value={cDept} onChange={(e) => setCDept(e.target.value)} className="input-field w-full py-2 text-xs"><option value="BIOCHEMISTRY">BIOCHEMISTRY</option><option value="HEMATOLOGY">HEMATOLOGY</option><option value="MICROBIOLOGY">MICROBIOLOGY</option><option value="IMMUNOLOGY">IMMUNOLOGY</option></select></div>
            <div><label className="block text-xs font-bold mb-1">Sample</label><select value={cSample} onChange={(e) => setCSample(e.target.value)} className="input-field w-full py-2 text-xs"><option value="BLOOD">BLOOD</option><option value="SERUM">SERUM</option><option value="URINE">URINE</option><option value="SWAB">SWAB</option></select></div>
            <div><label className="block text-xs font-bold mb-1">Unit</label><input value={cUnit} onChange={(e) => setCUnit(e.target.value)} className="input-field w-full py-2 text-xs" required /></div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div><label className="block text-xs font-bold mb-1">Price ($)</label><input type="number" step="0.01" min="0" value={cPrice} onChange={(e) => setCPrice(e.target.value)} className="input-field w-full py-2 text-xs font-mono" /></div>
            <div><label className="block text-xs font-bold mb-1">TAT (Hours)</label><input type="number" min="1" value={cTat} onChange={(e) => setCTat(e.target.value)} className="input-field w-full py-2 text-xs" /></div>
          </div>
          <div className="grid grid-cols-4 gap-2">
            <div><label className="block text-[10px] font-bold mb-1">Norm Low</label><input type="number" step="0.01" value={cNormLow} onChange={(e) => setCNormLow(e.target.value)} className="input-field w-full py-1.5 text-xs font-mono" /></div>
            <div><label className="block text-[10px] font-bold mb-1">Norm High</label><input type="number" step="0.01" value={cNormHigh} onChange={(e) => setCNormHigh(e.target.value)} className="input-field w-full py-1.5 text-xs font-mono" /></div>
            <div><label className="block text-[10px] font-bold mb-1">Crit Low</label><input type="number" step="0.01" value={cCritLow} onChange={(e) => setCCritLow(e.target.value)} className="input-field w-full py-1.5 text-xs font-mono" /></div>
            <div><label className="block text-[10px] font-bold mb-1">Crit High</label><input type="number" step="0.01" value={cCritHigh} onChange={(e) => setCCritHigh(e.target.value)} className="input-field w-full py-1.5 text-xs font-mono" /></div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Save Lab Test to Catalog
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { AlertTriangle, Boxes, PackageCheck, PackagePlus, Plus, RefreshCw } from 'lucide-react';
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

interface FormularyItem {
  id: string;
  drugCode: string;
  genericName: string;
  brandName?: string | null;
  strength: string;
  dosageForm: string;
  reorderLevel: number;
  defaultUnitPrice: number;
}

interface BatchItem {
  id: string;
  formularyItemId: string;
  drugCode: string;
  genericName: string;
  storeLocationCode: string;
  batchNumber: string;
  expiryDate: string;
  quantityOnHand: number;
  sellingPrice: number;
}

interface AlertSummary {
  lowStockCount: number;
  nearExpiryCount: number;
  expiredCount: number;
  alerts: { alertType: string; drugCode: string; genericName: string; batchNumber?: string | null; expiryDate?: string | null; currentQuantity: number }[];
}

interface StockMovement {
  id: string;
  storeLocationCode: string;
  movementType: string;
  quantityDelta: number;
  balanceAfter: number;
  notes?: string | null;
  occurredAtUtc: string;
}

interface RefillItem {
  id: string;
  patientId: string;
  prescriptionId: string;
  status: string;
  notes?: string | null;
  createdAtUtc: string;
}

interface ClinicalRxLite {
  id: string;
  prescriptionNumber: string;
  status: string;
}

export default function PharmacyFefoPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canManageFormulary = useErpPermission('pharmacy.formulary.manage');
  const [tab, setTab] = useState<'dispense' | 'batches' | 'ledger' | 'refills'>('dispense');
  const [formulary, setFormulary] = useState<FormularyItem[]>([]);
  const [batches, setBatches] = useState<BatchItem[]>([]);
  const [alerts, setAlerts] = useState<AlertSummary | null>(null);
  const [movements, setMovements] = useState<StockMovement[]>([]);
  const [refills, setRefills] = useState<RefillItem[]>([]);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Dispense form
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [dispenseDrugId, setDispenseDrugId] = useState('');
  const [dispenseQty, setDispenseQty] = useState(10);
  const [overrideAllergy, setOverrideAllergy] = useState(false);

  // Receive batch modal
  const [receiveOpen, setReceiveOpen] = useState(false);
  const [recvDrugId, setRecvDrugId] = useState('');
  const [recvBatchNo, setRecvBatchNo] = useState('');
  const [recvExpiry, setRecvExpiry] = useState(() => {
    const d = new Date();
    d.setMonth(d.getMonth() + 12);
    return d.toISOString().slice(0, 10);
  });
  const [recvQty, setRecvQty] = useState(100);
  const [recvCost, setRecvCost] = useState(0.5);

  // Upsert Formulary modal
  const [formularyModal, setFormularyModal] = useState(false);
  const [fCode, setFCode] = useState('');
  const [fGeneric, setFGeneric] = useState('');
  const [fBrand, setFBrand] = useState('');
  const [fStrength, setFStrength] = useState('500mg');
  const [fForm, setFForm] = useState('TABLET');
  const [fAtc, setFAtc] = useState('');
  const [fControlled, setFControlled] = useState(false);
  const [fReorder, setFReorder] = useState('25');
  const [fPrice, setFPrice] = useState('2.50');

  // Create Refill modal
  const [refillModal, setRefillModal] = useState(false);
  const [refillPatient, setRefillPatient] = useState<PickedPatient | null>(null);
  const [refillRxOptions, setRefillRxOptions] = useState<ClinicalRxLite[]>([]);
  const [refillRxId, setRefillRxId] = useState('');
  const [refillNotes, setRefillNotes] = useState('');

  const loadAll = useCallback(async () => {
    try {
      const [formRes, batchRes, alertRes, movRes, refRes] = await Promise.all([
        erpV1Api.getPharmacyFormulary(),
        erpV1Api.getDrugBatches(),
        erpV1Api.getPharmacyAlerts(30),
        erpV1Api.getStockMovements({ pageSize: 30 }),
        erpV1Api.getPharmacyRefills(),
      ]);
      const formList = (formRes.data?.data ?? []) as FormularyItem[];
      setFormulary(formList);
      if (formList.length > 0) {
        setDispenseDrugId((prev) => prev || formList[0].id);
        setRecvDrugId((prev) => prev || formList[0].id);
      }
      setBatches((batchRes.data?.data ?? []) as BatchItem[]);
      setAlerts(alertRes.data?.data as AlertSummary);
      setMovements((movRes.data?.data?.items ?? []) as StockMovement[]);
      setRefills((refRes.data?.data ?? []) as RefillItem[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load pharmacy data.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadAll();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadAll]);

  const handleReceiveBatch = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await erpV1Api.receiveDrugBatch({
        branchId: activeBranchId || undefined,
        formularyItemId: recvDrugId,
        storeLocationCode: 'MAIN_PHARMACY',
        batchNumber: recvBatchNo,
        expiryDate: recvExpiry,
        quantity: recvQty,
        unitCost: recvCost,
      });
      setBanner({ tone: 'success', message: `Batch ${recvBatchNo} received into MAIN_PHARMACY and logged in stock ledger.` });
      setReceiveOpen(false);
      setRecvBatchNo('');
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleDispense = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient || !dispenseDrugId) {
      setBanner({ tone: 'warning', message: 'Select patient and drug to dispense.' });
      return;
    }
    try {
      const res = await erpV1Api.dispenseMedications(
        {
          branchId: activeBranchId || undefined,
          patientId: pickedPatient.id,
          storeLocationCode: 'MAIN_PHARMACY',
          overrideAllergyWarning: overrideAllergy,
          lines: [{ formularyItemId: dispenseDrugId, quantity: dispenseQty }],
        },
        newIdempotencyKey('DSP')
      );
      const order = res.data?.data;
      setBanner({
        tone: 'success',
        message: `Dispensed ${order?.dispenseNumber} via FEFO ($${Number(order?.totalAmount ?? 0).toFixed(2)} posted to Billing).`,
      });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleSaveFormulary = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await erpV1Api.upsertPharmacyFormulary({
        drugCode: fCode.trim(),
        genericName: fGeneric.trim(),
        brandName: fBrand.trim() || undefined,
        strength: fStrength.trim(),
        dosageForm: fForm,
        atcCode: fAtc.trim() || undefined,
        isControlledSubstance: fControlled,
        reorderLevel: Number(fReorder) || 20,
        defaultUnitPrice: Number(fPrice) || 1,
      });
      setFormularyModal(false);
      setFCode('');
      setFGeneric('');
      setFBrand('');
      setBanner({ tone: 'success', message: 'Pharmacy formulary drug saved.' });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handlePickRefillPatient = async (p: PickedPatient | null) => {
    setRefillPatient(p);
    setRefillRxId('');
    if (!p) {
      setRefillRxOptions([]);
      return;
    }
    try {
      const res = await erpV1Api.getClinicalPrescriptions({ patientId: p.id, pageSize: 20 });
      const items = (res.data?.data?.items ?? []) as ClinicalRxLite[];
      setRefillRxOptions(items);
      if (items[0]) setRefillRxId(items[0].id);
    } catch {
      setRefillRxOptions([]);
    }
  };

  const handleCreateRefill = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!refillPatient || !refillRxId.trim()) return;
    try {
      await erpV1Api.createPharmacyRefill({
        branchId: activeBranchId || undefined,
        patientId: refillPatient.id,
        prescriptionId: refillRxId.trim(),
        notes: refillNotes.trim() || undefined,
      });
      setRefillModal(false);
      setRefillNotes('');
      setBanner({ tone: 'success', message: 'Prescription refill request queued.' });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  return (
    <div>
      <ErpPageHeader
        title="Pharmacy FEFO Inventory & Dispensing"
        subtitle="First-Expired First-Out multi-batch dispensing, drug-allergy safety guards, and append-only stock ledger"
        actions={
          <>
            {canManageFormulary && (
              <button
                type="button"
                onClick={() => setFormularyModal(true)}
                className="px-3.5 py-2 rounded-xl bg-secondary-900 dark:bg-slate-800 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" /> Add Formulary Drug
              </button>
            )}
            <button
              type="button"
              onClick={() => setReceiveOpen(true)}
              className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <PackagePlus className="w-4 h-4" /> Receive Batch
            </button>
            <button type="button" onClick={() => void loadAll()} className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 cursor-pointer">
              <RefreshCw className="w-4 h-4" />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4 mb-6">
        <KpiCard label="Formulary Items" value={formulary.length} icon={Boxes} tone="teal" />
        <KpiCard label="Active Batches" value={batches.length} icon={PackageCheck} tone="blue" />
        <KpiCard label="Low Stock Alerts" value={alerts?.lowStockCount ?? 0} icon={AlertTriangle} tone="amber" />
        <KpiCard label="Expired / <=30d" value={(alerts?.expiredCount ?? 0) + (alerts?.nearExpiryCount ?? 0)} icon={AlertTriangle} tone="red" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'dispense', label: 'FEFO Dispense Desk' },
          { id: 'batches', label: `Batches & Alerts (${batches.length})`, badge: (alerts?.expiredCount ?? 0) + (alerts?.lowStockCount ?? 0) },
          { id: 'ledger', label: 'Stock Movement Ledger' },
          { id: 'refills', label: 'Refill Queue', badge: refills.filter((r) => r.status === 'PENDING').length },
        ]}
      />

      {tab === 'dispense' && (
        <form onSubmit={handleDispense} className="glass-card rounded-2xl p-6 max-w-2xl space-y-4">
          <h3 className="text-sm font-black text-secondary-900 dark:text-white">Dispense Medication (FEFO Auto-Allocation)</h3>
          <div>
            <label className="block text-xs font-bold mb-1">Patient (MPI — checked for drug allergies)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
            <div className="sm:col-span-2">
              <label className="block text-xs font-bold mb-1">Formulary Drug</label>
              <select value={dispenseDrugId} onChange={(e) => setDispenseDrugId(e.target.value)} className="input-field w-full py-2 text-xs">
                {formulary.map((f) => (
                  <option key={f.id} value={f.id}>
                    {f.drugCode} — {f.genericName} {f.strength} ({f.dosageForm})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Quantity</label>
              <input type="number" min={1} value={dispenseQty} onChange={(e) => setDispenseQty(Number(e.target.value))} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <label className="flex items-center gap-2 text-xs font-bold text-amber-700 dark:text-amber-300">
            <input type="checkbox" checked={overrideAllergy} onChange={(e) => setOverrideAllergy(e.target.checked)} />
            Pharmacist Clinical Override (only if physician approved severe allergy exception)
          </label>
          <button type="submit" className="px-5 py-2.5 rounded-xl bg-primary-600 hover:bg-primary-700 text-white text-xs font-extrabold cursor-pointer">
            Execute FEFO Dispense & Post Charge
          </button>
        </form>
      )}

      {tab === 'batches' && (
        <div className="space-y-4">
          {alerts && alerts.alerts.length > 0 && (
            <div className="glass-card rounded-2xl p-4 border-l-4 border-red-500 space-y-1.5">
              <p className="text-xs font-black text-red-600 uppercase">Active Inventory Alerts</p>
              {alerts.alerts.slice(0, 8).map((a, idx) => (
                <div key={idx} className="text-xs flex items-center justify-between">
                  <span><strong>{a.drugCode}</strong> {a.genericName} {a.batchNumber ? `(${a.batchNumber}, exp ${a.expiryDate})` : ''} — Qty {a.currentQuantity}</span>
                  <StatusBadge status={a.alertType} />
                </div>
              ))}
            </div>
          )}

          <div className="glass-card rounded-2xl overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
                <tr>
                  <th className="px-4 py-3">Drug</th>
                  <th className="px-4 py-3">Batch #</th>
                  <th className="px-4 py-3">Store</th>
                  <th className="px-4 py-3">Expiry (FEFO)</th>
                  <th className="px-4 py-3 text-right">Qty On Hand</th>
                  <th className="px-4 py-3 text-right">Selling Price</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
                {batches.map((b) => (
                  <tr key={b.id}>
                    <td className="px-4 py-3 font-bold">{b.drugCode} · {b.genericName}</td>
                    <td className="px-4 py-3 font-mono">{b.batchNumber}</td>
                    <td className="px-4 py-3">{b.storeLocationCode}</td>
                    <td className="px-4 py-3 font-bold">{b.expiryDate}</td>
                    <td className="px-4 py-3 text-right font-black">{b.quantityOnHand}</td>
                    <td className="px-4 py-3 text-right">${b.sellingPrice.toFixed(2)}</td>
                  </tr>
                ))}
                {batches.length === 0 && (
                  <tr><td colSpan={6} className="px-4 py-8 text-center text-secondary-400">No batches received yet.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'ledger' && (
        <div className="glass-card rounded-2xl overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
              <tr>
                <th className="px-4 py-3">Timestamp</th>
                <th className="px-4 py-3">Type</th>
                <th className="px-4 py-3 text-right">Delta</th>
                <th className="px-4 py-3 text-right">Balance After</th>
                <th className="px-4 py-3">Notes</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
              {movements.map((m) => (
                <tr key={m.id}>
                  <td className="px-4 py-3">{new Date(m.occurredAtUtc).toLocaleString()}</td>
                  <td className="px-4 py-3"><StatusBadge status={m.movementType} /></td>
                  <td className={`px-4 py-3 text-right font-black ${m.quantityDelta < 0 ? 'text-red-600' : 'text-emerald-600'}`}>
                    {m.quantityDelta > 0 ? `+${m.quantityDelta}` : m.quantityDelta}
                  </td>
                  <td className="px-4 py-3 text-right font-bold">{m.balanceAfter}</td>
                  <td className="px-4 py-3 text-secondary-500">{m.notes || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {tab === 'refills' && (
        <div className="space-y-4">
          <div className="flex justify-end">
            <button
              type="button"
              onClick={() => setRefillModal(true)}
              className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <Plus className="w-3.5 h-3.5" /> Create Refill Request
            </button>
          </div>
          <div className="glass-card rounded-2xl divide-y divide-secondary-100 dark:divide-slate-800">
            {refills.map((r) => (
              <div key={r.id} className="p-4 flex items-center justify-between text-xs">
                <div>
                  <p className="font-bold">Rx: {r.prescriptionId.slice(0, 8)}... · Patient {r.patientId.slice(0, 8)}...</p>
                  <p className="text-secondary-500">{r.notes || 'Refill requested'}</p>
                </div>
                <div className="flex items-center gap-2">
                  <StatusBadge status={r.status} />
                  {r.status === 'PENDING' && (
                    <>
                      <button
                        type="button"
                        onClick={async () => { await erpV1Api.decidePharmacyRefill(r.id, true, 'Approved'); await loadAll(); }}
                        className="px-2.5 py-1 rounded-lg bg-emerald-600 text-white font-bold cursor-pointer"
                      >
                        Approve
                      </button>
                      <button
                        type="button"
                        onClick={async () => { await erpV1Api.decidePharmacyRefill(r.id, false, 'Denied'); await loadAll(); }}
                        className="px-2.5 py-1 rounded-lg bg-red-600 text-white font-bold cursor-pointer"
                      >
                        Deny
                      </button>
                    </>
                  )}
                </div>
              </div>
            ))}
            {refills.length === 0 && <div className="p-8 text-center text-xs text-secondary-400">No pending refill requests.</div>}
          </div>
        </div>
      )}

      <ErpModal open={receiveOpen} title="Receive Pharmacy Drug Batch (GRN)" onClose={() => setReceiveOpen(false)}>
        <form onSubmit={handleReceiveBatch} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Formulary Drug</label>
            <select value={recvDrugId} onChange={(e) => setRecvDrugId(e.target.value)} className="input-field w-full py-2 text-xs">
              {formulary.map((f) => (
                <option key={f.id} value={f.id}>{f.drugCode} — {f.genericName} {f.strength}</option>
              ))}
            </select>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div><label className="block text-xs font-bold mb-1">Batch Number</label><input value={recvBatchNo} onChange={(e) => setRecvBatchNo(e.target.value)} className="input-field w-full py-2 text-xs" required placeholder="BATCH-2026-01" /></div>
            <div><label className="block text-xs font-bold mb-1">Expiry Date</label><input type="date" value={recvExpiry} onChange={(e) => setRecvExpiry(e.target.value)} className="input-field w-full py-2 text-xs" required /></div>
            <div><label className="block text-xs font-bold mb-1">Quantity</label><input type="number" min={1} value={recvQty} onChange={(e) => setRecvQty(Number(e.target.value))} className="input-field w-full py-2 text-xs" required /></div>
            <div><label className="block text-xs font-bold mb-1">Unit Cost ($)</label><input type="number" step="0.01" min={0} value={recvCost} onChange={(e) => setRecvCost(Number(e.target.value))} className="input-field w-full py-2 text-xs" required /></div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Receive Stock Batch
          </button>
        </form>
      </ErpModal>

      <ErpModal open={formularyModal} title="Add / Update Formulary Drug" onClose={() => setFormularyModal(false)}>
        <form onSubmit={handleSaveFormulary} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div><label className="block text-xs font-bold mb-1">Drug Code</label><input value={fCode} onChange={(e) => setFCode(e.target.value)} placeholder="DRUG-AZITH-500" className="input-field w-full py-2 text-xs font-mono" required /></div>
            <div><label className="block text-xs font-bold mb-1">Dosage Form</label><select value={fForm} onChange={(e) => setFForm(e.target.value)} className="input-field w-full py-2 text-xs"><option value="TABLET">TABLET</option><option value="CAPSULE">CAPSULE</option><option value="INJECTION">INJECTION</option><option value="SYRUP">SYRUP</option><option value="INHALER">INHALER</option></select></div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div><label className="block text-xs font-bold mb-1">Generic Name</label><input value={fGeneric} onChange={(e) => setFGeneric(e.target.value)} placeholder="Azithromycin" className="input-field w-full py-2 text-xs" required /></div>
            <div><label className="block text-xs font-bold mb-1">Brand Name</label><input value={fBrand} onChange={(e) => setFBrand(e.target.value)} placeholder="Zithromax" className="input-field w-full py-2 text-xs" /></div>
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div><label className="block text-xs font-bold mb-1">Strength</label><input value={fStrength} onChange={(e) => setFStrength(e.target.value)} className="input-field w-full py-2 text-xs" required /></div>
            <div><label className="block text-xs font-bold mb-1">Reorder Level</label><input type="number" min="0" value={fReorder} onChange={(e) => setFReorder(e.target.value)} className="input-field w-full py-2 text-xs" /></div>
            <div><label className="block text-xs font-bold mb-1">Unit Price ($)</label><input type="number" step="0.01" min="0" value={fPrice} onChange={(e) => setFPrice(e.target.value)} className="input-field w-full py-2 text-xs font-mono" /></div>
          </div>
          <div className="grid grid-cols-2 gap-3 items-center">
            <div><label className="block text-xs font-bold mb-1">ATC Code</label><input value={fAtc} onChange={(e) => setFAtc(e.target.value)} placeholder="J01FA10" className="input-field w-full py-2 text-xs font-mono" /></div>
            <label className="flex items-center gap-2 text-xs font-bold pt-4 cursor-pointer">
              <input type="checkbox" checked={fControlled} onChange={(e) => setFControlled(e.target.checked)} />
              Controlled Substance
            </label>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Save Formulary Item
          </button>
        </form>
      </ErpModal>

      <ErpModal open={refillModal} title="Create Prescription Refill Request" onClose={() => setRefillModal(false)}>
        <form onSubmit={handleCreateRefill} className="space-y-3.5">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (MPI)</label>
            <PatientMpiPicker selected={refillPatient} onSelect={(p) => void handlePickRefillPatient(p)} />
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Clinical Prescription</label>
            {refillRxOptions.length > 0 ? (
              <select value={refillRxId} onChange={(e) => setRefillRxId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                {refillRxOptions.map((rx) => (
                  <option key={rx.id} value={rx.id}>{rx.prescriptionNumber} ({rx.status})</option>
                ))}
              </select>
            ) : (
              <input value={refillRxId} onChange={(e) => setRefillRxId(e.target.value)} placeholder="Paste Prescription GUID..." className="input-field w-full py-2 text-xs font-mono" required />
            )}
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Notes</label>
            <input value={refillNotes} onChange={(e) => setRefillNotes(e.target.value)} placeholder="30-day maintenance refill" className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Submit Refill Request
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

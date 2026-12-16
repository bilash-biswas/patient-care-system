'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  Check,
  ClipboardList,
  PackageCheck,
  Plus,
  RefreshCw,
  ShoppingCart,
  Store,
  X,
} from 'lucide-react';
import { erpV1Api } from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';
import {
  ErpModal,
  ErpPageHeader,
  InlineBanner,
  KpiCard,
  StatusBadge,
  TabBar,
  extractApiError,
  newIdempotencyKey,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface Vendor {
  id: string;
  vendorCode: string;
  name: string;
  category: string;
  taxId?: string | null;
  paymentTermsDays: number;
  contactEmail?: string | null;
}

interface PrLine {
  id: string;
  itemCode: string;
  itemName: string;
  unit: string;
  quantityRequested: number;
  estimatedUnitCost: number;
}

interface PurchaseRequisition {
  id: string;
  prNumber: string;
  status: string;
  notes?: string | null;
  createdAtUtc: string;
  lines: PrLine[];
}

interface PoLine {
  id: string;
  itemCode: string;
  itemName: string;
  quantityOrdered: number;
  quantityReceived: number;
  unitCost: number;
  lineTotal: number;
}

interface PurchaseOrder {
  id: string;
  poNumber: string;
  vendorId: string;
  purchaseRequisitionId?: string | null;
  status: string;
  subtotalAmount: number;
  taxAmount: number;
  totalAmount: number;
  expectedDeliveryDate: string;
  lines: PoLine[];
}

interface GrnLineDraft {
  purchaseOrderLineId: string;
  itemCode: string;
  itemName: string;
  remaining: number;
  quantityReceived: string;
  batchNumber: string;
  expiryDate: string;
}

const plusDaysIso = (days: number) => {
  const d = new Date();
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
};
const fmtMoney = (n: number) =>
  `$${n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function ProcurementWorkspacePage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canManageVendors = useErpPermission('procurement.vendor.manage');
  const canApprovePr = useErpPermission('procurement.pr.approve');
  const canManagePo = useErpPermission('procurement.po.manage');
  const canReceiveGrn = useErpPermission('procurement.grn.receive');

  const [tab, setTab] = useState<'orders' | 'requisitions' | 'vendors'>('orders');
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [vendors, setVendors] = useState<Vendor[]>([]);
  const [requisitions, setRequisitions] = useState<PurchaseRequisition[]>([]);
  const [orders, setOrders] = useState<PurchaseOrder[]>([]);

  // Vendor modal
  const [vendorModal, setVendorModal] = useState(false);
  const [vCode, setVCode] = useState('');
  const [vName, setVName] = useState('');
  const [vCategory, setVCategory] = useState('MEDICAL_CONSUMABLES');
  const [vTaxId, setVTaxId] = useState('');
  const [vTerms, setVTerms] = useState('30');
  const [vEmail, setVEmail] = useState('');

  // PR modal
  const [prModal, setPrModal] = useState(false);
  const [prNotes, setPrNotes] = useState('');
  const [prItemCode, setPrItemCode] = useState('GLOVE-NITRILE-M');
  const [prItemName, setPrItemName] = useState('Nitrile Exam Gloves (Box 100)');
  const [prUnit, setPrUnit] = useState('BOX');
  const [prQty, setPrQty] = useState('50');
  const [prEstCost, setPrEstCost] = useState('12.50');

  // PO modal
  const [poModal, setPoModal] = useState(false);
  const [poVendorId, setPoVendorId] = useState('');
  const [poPrId, setPoPrId] = useState('');
  const [poDelivery, setPoDelivery] = useState(plusDaysIso(7));
  const [poTaxPct, setPoTaxPct] = useState('5');
  const [poItemCode, setPoItemCode] = useState('GLOVE-NITRILE-M');
  const [poItemName, setPoItemName] = useState('Nitrile Exam Gloves (Box 100)');
  const [poQty, setPoQty] = useState('50');
  const [poUnitCost, setPoUnitCost] = useState('12.00');

  // GRN 3-way match modal
  const [grnTargetPo, setGrnTargetPo] = useState<PurchaseOrder | null>(null);
  const [grnVendorInv, setGrnVendorInv] = useState('');
  const [grnLines, setGrnLines] = useState<GrnLineDraft[]>([]);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [vRes, prRes, poRes] = await Promise.all([
        erpV1Api.getVendors(),
        erpV1Api.getPurchaseRequisitions(),
        erpV1Api.getPurchaseOrders(),
      ]);
      setVendors((vRes.data?.data ?? []) as Vendor[]);
      setRequisitions((prRes.data?.data ?? []) as PurchaseRequisition[]);
      setOrders((poRes.data?.data ?? []) as PurchaseOrder[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load procurement data.') });
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData, activeBranchId]);

  const vendorNameById = (id: string) => vendors.find((v) => v.id === id)?.name || id.slice(0, 8);

  const handleSaveVendor = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.upsertVendor({
        vendorCode: vCode.trim(),
        name: vName.trim(),
        category: vCategory,
        taxId: vTaxId.trim() || undefined,
        paymentTermsDays: parseInt(vTerms, 10) || 30,
        contactEmail: vEmail.trim() || undefined,
      });
      setVendorModal(false);
      setVCode('');
      setVName('');
      setBanner({ tone: 'success', message: 'Vendor profile saved.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to save vendor.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleCreatePr = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.createPurchaseRequisition({
        branchId: activeBranchId || undefined,
        notes: prNotes.trim() || undefined,
        lines: [
          {
            itemCode: prItemCode.trim(),
            itemName: prItemName.trim(),
            unit: prUnit.trim() || 'EA',
            quantityRequested: parseFloat(prQty) || 1,
            estimatedUnitCost: parseFloat(prEstCost) || 1,
          },
        ],
      });
      setPrModal(false);
      setPrNotes('');
      setBanner({ tone: 'success', message: 'Purchase Requisition submitted for approval.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to create PR.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleDecidePr = async (id: string, approve: boolean) => {
    try {
      await erpV1Api.decidePurchaseRequisition(id, approve);
      setBanner({ tone: 'success', message: `Purchase Requisition ${approve ? 'approved' : 'rejected'}.` });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to update PR status.') });
    }
  };

  const handleIssuePo = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.issuePurchaseOrder({
        branchId: activeBranchId || undefined,
        vendorId: poVendorId || vendors[0]?.id,
        purchaseRequisitionId: poPrId || undefined,
        expectedDeliveryDate: poDelivery,
        taxRatePct: parseFloat(poTaxPct) || 0,
        lines: [
          {
            itemCode: poItemCode.trim(),
            itemName: poItemName.trim(),
            quantityOrdered: parseFloat(poQty) || 1,
            unitCost: parseFloat(poUnitCost) || 1,
          },
        ],
      });
      setPoModal(false);
      setBanner({ tone: 'success', message: 'Purchase Order issued to vendor.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to issue Purchase Order.') });
    } finally {
      setSubmitting(false);
    }
  };

  const openGrnModal = (po: PurchaseOrder) => {
    setGrnTargetPo(po);
    setGrnVendorInv(newIdempotencyKey('VINV').slice(0, 12).toUpperCase());
    setGrnLines(
      po.lines
        .filter((l) => l.quantityOrdered > l.quantityReceived)
        .map((l) => ({
          purchaseOrderLineId: l.id,
          itemCode: l.itemCode,
          itemName: l.itemName,
          remaining: l.quantityOrdered - l.quantityReceived,
          quantityReceived: String(l.quantityOrdered - l.quantityReceived),
          batchNumber: newIdempotencyKey('LOT').slice(0, 10).toUpperCase(),
          expiryDate: plusDaysIso(365),
        }))
    );
  };

  const handlePostGrn = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!grnTargetPo) return;
    setSubmitting(true);
    try {
      const res = await erpV1Api.postGoodsReceiptNote(
        grnTargetPo.id,
        {
          vendorInvoiceNumber: grnVendorInv.trim(),
          lines: grnLines
            .filter((l) => (parseFloat(l.quantityReceived) || 0) > 0)
            .map((l) => ({
              purchaseOrderLineId: l.purchaseOrderLineId,
              quantityReceived: parseFloat(l.quantityReceived) || 0,
              batchNumber: l.batchNumber.trim() || undefined,
              expiryDate: l.expiryDate || undefined,
            })),
        },
        newIdempotencyKey('GRN')
      );
      const grn = res.data?.data as { grnNumber?: string; glJournalEntryId?: string } | undefined;
      setGrnTargetPo(null);
      setBanner({
        tone: 'success',
        message: `3-Way Matched GRN ${grn?.grnNumber ?? ''} posted (Inventory DR / AP CR Journal linked).`,
      });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to post Goods Receipt Note.') });
    } finally {
      setSubmitting(false);
    }
  };

  const pendingPrs = requisitions.filter((r) => r.status === 'PENDING' || r.status === 'SUBMITTED').length;
  const openPos = orders.filter((o) => o.status !== 'RECEIVED' && o.status !== 'CANCELLED').length;
  const totalCommitted = orders.reduce((s, o) => s + o.totalAmount, 0);

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="Supply Chain & Procurement"
        subtitle="Vendor management, Purchase Requisitions (PR), Purchase Orders (PO), and 3-way matched Goods Receipt Notes (GRN) with GL accrual"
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
            <button
              type="button"
              onClick={() => setPrModal(true)}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white cursor-pointer"
            >
              <ClipboardList className="w-3.5 h-3.5" />
              New PR
            </button>
            {canManagePo && (
              <button
                type="button"
                onClick={() => {
                  setPoVendorId(vendors[0]?.id || '');
                  setPoModal(true);
                }}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                Issue PO
              </button>
            )}
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard label="Approved Vendors" value={vendors.length} icon={Store} tone="teal" />
        <KpiCard label="Pending Requisitions" value={pendingPrs} icon={ClipboardList} tone="amber" />
        <KpiCard label="Open Purchase Orders" value={openPos} icon={ShoppingCart} tone="blue" />
        <KpiCard label="Total PO Spend" value={fmtMoney(totalCommitted)} icon={PackageCheck} tone="emerald" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'orders', label: `Purchase Orders & GRN (${orders.length})` },
          { id: 'requisitions', label: `Requisitions (${requisitions.length})`, badge: pendingPrs },
          { id: 'vendors', label: `Vendors (${vendors.length})` },
        ]}
      />

      {tab === 'orders' && (
        <div className="space-y-4">
          {orders.length === 0 ? (
            <div className="glass-card rounded-2xl p-8 text-center text-xs text-secondary-400">
              No Purchase Orders issued yet.
            </div>
          ) : (
            orders.map((po) => (
              <div key={po.id} className="glass-card rounded-2xl p-5">
                <div className="flex flex-wrap items-center justify-between gap-3 mb-3">
                  <div>
                    <div className="flex items-center gap-2.5">
                      <span className="font-mono text-sm font-black text-primary-600 dark:text-primary-400">
                        {po.poNumber}
                      </span>
                      <StatusBadge status={po.status} />
                    </div>
                    <p className="text-xs text-secondary-500 mt-0.5">
                      Vendor: <strong className="text-secondary-800 dark:text-slate-200">{vendorNameById(po.vendorId)}</strong> · Expected {po.expectedDeliveryDate}
                    </p>
                  </div>
                  <div className="flex items-center gap-3">
                    <div className="text-right text-xs">
                      <p className="font-black text-secondary-900 dark:text-white font-mono">{fmtMoney(po.totalAmount)}</p>
                      <p className="text-[11px] text-secondary-400">Tax {fmtMoney(po.taxAmount)}</p>
                    </div>
                    {canReceiveGrn && po.status !== 'RECEIVED' && po.status !== 'CANCELLED' && (
                      <button
                        type="button"
                        onClick={() => openGrnModal(po)}
                        className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-xs font-bold bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer"
                      >
                        <PackageCheck className="w-3.5 h-3.5" />
                        Receive GRN
                      </button>
                    )}
                  </div>
                </div>
                <div className="overflow-x-auto">
                  <table className="w-full text-xs">
                    <thead>
                      <tr className="text-left text-[11px] uppercase text-secondary-500 border-b border-secondary-100 dark:border-slate-800">
                        <th className="py-1.5">Item</th>
                        <th className="py-1.5 text-right">Ordered</th>
                        <th className="py-1.5 text-right">Received</th>
                        <th className="py-1.5 text-right">Unit Cost</th>
                        <th className="py-1.5 text-right">Line Total</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/50">
                      {po.lines.map((l) => (
                        <tr key={l.id}>
                          <td className="py-2 font-bold">
                            <span className="font-mono text-secondary-500 mr-2">{l.itemCode}</span>
                            {l.itemName}
                          </td>
                          <td className="py-2 text-right font-mono">{l.quantityOrdered}</td>
                          <td className="py-2 text-right font-mono font-bold text-emerald-600 dark:text-emerald-400">{l.quantityReceived}</td>
                          <td className="py-2 text-right font-mono">{fmtMoney(l.unitCost)}</td>
                          <td className="py-2 text-right font-mono font-bold">{fmtMoney(l.lineTotal)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            ))
          )}
        </div>
      )}

      {tab === 'requisitions' && (
        <div className="space-y-3">
          {requisitions.length === 0 ? (
            <div className="glass-card rounded-2xl p-8 text-center text-xs text-secondary-400">
              No Purchase Requisitions created yet.
            </div>
          ) : (
            requisitions.map((pr) => (
              <div key={pr.id} className="glass-card rounded-2xl p-5 flex flex-wrap items-center justify-between gap-4">
                <div className="space-y-1">
                  <div className="flex items-center gap-2.5">
                    <span className="font-mono text-sm font-black text-primary-600 dark:text-primary-400">{pr.prNumber}</span>
                    <StatusBadge status={pr.status} />
                  </div>
                  <p className="text-xs text-secondary-500">{pr.notes || 'Department stock requisition'}</p>
                  <div className="flex flex-wrap gap-2 pt-1">
                    {pr.lines.map((l) => (
                      <span key={l.id} className="px-2.5 py-1 rounded-lg bg-secondary-100 dark:bg-slate-800 text-[11px] font-bold">
                        {l.itemCode}: {l.quantityRequested} {l.unit} @ {fmtMoney(l.estimatedUnitCost)}
                      </span>
                    ))}
                  </div>
                </div>
                {canApprovePr && (pr.status === 'PENDING' || pr.status === 'SUBMITTED') && (
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={() => void handleDecidePr(pr.id, true)}
                      className="inline-flex items-center gap-1 px-3 py-1.5 rounded-xl text-xs font-bold bg-emerald-600 text-white cursor-pointer"
                    >
                      <Check className="w-3.5 h-3.5" /> Approve
                    </button>
                    <button
                      type="button"
                      onClick={() => void handleDecidePr(pr.id, false)}
                      className="inline-flex items-center gap-1 px-3 py-1.5 rounded-xl text-xs font-bold bg-red-600 text-white cursor-pointer"
                    >
                      <X className="w-3.5 h-3.5" /> Reject
                    </button>
                  </div>
                )}
              </div>
            ))
          )}
        </div>
      )}

      {tab === 'vendors' && (
        <div className="glass-card rounded-2xl p-5">
          <div className="flex items-center justify-between mb-4">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white">Approved Supplier Registry</h3>
            {canManageVendors && (
              <button
                type="button"
                onClick={() => setVendorModal(true)}
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-xs font-bold bg-primary-600 text-white cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" /> Add Vendor
              </button>
            )}
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead>
                <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                  <th className="py-2">Code</th>
                  <th className="py-2">Vendor Name</th>
                  <th className="py-2">Category</th>
                  <th className="py-2">Tax ID</th>
                  <th className="py-2 text-right">Terms</th>
                  <th className="py-2">Email</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
                {vendors.map((v) => (
                  <tr key={v.id}>
                    <td className="py-2.5 font-mono font-black text-primary-600 dark:text-primary-400">{v.vendorCode}</td>
                    <td className="py-2.5 font-bold text-secondary-900 dark:text-white">{v.name}</td>
                    <td className="py-2.5"><StatusBadge status={v.category} /></td>
                    <td className="py-2.5 font-mono text-secondary-500">{v.taxId || '—'}</td>
                    <td className="py-2.5 text-right">Net {v.paymentTermsDays}</td>
                    <td className="py-2.5 text-secondary-500">{v.contactEmail || '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* Add Vendor Modal */}
      <ErpModal open={vendorModal} title="Add / Update Vendor" onClose={() => setVendorModal(false)}>
        <form onSubmit={handleSaveVendor} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Vendor Code</label>
              <input value={vCode} onChange={(e) => setVCode(e.target.value)} placeholder="VND-SIEMENS" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Category</label>
              <select value={vCategory} onChange={(e) => setVCategory(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="MEDICAL_CONSUMABLES">MEDICAL CONSUMABLES</option>
                <option value="PHARMACEUTICAL">PHARMACEUTICAL</option>
                <option value="BIOMEDICAL_EQUIPMENT">BIOMEDICAL EQUIPMENT</option>
                <option value="LAB_REAGENTS">LAB REAGENTS</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Vendor Name</label>
            <input value={vName} onChange={(e) => setVName(e.target.value)} placeholder="Siemens Healthineers" className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Tax ID</label>
              <input value={vTaxId} onChange={(e) => setVTaxId(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Payment Terms (Days)</label>
              <input type="number" min="0" value={vTerms} onChange={(e) => setVTerms(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Contact Email</label>
            <input type="email" value={vEmail} onChange={(e) => setVEmail(e.target.value)} className="input-field w-full py-2 text-xs" />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Save Vendor
          </button>
        </form>
      </ErpModal>

      {/* New PR Modal */}
      <ErpModal open={prModal} title="Create Purchase Requisition" onClose={() => setPrModal(false)}>
        <form onSubmit={handleCreatePr} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Justification / Notes</label>
            <input value={prNotes} onChange={(e) => setPrNotes(e.target.value)} placeholder="Monthly ICU & ER restock" className="input-field w-full py-2 text-xs" />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Item Code</label>
              <input value={prItemCode} onChange={(e) => setPrItemCode(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Unit</label>
              <input value={prUnit} onChange={(e) => setPrUnit(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Item Name</label>
            <input value={prItemName} onChange={(e) => setPrItemName(e.target.value)} className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Quantity Requested</label>
              <input type="number" min="1" value={prQty} onChange={(e) => setPrQty(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Est. Unit Cost ($)</label>
              <input type="number" step="0.01" min="0.01" value={prEstCost} onChange={(e) => setPrEstCost(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Submit Requisition
          </button>
        </form>
      </ErpModal>

      {/* Issue PO Modal */}
      <ErpModal open={poModal} title="Issue Purchase Order" onClose={() => setPoModal(false)}>
        <form onSubmit={handleIssuePo} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Vendor</label>
              <select value={poVendorId} onChange={(e) => setPoVendorId(e.target.value)} className="input-field w-full py-2 text-xs" required>
                {vendors.map((v) => (
                  <option key={v.id} value={v.id}>{v.name} ({v.vendorCode})</option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Linked Approved PR</label>
              <select value={poPrId} onChange={(e) => setPoPrId(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="">Direct PO (No PR)</option>
                {requisitions
                  .filter((r) => r.status === 'APPROVED')
                  .map((r) => (
                    <option key={r.id} value={r.id}>{r.prNumber}</option>
                  ))}
              </select>
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Expected Delivery</label>
              <input type="date" value={poDelivery} onChange={(e) => setPoDelivery(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Tax Rate %</label>
              <input type="number" step="0.1" min="0" max="50" value={poTaxPct} onChange={(e) => setPoTaxPct(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Item Code</label>
              <input value={poItemCode} onChange={(e) => setPoItemCode(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Item Name</label>
              <input value={poItemName} onChange={(e) => setPoItemName(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Quantity Ordered</label>
              <input type="number" min="1" value={poQty} onChange={(e) => setPoQty(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Unit Cost ($)</label>
              <input type="number" step="0.01" min="0.01" value={poUnitCost} onChange={(e) => setPoUnitCost(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Issue Purchase Order
          </button>
        </form>
      </ErpModal>

      {/* Post 3-Way Matched GRN Modal */}
      <ErpModal open={Boolean(grnTargetPo)} title={`Post 3-Way Matched GRN — ${grnTargetPo?.poNumber ?? ''}`} onClose={() => setGrnTargetPo(null)}>
        <form onSubmit={handlePostGrn} className="space-y-4">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Vendor Invoice Number</label>
            <input value={grnVendorInv} onChange={(e) => setGrnVendorInv(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
          </div>
          <div className="space-y-3">
            {grnLines.map((line, idx) => (
              <div key={line.purchaseOrderLineId} className="p-3 rounded-xl border border-secondary-200 dark:border-slate-800 space-y-2">
                <div className="flex justify-between text-xs font-bold">
                  <span>{line.itemCode} — {line.itemName}</span>
                  <span className="text-secondary-500">Max Remaining: {line.remaining}</span>
                </div>
                <div className="grid grid-cols-3 gap-2">
                  <input
                    type="number"
                    min="0"
                    max={line.remaining}
                    value={line.quantityReceived}
                    onChange={(e) =>
                      setGrnLines((prev) => prev.map((l, i) => (i === idx ? { ...l, quantityReceived: e.target.value } : l)))
                    }
                    placeholder="Qty Received"
                    className="input-field py-1.5 text-xs font-mono"
                    required
                  />
                  <input
                    value={line.batchNumber}
                    onChange={(e) =>
                      setGrnLines((prev) => prev.map((l, i) => (i === idx ? { ...l, batchNumber: e.target.value } : l)))
                    }
                    placeholder="Batch / Lot #"
                    className="input-field py-1.5 text-xs font-mono"
                  />
                  <input
                    type="date"
                    value={line.expiryDate}
                    onChange={(e) =>
                      setGrnLines((prev) => prev.map((l, i) => (i === idx ? { ...l, expiryDate: e.target.value } : l)))
                    }
                    className="input-field py-1.5 text-xs"
                  />
                </div>
              </div>
            ))}
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer disabled:opacity-50">
            Post GRN &amp; Accrue Accounts Payable
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

'use client';

import React, { useCallback, useEffect, useState } from 'react';
import { Banknote, Calculator, CreditCard, Percent, Plus, Receipt, RefreshCw, RotateCcw } from 'lucide-react';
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
  newIdempotencyKey,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface ChargeItem {
  id: string;
  branchId?: string | null;
  itemCode: string;
  name: string;
  serviceCategory: string;
  cptCode?: string | null;
  unitPrice: number;
  taxRatePct: number;
}

interface ErpInvoice {
  id: string;
  invoiceNumber: string;
  patientId: string;
  status: string;
  currency: string;
  totalAmount: number;
  paidAmount: number;
  balanceDue: number;
  issuedAtUtc: string;
  lines: { id: string; sourceModule: string; description: string; quantity: number; unitPrice: number; lineTotal: number }[];
}

export default function ErpBillingPage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canManageTariffs = useErpPermission('billing.tariff.manage');
  const canDiscount = useErpPermission('billing.discount.approve');
  const canRefund = useErpPermission('billing.refund.approve');
  const [tab, setTab] = useState<'invoices' | 'tariffs' | 'shifts'>('invoices');
  const [invoices, setInvoices] = useState<ErpInvoice[]>([]);
  const [tariffs, setTariffs] = useState<ChargeItem[]>([]);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  // Create invoice modal
  const [createOpen, setCreateOpen] = useState(false);
  const [pickedPatient, setPickedPatient] = useState<PickedPatient | null>(null);
  const [selectedTariffCode, setSelectedTariffCode] = useState('');
  const [lineQty, setLineQty] = useState(1);

  // Collect payment modal
  const [payInvoice, setPayInvoice] = useState<ErpInvoice | null>(null);
  const [payAmount, setPayAmount] = useState('');
  const [payMethod, setPayMethod] = useState('CASH');

  // Discount modal
  const [discountInvoice, setDiscountInvoice] = useState<ErpInvoice | null>(null);
  const [discountAmount, setDiscountAmount] = useState('');

  // Refund modal
  const [refundInvoice, setRefundInvoice] = useState<ErpInvoice | null>(null);
  const [refundAmount, setRefundAmount] = useState('');
  const [refundMethod, setRefundMethod] = useState('CASH');

  // Stripe PaymentIntent modal
  const [stripeResult, setStripeResult] = useState<{ invoiceNumber: string; paymentIntentId: string; clientSecret: string } | null>(null);

  // Upsert Charge Master modal
  const [tariffModal, setTariffModal] = useState(false);
  const [tCode, setTCode] = useState('');
  const [tName, setTName] = useState('');
  const [tCategory, setTCategory] = useState('CONSULTATION');
  const [tCpt, setTCpt] = useState('');
  const [tPrice, setTPrice] = useState('75');
  const [tTaxPct, setTTaxPct] = useState('0');
  const [tGlCode, setTGlCode] = useState('4010');
  const [tBranchOnly, setTBranchOnly] = useState(false);

  // Cashier shift
  const [openingFloat, setOpeningFloat] = useState('200');
  const [activeShiftId, setActiveShiftId] = useState<string>('');
  const [countedCash, setCountedCash] = useState('');

  const loadAll = useCallback(async () => {
    try {
      const [invRes, tarRes] = await Promise.all([
        erpV1Api.getErpInvoices({ pageSize: 30 }),
        erpV1Api.getChargeMaster(),
      ]);
      setInvoices((invRes.data?.data?.items ?? []) as ErpInvoice[]);
      const tarList = (tarRes.data?.data ?? []) as ChargeItem[];
      setTariffs(tarList);
      if (tarList.length > 0) setSelectedTariffCode((prev) => prev || tarList[0].itemCode);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to load ERP billing data.') });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadAll();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadAll]);

  const handleCreateInvoice = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pickedPatient) return;
    try {
      await erpV1Api.createErpInvoice({
        branchId: activeBranchId || undefined,
        patientId: pickedPatient.id,
        lines: [{ chargeMasterCode: selectedTariffCode, quantity: lineQty }],
      });
      setBanner({ tone: 'success', message: 'Itemized ERP invoice created.' });
      setCreateOpen(false);
      setPickedPatient(null);
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleCollectPayment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!payInvoice) return;
    try {
      await erpV1Api.collectInvoicePayment(
        payInvoice.id,
        {
          amount: Number(payAmount),
          paymentMethod: payMethod,
          cashierShiftId: activeShiftId || null,
        },
        newIdempotencyKey('PAY')
      );
      setBanner({ tone: 'success', message: `Collected $${Number(payAmount).toFixed(2)} via ${payMethod} (idempotent).` });
      setPayInvoice(null);
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleApplyDiscount = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!discountInvoice) return;
    try {
      await erpV1Api.applyInvoiceDiscount(discountInvoice.id, { amount: Number(discountAmount) });
      setBanner({ tone: 'success', message: `Applied $${Number(discountAmount).toFixed(2)} discount on ${discountInvoice.invoiceNumber}.` });
      setDiscountInvoice(null);
      setDiscountAmount('');
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleRefundPayment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!refundInvoice) return;
    try {
      await erpV1Api.refundInvoicePayment(
        refundInvoice.id,
        { amount: Number(refundAmount), paymentMethod: refundMethod },
        newIdempotencyKey('RFD')
      );
      setBanner({ tone: 'warning', message: `Processed $${Number(refundAmount).toFixed(2)} refund on ${refundInvoice.invoiceNumber}.` });
      setRefundInvoice(null);
      setRefundAmount('');
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const handleCreateStripeIntent = async (inv: ErpInvoice) => {
    try {
      const res = await erpV1Api.createInvoiceStripeIntent(inv.id);
      const data = res.data?.data as { paymentIntentId: string; clientSecret: string } | undefined;
      if (data) {
        setStripeResult({
          invoiceNumber: inv.invoiceNumber,
          paymentIntentId: data.paymentIntentId,
          clientSecret: data.clientSecret,
        });
      }
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Unable to create Stripe PaymentIntent.') });
    }
  };

  const handleUpsertTariff = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await erpV1Api.upsertChargeMasterItem({
        branchId: tBranchOnly ? (activeBranchId || undefined) : undefined,
        itemCode: tCode.trim(),
        name: tName.trim(),
        serviceCategory: tCategory,
        cptCode: tCpt.trim() || undefined,
        unitPrice: Number(tPrice) || 0,
        taxRatePct: Number(tTaxPct) || 0,
        glRevenueAccountCode: tGlCode.trim() || undefined,
      });
      setTariffModal(false);
      setTCode('');
      setTName('');
      setTCpt('');
      setBanner({ tone: 'success', message: 'Charge Master tariff item saved.' });
      await loadAll();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err) });
    }
  };

  const totalBilled = invoices.reduce((s, i) => s + i.totalAmount, 0);
  const totalCollected = invoices.reduce((s, i) => s + i.paidAmount, 0);
  const totalOutstanding = invoices.reduce((s, i) => s + i.balanceDue, 0);

  return (
    <div>
      <ErpPageHeader
        title="ERP Billing, Tariffs & Cashier Shifts"
        subtitle="Itemized cross-module invoices, branch tariff overrides, idempotent payments, cashier variance & QuestPDF receipts"
        actions={
          <>
            <button
              type="button"
              onClick={() => setCreateOpen(true)}
              className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
            >
              <Plus className="w-4 h-4" /> New Invoice
            </button>
            <button type="button" onClick={() => void loadAll()} className="p-2 rounded-xl bg-secondary-100 dark:bg-slate-800 cursor-pointer">
              <RefreshCw className="w-4 h-4" />
            </button>
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      <div className="grid grid-cols-1 sm:grid-cols-3 gap-4 mb-6">
        <KpiCard label="Total Billed" value={`$${totalBilled.toFixed(2)}`} icon={Receipt} tone="blue" />
        <KpiCard label="Total Collected" value={`$${totalCollected.toFixed(2)}`} icon={Banknote} tone="emerald" />
        <KpiCard label="Balance Due" value={`$${totalOutstanding.toFixed(2)}`} icon={Calculator} tone="amber" />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'invoices', label: `Itemized Invoices (${invoices.length})` },
          { id: 'tariffs', label: `Charge Master (${tariffs.length})` },
          { id: 'shifts', label: 'Cashier Shift Reconciliation' },
        ]}
      />

      {tab === 'invoices' && (
        <div className="glass-card rounded-2xl overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
              <tr>
                <th className="px-4 py-3">Invoice #</th>
                <th className="px-4 py-3">Services</th>
                <th className="px-4 py-3 text-right">Total</th>
                <th className="px-4 py-3 text-right">Paid</th>
                <th className="px-4 py-3 text-right">Balance</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
              {invoices.map((inv) => (
                <tr key={inv.id}>
                  <td className="px-4 py-3 font-black text-secondary-900 dark:text-white">{inv.invoiceNumber}</td>
                  <td className="px-4 py-3 text-secondary-500 max-w-xs truncate">
                    {inv.lines.map((l) => `[${l.sourceModule}] ${l.description}`).join('; ') || '—'}
                  </td>
                  <td className="px-4 py-3 text-right font-bold">${inv.totalAmount.toFixed(2)}</td>
                  <td className="px-4 py-3 text-right text-emerald-600 font-bold">${inv.paidAmount.toFixed(2)}</td>
                  <td className="px-4 py-3 text-right text-red-600 font-bold">${inv.balanceDue.toFixed(2)}</td>
                  <td className="px-4 py-3"><StatusBadge status={inv.status} /></td>
                  <td className="px-4 py-3 text-right">
                    <div className="inline-flex items-center gap-1.5 flex-wrap justify-end">
                      {inv.balanceDue > 0 && inv.status !== 'VOID' && (
                        <>
                          <button
                            type="button"
                            onClick={() => {
                              setPayInvoice(inv);
                              setPayAmount(inv.balanceDue.toFixed(2));
                            }}
                            className="px-2.5 py-1 rounded-lg bg-primary-600 text-white font-bold cursor-pointer"
                          >
                            Collect
                          </button>
                          <button
                            type="button"
                            onClick={() => void handleCreateStripeIntent(inv)}
                            className="px-2 py-1 rounded-lg bg-indigo-600 text-white font-bold cursor-pointer inline-flex items-center gap-1"
                            title="Create Stripe PaymentIntent"
                          >
                            <CreditCard className="w-3 h-3" /> Stripe
                          </button>
                          {canDiscount && (
                            <button
                              type="button"
                              onClick={() => {
                                setDiscountInvoice(inv);
                                setDiscountAmount('10.00');
                              }}
                              className="px-2 py-1 rounded-lg bg-amber-100 dark:bg-amber-950/40 text-amber-800 dark:text-amber-300 font-bold cursor-pointer inline-flex items-center gap-1"
                              title="Apply Discount"
                            >
                              <Percent className="w-3 h-3" /> Disc
                            </button>
                          )}
                        </>
                      )}
                      {canRefund && inv.paidAmount > 0 && (
                        <button
                          type="button"
                          onClick={() => {
                            setRefundInvoice(inv);
                            setRefundAmount(inv.paidAmount.toFixed(2));
                          }}
                          className="px-2 py-1 rounded-lg bg-red-100 dark:bg-red-950/40 text-red-700 dark:text-red-300 font-bold cursor-pointer inline-flex items-center gap-1"
                          title="Refund Payment"
                        >
                          <RotateCcw className="w-3 h-3" /> Refund
                        </button>
                      )}
                      <PdfActionButton
                        label="PDF"
                        fileName={`${inv.invoiceNumber}.pdf`}
                        fetchPdf={() => erpV1Api.downloadInvoicePdf(inv.id)}
                      />
                    </div>
                  </td>
                </tr>
              ))}
              {invoices.length === 0 && (
                <tr><td colSpan={7} className="px-4 py-8 text-center text-secondary-400">No ERP invoices yet.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {tab === 'tariffs' && (
        <div className="space-y-4">
          {canManageTariffs && (
            <div className="flex justify-end">
              <button
                type="button"
                onClick={() => setTariffModal(true)}
                className="px-4 py-2 rounded-xl bg-primary-600 text-white text-xs font-extrabold inline-flex items-center gap-1.5 cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" /> Add / Update Charge Item
              </button>
            </div>
          )}
          <div className="glass-card rounded-2xl overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-secondary-50/80 dark:bg-slate-900/60 text-secondary-500 uppercase font-extrabold">
                <tr>
                  <th className="px-4 py-3">Item Code</th>
                  <th className="px-4 py-3">Service Name</th>
                  <th className="px-4 py-3">Category</th>
                  <th className="px-4 py-3">CPT</th>
                  <th className="px-4 py-3">Scope</th>
                  <th className="px-4 py-3 text-right">Unit Price</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800">
                {tariffs.map((t) => (
                  <tr key={t.id}>
                    <td className="px-4 py-3 font-mono font-bold text-primary-600">{t.itemCode}</td>
                    <td className="px-4 py-3 font-bold">{t.name}</td>
                    <td className="px-4 py-3">{t.serviceCategory}</td>
                    <td className="px-4 py-3 font-mono">{t.cptCode || '—'}</td>
                    <td className="px-4 py-3">{t.branchId ? 'Branch Override' : 'Org Default'}</td>
                    <td className="px-4 py-3 text-right font-black">${t.unitPrice.toFixed(2)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'shifts' && (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-6 max-w-3xl">
          <div className="glass-card rounded-2xl p-6 space-y-4">
            <h3 className="text-sm font-black">Open Cashier Shift</h3>
            <div>
              <label className="block text-xs font-bold mb-1">Opening Cash Float ($)</label>
              <input type="number" value={openingFloat} onChange={(e) => setOpeningFloat(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <button
              type="button"
              onClick={async () => {
                try {
                  const res = await erpV1Api.openCashierShift({ openingFloat: Number(openingFloat), branchId: activeBranchId || undefined });
                  const id = res.data?.data?.id as string;
                  setActiveShiftId(id);
                  setBanner({ tone: 'success', message: `Cashier shift opened (${id.slice(0, 8)}). Cash payments will link automatically.` });
                } catch (err) {
                  setBanner({ tone: 'error', message: extractApiError(err) });
                }
              }}
              className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer"
            >
              Open Shift
            </button>
          </div>

          <div className="glass-card rounded-2xl p-6 space-y-4">
            <h3 className="text-sm font-black">Close & Reconcile Shift</h3>
            <div>
              <label className="block text-xs font-bold mb-1">Shift ID</label>
              <input value={activeShiftId} onChange={(e) => setActiveShiftId(e.target.value)} className="input-field w-full py-2 text-xs font-mono" placeholder="Auto-filled on open" />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Counted Cash in Drawer ($)</label>
              <input type="number" step="0.01" value={countedCash} onChange={(e) => setCountedCash(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <button
              type="button"
              onClick={async () => {
                if (!activeShiftId) return;
                try {
                  const res = await erpV1Api.closeCashierShift(activeShiftId, { countedCash: Number(countedCash) });
                  const s = res.data?.data;
                  setBanner({
                    tone: Number(s?.variance) === 0 ? 'success' : 'warning',
                    message: `Shift closed — Expected $${Number(s?.expectedCash ?? 0).toFixed(2)}, Counted $${Number(s?.countedCash ?? 0).toFixed(2)}, Variance $${Number(s?.variance ?? 0).toFixed(2)}`,
                  });
                } catch (err) {
                  setBanner({ tone: 'error', message: extractApiError(err) });
                }
              }}
              className="w-full py-2.5 rounded-xl bg-secondary-900 dark:bg-white text-white dark:text-slate-900 text-xs font-extrabold cursor-pointer"
            >
              Close Shift & Compute Variance
            </button>
          </div>
        </div>
      )}

      <ErpModal open={createOpen} title="Create Itemized ERP Invoice" onClose={() => setCreateOpen(false)}>
        <form onSubmit={handleCreateInvoice} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Patient (MPI)</label>
            <PatientMpiPicker selected={pickedPatient} onSelect={setPickedPatient} />
          </div>
          <div className="grid grid-cols-3 gap-3">
            <div className="col-span-2">
              <label className="block text-xs font-bold mb-1">Charge Master Item</label>
              <select value={selectedTariffCode} onChange={(e) => setSelectedTariffCode(e.target.value)} className="input-field w-full py-2 text-xs">
                {tariffs.map((t) => (
                  <option key={t.id} value={t.itemCode}>{t.itemCode} — {t.name} (${t.unitPrice.toFixed(2)})</option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Qty</label>
              <input type="number" min={1} value={lineQty} onChange={(e) => setLineQty(Number(e.target.value))} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Create Invoice
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!payInvoice} title={`Collect Payment — ${payInvoice?.invoiceNumber}`} onClose={() => setPayInvoice(null)}>
        <form onSubmit={handleCollectPayment} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Amount ($)</label>
              <input type="number" step="0.01" min="0.01" value={payAmount} onChange={(e) => setPayAmount(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Payment Method</label>
              <select value={payMethod} onChange={(e) => setPayMethod(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="CASH">CASH</option>
                <option value="CARD_POS">CARD_POS</option>
                <option value="BANK_TRANSFER">BANK_TRANSFER</option>
                <option value="MOBILE_WALLET">MOBILE_WALLET</option>
              </select>
            </div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-emerald-600 text-white text-xs font-extrabold cursor-pointer">
            Confirm Idempotent Payment
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!discountInvoice} title={`Apply Discount — ${discountInvoice?.invoiceNumber}`} onClose={() => setDiscountInvoice(null)}>
        <form onSubmit={handleApplyDiscount} className="space-y-4">
          <div>
            <label className="block text-xs font-bold mb-1">Discount Amount ($)</label>
            <input type="number" step="0.01" min="0" value={discountAmount} onChange={(e) => setDiscountAmount(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-amber-600 text-white text-xs font-extrabold cursor-pointer">
            Apply Approved Discount
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!refundInvoice} title={`Refund Payment — ${refundInvoice?.invoiceNumber}`} onClose={() => setRefundInvoice(null)}>
        <form onSubmit={handleRefundPayment} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Refund Amount ($)</label>
              <input type="number" step="0.01" min="0.01" max={refundInvoice?.paidAmount} value={refundAmount} onChange={(e) => setRefundAmount(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Refund Method</label>
              <select value={refundMethod} onChange={(e) => setRefundMethod(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="CASH">CASH</option>
                <option value="CARD_POS">CARD_POS</option>
                <option value="BANK_TRANSFER">BANK_TRANSFER</option>
              </select>
            </div>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-red-600 text-white text-xs font-extrabold cursor-pointer">
            Execute Idempotent Refund
          </button>
        </form>
      </ErpModal>

      <ErpModal open={!!stripeResult} title={`Stripe PaymentIntent — ${stripeResult?.invoiceNumber}`} onClose={() => setStripeResult(null)}>
        <div className="space-y-3 text-xs">
          <p className="text-secondary-500">Use this Stripe PaymentIntent in your Stripe Elements checkout; settlement will auto-post via the verified `/api/v1/billing/webhooks/stripe` webhook.</p>
          <div className="p-3 rounded-xl bg-secondary-50 dark:bg-slate-950 font-mono break-all space-y-1.5">
            <p><strong>PaymentIntent ID:</strong> {stripeResult?.paymentIntentId}</p>
            <p><strong>Client Secret:</strong> {stripeResult?.clientSecret}</p>
          </div>
        </div>
      </ErpModal>

      <ErpModal open={tariffModal} title="Add / Update Charge Master Item" onClose={() => setTariffModal(false)}>
        <form onSubmit={handleUpsertTariff} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1">Item Code</label>
              <input value={tCode} onChange={(e) => setTCode(e.target.value)} placeholder="PROC-ECG-01" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Category</label>
              <select value={tCategory} onChange={(e) => setTCategory(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="CONSULTATION">CONSULTATION</option>
                <option value="PROCEDURE">PROCEDURE</option>
                <option value="LAB">LAB</option>
                <option value="RADIOLOGY">RADIOLOGY</option>
                <option value="PHARMACY">PHARMACY</option>
                <option value="BED">BED</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-xs font-bold mb-1">Service Name</label>
            <input value={tName} onChange={(e) => setTName(e.target.value)} placeholder="12-Lead Electrocardiogram (ECG)" className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-xs font-bold mb-1">Unit Price ($)</label>
              <input type="number" step="0.01" min="0" value={tPrice} onChange={(e) => setTPrice(e.target.value)} className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">Tax %</label>
              <input type="number" step="0.1" min="0" max="50" value={tTaxPct} onChange={(e) => setTTaxPct(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1">CPT / GL Code</label>
              <input value={tCpt} onChange={(e) => setTCpt(e.target.value)} placeholder="93000" className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <div className="grid grid-cols-2 gap-3 items-center">
            <div>
              <label className="block text-xs font-bold mb-1">GL Revenue Account</label>
              <input value={tGlCode} onChange={(e) => setTGlCode(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
            <label className="flex items-center gap-2 text-xs font-bold pt-4 cursor-pointer">
              <input type="checkbox" checked={tBranchOnly} onChange={(e) => setTBranchOnly(e.target.checked)} />
              Branch-specific price override
            </label>
          </div>
          <button type="submit" className="w-full py-2.5 rounded-xl bg-primary-600 text-white text-xs font-extrabold cursor-pointer">
            Save Charge Master Item
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

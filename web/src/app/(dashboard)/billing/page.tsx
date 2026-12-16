'use client';

import { useEffect, useState } from 'react';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { fetchInvoices } from '@/presentation/store/slices/billingSlice';
import { CreditCard, Download, FileText, CheckCircle, Clock, AlertCircle, X } from 'lucide-react';
import api from '@/core/api';
import { Card } from '@/presentation/components/Card';
import { Button } from '@/presentation/components/Button';

export default function BillingPage() {
  const dispatch = useAppDispatch();
  const { invoices, isLoading } = useAppSelector((state) => state.billing);
  const { user } = useAppSelector((state) => state.auth);
  const [selectedInvoice, setSelectedInvoice] = useState<any | null>(null);
  const [paymentMessage, setPaymentMessage] = useState<string | null>(null);
  const [paymentError, setPaymentError] = useState<string | null>(null);
  const [isPaying, setIsPaying] = useState<string | null>(null);

  const isAdmin = user?.role === 'Admin';

  useEffect(() => {
    if (user?.id) {
      // Admin sees all clinic invoices; Patient sees own invoices resolved securely by JWT
      dispatch(fetchInvoices({}));
    }
  }, [dispatch, user]);

  const handlePayClick = (invoice: any) => {
    setSelectedInvoice(invoice);
    setPaymentMessage(null);
    setPaymentError(null);
  };

  const handleStripeCheckout = async () => {
    if (!selectedInvoice) return;
    setIsPaying(selectedInvoice.id);
    setPaymentError(null);
    try {
      const res = await api.post(`/billing/invoices/${selectedInvoice.id}/pay`);
      const clientSecret = res.data?.data?.clientSecret;
      if (clientSecret) {
        setPaymentMessage(
          'PaymentIntent created securely via Stripe. Invoice settlement is confirmed automatically once Stripe webhook verification succeeds.'
        );
      }
      dispatch(fetchInvoices({}));
    } catch (err: any) {
      setPaymentError(
        err.response?.data?.message ||
          'Online Stripe checkout is unavailable right now. Please contact front-desk billing.'
      );
    } finally {
      setIsPaying(null);
    }
  };

  const handleAdminMarkPaid = async () => {
    if (!selectedInvoice) return;
    setIsPaying(selectedInvoice.id);
    setPaymentError(null);
    try {
      await api.post(`/billing/invoices/${selectedInvoice.id}/mark-paid`);
      setPaymentMessage('Invoice settled (Cash / POS) and any pending appointment confirmed.');
      dispatch(fetchInvoices({}));
    } catch (err: any) {
      setPaymentError(err.response?.data?.message || 'Failed to settle invoice.');
    } finally {
      setIsPaying(null);
    }
  };

  const totalOutstanding = invoices
    .filter((inv) => inv.status === 'Unpaid')
    .reduce((sum, inv) => sum + inv.amount, 0);

  const totalPaid = invoices
    .filter((inv) => inv.status === 'Paid')
    .reduce((sum, inv) => sum + inv.amount, 0);

  const paidInvoices = invoices.filter((inv) => inv.status === 'Paid');
  const lastPayment = paidInvoices.length > 0
    ? new Date(Math.max(...paidInvoices.map((inv) => new Date(inv.paidAt || inv.dueDate).getTime()))).toLocaleDateString('en-US', { month: 'short', day: 'numeric' })
    : 'N/A';

  const getStatusStyle = (status: string) => {
    switch (status) {
      case 'Paid': return 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border border-emerald-500/20';
      case 'Unpaid': return 'bg-amber-500/10 text-amber-600 dark:text-amber-400 border border-amber-500/20';
      default: return 'bg-slate-500/10 text-slate-600 dark:text-slate-400 border border-slate-500/20';
    }
  };

  return (
    <div className="space-y-8 animate-fadeIn duration-300">
      <div className="flex justify-between items-center">
        <div>
          <h2 className="text-3xl font-black tracking-tight text-slate-900 dark:text-white">
            Billing & Invoices
          </h2>
          <p className="text-xs font-semibold text-secondary-500 dark:text-secondary-400 mt-1 uppercase tracking-wider">
            Manage your patient balances, medical invoices, and transaction histories
          </p>
        </div>
      </div>

      <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
        <div className="relative overflow-hidden rounded-2xl bg-gradient-to-br from-primary-600 via-primary-750 to-teal-700 p-6 text-white shadow-xl shadow-primary-500/15 hover:shadow-primary-500/25 hover:scale-[1.01] transition-all duration-300 group">
          <div className="absolute -right-4 -bottom-4 w-32 h-32 opacity-15 group-hover:scale-110 transition-transform">
            <CreditCard className="w-full h-full text-white" />
          </div>
          <p className="text-teal-150 text-xs font-black uppercase tracking-widest mb-1.5">Total Outstanding</p>
          <h3 className="text-3.5xl font-black">${totalOutstanding.toFixed(2)}</h3>
        </div>

        <Card className="hover:scale-[1.01] transition-all duration-300">
          <div className="flex justify-between items-start">
            <div>
              <p className="text-secondary-400 dark:text-secondary-500 text-xs font-black uppercase tracking-widest mb-1.5">Total Paid</p>
              <h3 className="text-3.5xl font-black text-slate-900 dark:text-white">${totalPaid.toFixed(2)}</h3>
            </div>
            <div className="p-3.5 bg-emerald-500/10 rounded-2xl border border-emerald-500/20 shadow-sm">
              <CheckCircle className="w-5.5 h-5.5 text-emerald-500 dark:text-emerald-400" />
            </div>
          </div>
        </Card>

        <Card className="hover:scale-[1.01] transition-all duration-300">
          <div className="flex justify-between items-start">
            <div>
              <p className="text-secondary-400 dark:text-secondary-500 text-xs font-black uppercase tracking-widest mb-1.5">Last Payment</p>
              <h3 className="text-3.5xl font-black text-slate-900 dark:text-white">{lastPayment}</h3>
            </div>
            <div className="p-3.5 bg-primary-500/10 rounded-2xl border border-primary-500/20 shadow-sm">
              <Clock className="w-5.5 h-5.5 text-primary-500 dark:text-primary-400" />
            </div>
          </div>
        </Card>
      </div>

      <Card className="overflow-hidden border border-secondary-200/40 dark:border-slate-805/40 p-0 rounded-3xl">
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-secondary-50/50 dark:bg-slate-950/40 border-b border-secondary-200/30 dark:border-slate-805/30">
                <th className="px-6 py-4.5 text-[10px] font-black text-secondary-400 dark:text-secondary-500 uppercase tracking-widest">Invoice</th>
                <th className="px-6 py-4.5 text-[10px] font-black text-secondary-400 dark:text-secondary-500 uppercase tracking-widest">Date</th>
                <th className="px-6 py-4.5 text-[10px] font-black text-secondary-400 dark:text-secondary-500 uppercase tracking-widest">Amount</th>
                <th className="px-6 py-4.5 text-[10px] font-black text-secondary-400 dark:text-secondary-500 uppercase tracking-widest">Status</th>
                <th className="px-6 py-4.5 text-[10px] font-black text-secondary-400 dark:text-secondary-500 uppercase tracking-widest text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-secondary-100/50 dark:divide-slate-805/40">
              {invoices.map((inv) => (
                <tr key={inv.id} className="hover:bg-secondary-50/30 dark:hover:bg-slate-950/20 transition-colors">
                  <td className="px-6 py-4.5">
                    <div className="flex items-center">
                      <div className="p-2.5 rounded-xl bg-secondary-100/60 dark:bg-slate-800/60 border border-secondary-200/30 dark:border-slate-805/40 mr-3">
                        <FileText className="w-4.5 h-4.5 text-secondary-500 dark:text-secondary-400" />
                      </div>
                      <span className="text-xs font-black text-slate-800 dark:text-slate-200">#{inv.id.slice(0, 8).toUpperCase()}</span>
                    </div>
                  </td>
                  <td className="px-6 py-4.5 text-xs text-secondary-500 dark:text-secondary-400 font-semibold">{new Date(inv.dueDate).toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' })}</td>
                  <td className="px-6 py-4.5 text-sm font-black text-slate-900 dark:text-white">${inv.amount.toFixed(2)}</td>
                  <td className="px-6 py-4.5">
                    <span className={`px-3 py-1.5 rounded-xl text-[10px] font-black uppercase tracking-wider border ${getStatusStyle(inv.status)}`}>
                      {inv.status}
                    </span>
                  </td>
                  <td className="px-6 py-4.5 text-right space-x-2">
                    {inv.status === 'Unpaid' && (
                      <Button 
                        variant="primary"
                        size="sm"
                        onClick={() => handlePayClick(inv)}
                      >
                        Pay Now
                      </Button>
                    )}
                    <button className="p-2.5 rounded-xl text-secondary-400 hover:text-primary-500 hover:bg-secondary-50 dark:hover:bg-slate-950/40 border border-transparent hover:border-secondary-200/40 dark:hover:border-slate-805/40 transition-all cursor-pointer">
                      <Download className="w-4.5 h-4.5" />
                    </button>
                  </td>
                </tr>
              ))}
              
              {invoices.length === 0 && !isLoading && (
                <tr>
                  <td colSpan={5} className="px-6 py-16 text-center">
                    <div className="flex flex-col items-center justify-center space-y-3">
                      <div className="p-4 rounded-3xl bg-secondary-50 dark:bg-slate-950 border border-secondary-200/40 dark:border-slate-805/40 text-secondary-300 dark:text-secondary-700">
                        <AlertCircle className="w-8 h-8 opacity-70" />
                      </div>
                      <p className="text-xs font-bold text-secondary-500 dark:text-secondary-400 uppercase tracking-widest">No Invoices Found</p>
                    </div>
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      </Card>

      {/* PCI-Safe Settlement / Stripe Checkout Modal */}
      {selectedInvoice && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div 
            className="absolute inset-0 bg-slate-900/60 backdrop-blur-md transition-opacity duration-300"
            onClick={() => !isPaying && setSelectedInvoice(null)}
          />

          <Card className="relative w-full max-w-md bg-white/90 dark:bg-slate-950/90 border border-secondary-200/40 dark:border-slate-805/40 shadow-2xl rounded-3xl overflow-hidden z-10 p-0 transition-all duration-350 animate-scaleIn">
            <div className="p-6 bg-gradient-to-br from-primary-600 via-primary-750 to-teal-700 text-white relative">
              <button 
                type="button"
                className="absolute top-4 right-4 p-1.5 rounded-full hover:bg-white/10 text-white/80 hover:text-white transition-colors cursor-pointer"
                onClick={() => setSelectedInvoice(null)}
                disabled={!!isPaying}
              >
                <X className="w-5 h-5" />
              </button>
              <p className="text-[10px] text-teal-205 font-black uppercase tracking-widest mb-1">Secure Billing Settlement</p>
              <h3 className="text-lg font-black tracking-tight">Invoice #{selectedInvoice.id.slice(0, 8).toUpperCase()}</h3>
              <div className="mt-4 flex justify-between items-baseline">
                <span className="text-xs text-white/70 font-semibold">Total Amount:</span>
                <span className="text-2xl font-black">${selectedInvoice.amount.toFixed(2)}</span>
              </div>
            </div>

            <div className="p-6 space-y-4">
              {paymentMessage && (
                <div className="p-4 rounded-2xl bg-emerald-500/10 border border-emerald-500/20 text-emerald-700 dark:text-emerald-300 text-xs font-semibold">
                  {paymentMessage}
                </div>
              )}

              {paymentError && (
                <div className="p-4 rounded-2xl bg-red-500/10 border border-red-500/20 text-red-700 dark:text-red-300 text-xs font-semibold">
                  {paymentError}
                </div>
              )}

              <p className="text-xs text-secondary-600 dark:text-secondary-400 leading-relaxed">
                For PCI-DSS compliance, card details are never stored or collected in raw form fields. Online card checkout uses tokenized Stripe PaymentIntents verified via webhook.
              </p>
            </div>

            <div className="p-6 bg-secondary-50/50 dark:bg-slate-950/40 border-t border-secondary-100/50 dark:border-slate-805/30 flex justify-between items-center gap-3">
              <Button 
                type="button" 
                variant="outline"
                className="flex-1 rounded-xl text-xs py-2.5 font-bold"
                onClick={() => setSelectedInvoice(null)}
                disabled={!!isPaying}
              >
                Close
              </Button>
              {isAdmin ? (
                <Button 
                  type="button"
                  variant="primary"
                  className="flex-1 rounded-xl text-xs py-2.5 font-bold"
                  onClick={handleAdminMarkPaid}
                  isLoading={!!isPaying}
                >
                  Mark Paid (Cash/POS)
                </Button>
              ) : (
                <Button 
                  type="button"
                  variant="primary"
                  className="flex-1 rounded-xl text-xs py-2.5 font-bold"
                  onClick={handleStripeCheckout}
                  isLoading={!!isPaying}
                >
                  Start Stripe Checkout
                </Button>
              )}
            </div>
          </Card>
        </div>
      )}
    </div>
  );
}


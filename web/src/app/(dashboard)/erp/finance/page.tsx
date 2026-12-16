'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  BookOpen,
  CheckCircle2,
  DollarSign,
  Lock,
  Plus,
  RefreshCw,
  Scale,
  Trash2,
  TrendingUp,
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

interface GlAccount {
  id: string;
  accountCode: string;
  name: string;
  accountType: string;
  normalBalance: string;
  isActive: boolean;
}

interface JournalLine {
  id: string;
  accountCode: string;
  accountName: string;
  debit: number;
  credit: number;
  description?: string | null;
}

interface JournalEntry {
  id: string;
  entryNumber: string;
  entryDate: string;
  sourceModule: string;
  memo: string;
  totalDebit: number;
  totalCredit: number;
  status: string;
  postedAtUtc: string;
  lines: JournalLine[];
}

interface TrialBalanceRow {
  accountCode: string;
  accountName: string;
  accountType: string;
  totalDebit: number;
  totalCredit: number;
  netBalance: number;
}

interface TrialBalance {
  asOfDate: string;
  grandTotalDebit: number;
  grandTotalCredit: number;
  isBalanced: boolean;
  rows: TrialBalanceRow[];
}

interface IncomeStatement {
  fromDate: string;
  toDate: string;
  totalRevenue: number;
  totalExpenses: number;
  netIncome: number;
  revenueLines: TrialBalanceRow[];
  expenseLines: TrialBalanceRow[];
}

interface DraftJournalLine {
  accountCode: string;
  debit: string;
  credit: string;
  description: string;
}

const todayIso = () => new Date().toISOString().slice(0, 10);
const monthStartIso = () => {
  const now = new Date();
  return `${now.getUTCFullYear()}-${String(now.getUTCMonth() + 1).padStart(2, '0')}-01`;
};

const fmtMoney = (n: number) =>
  `$${n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function FinanceGlWorkspacePage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canPostJournal = useErpPermission('finance.journal.post');
  const canManageAccounts = useErpPermission('finance.account.manage');
  const canClosePeriod = useErpPermission('finance.period.close');

  const [tab, setTab] = useState<'reports' | 'journals' | 'accounts'>('reports');
  const [loading, setLoading] = useState(true);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [asOfDate, setAsOfDate] = useState(todayIso());
  const [pnlFrom, setPnlFrom] = useState(monthStartIso());
  const [pnlTo, setPnlTo] = useState(todayIso());
  const [sourceFilter, setSourceFilter] = useState('');

  const [trialBalance, setTrialBalance] = useState<TrialBalance | null>(null);
  const [incomeStatement, setIncomeStatement] = useState<IncomeStatement | null>(null);
  const [journals, setJournals] = useState<JournalEntry[]>([]);
  const [accounts, setAccounts] = useState<GlAccount[]>([]);
  const [expandedJournalId, setExpandedJournalId] = useState<string | null>(null);

  // Post Double-Entry Journal Modal
  const [journalModal, setJournalModal] = useState(false);
  const [jeDate, setJeDate] = useState(todayIso());
  const [jeMemo, setJeMemo] = useState('');
  const [jeLines, setJeLines] = useState<DraftJournalLine[]>([
    { accountCode: '1000', debit: '100.00', credit: '0', description: 'Debit line' },
    { accountCode: '4010', debit: '0', credit: '100.00', description: 'Credit line' },
  ]);
  const [submitting, setSubmitting] = useState(false);

  // Upsert GL Account Modal
  const [accountModal, setAccountModal] = useState(false);
  const [acctCode, setAcctCode] = useState('');
  const [acctName, setAcctName] = useState('');
  const [acctType, setAcctType] = useState('EXPENSE');

  // Close Fiscal Period Form
  const nowDate = new Date();
  const [closeYear, setCloseYear] = useState(String(nowDate.getUTCFullYear()));
  const [closeMonth, setCloseMonth] = useState(String(nowDate.getUTCMonth() + 1));

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [tbRes, pnlRes, jeRes, acctRes] = await Promise.all([
        erpV1Api.getTrialBalance(asOfDate),
        erpV1Api.getIncomeStatement(pnlFrom, pnlTo),
        erpV1Api.getGlJournals({ sourceModule: sourceFilter || undefined, page: 1, pageSize: 50 }),
        erpV1Api.getGlAccounts(),
      ]);
      setTrialBalance((tbRes.data?.data ?? null) as TrialBalance | null);
      setIncomeStatement((pnlRes.data?.data ?? null) as IncomeStatement | null);
      setJournals((jeRes.data?.data?.items ?? []) as JournalEntry[]);
      setAccounts((acctRes.data?.data ?? []) as GlAccount[]);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load Finance GL data.') });
    } finally {
      setLoading(false);
    }
  }, [asOfDate, pnlFrom, pnlTo, sourceFilter]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData, activeBranchId]);

  const draftTotalDebit = jeLines.reduce((acc, l) => acc + (parseFloat(l.debit) || 0), 0);
  const draftTotalCredit = jeLines.reduce((acc, l) => acc + (parseFloat(l.credit) || 0), 0);
  const isDraftBalanced =
    draftTotalDebit > 0 && Math.abs(draftTotalDebit - draftTotalCredit) < 0.005;

  const handlePostJournal = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!isDraftBalanced) {
      setBanner({ tone: 'error', message: 'Journal entry must be balanced (Total Debits == Total Credits > 0).' });
      return;
    }
    setSubmitting(true);
    try {
      await erpV1Api.postGlJournal(
        {
          branchId: activeBranchId || undefined,
          entryDate: jeDate,
          sourceModule: 'MANUAL',
          memo: jeMemo.trim(),
          lines: jeLines.map((l) => ({
            accountCode: l.accountCode.trim(),
            debit: parseFloat(l.debit) || 0,
            credit: parseFloat(l.credit) || 0,
            description: l.description.trim() || undefined,
          })),
        },
        newIdempotencyKey('JE')
      );
      setJournalModal(false);
      setJeMemo('');
      setBanner({ tone: 'success', message: 'Balanced double-entry journal posted to General Ledger.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to post journal entry.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleUpsertAccount = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.upsertGlAccount({
        accountCode: acctCode.trim(),
        name: acctName.trim(),
        accountType: acctType,
      });
      setAccountModal(false);
      setAcctCode('');
      setAcctName('');
      setBanner({ tone: 'success', message: 'Chart of Accounts entry saved.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to save GL account.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleClosePeriod = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.closeFiscalPeriod(parseInt(closeYear, 10), parseInt(closeMonth, 10));
      setBanner({
        tone: 'success',
        message: `Fiscal period ${closeYear}-${closeMonth.padStart(2, '0')} locked against further postings.`,
      });
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to close fiscal period.') });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="Finance General Ledger"
        subtitle="Double-entry accounting, automated sub-ledger journals, Trial Balance, P&L statement, and fiscal period locks"
        actions={
          <>
            <button
              type="button"
              onClick={() => void loadData()}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-700 text-secondary-700 dark:text-slate-200 hover:bg-secondary-50 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
              Refresh
            </button>
            {canManageAccounts && (
              <button
                type="button"
                onClick={() => setAccountModal(true)}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-secondary-900 dark:bg-slate-800 text-white hover:opacity-90 cursor-pointer"
              >
                <BookOpen className="w-3.5 h-3.5" />
                Add Account
              </button>
            )}
            {canPostJournal && (
              <button
                type="button"
                onClick={() => setJournalModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                Post Journal Entry
              </button>
            )}
          </>
        }
      />

      {banner && (
        <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />
      )}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard
          label="Total Debits"
          value={fmtMoney(trialBalance?.grandTotalDebit ?? 0)}
          sublabel={`As of ${trialBalance?.asOfDate ?? asOfDate}`}
          icon={DollarSign}
          tone="blue"
        />
        <KpiCard
          label="Total Credits"
          value={fmtMoney(trialBalance?.grandTotalCredit ?? 0)}
          sublabel={`${trialBalance?.rows.length ?? 0} active accounts`}
          icon={DollarSign}
          tone="teal"
        />
        <KpiCard
          label="Trial Balance"
          value={trialBalance ? (trialBalance.isBalanced ? 'BALANCED' : 'UNBALANCED') : '—'}
          sublabel="Sum(Debit) == Sum(Credit)"
          icon={Scale}
          tone={trialBalance?.isBalanced ? 'emerald' : 'red'}
        />
        <KpiCard
          label="Net Income (P&L)"
          value={fmtMoney(incomeStatement?.netIncome ?? 0)}
          sublabel={`Rev ${fmtMoney(incomeStatement?.totalRevenue ?? 0)} · Exp ${fmtMoney(incomeStatement?.totalExpenses ?? 0)}`}
          icon={TrendingUp}
          tone={(incomeStatement?.netIncome ?? 0) >= 0 ? 'emerald' : 'amber'}
        />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'reports', label: 'Trial Balance & P&L' },
          { id: 'journals', label: `Journal Entries (${journals.length})` },
          { id: 'accounts', label: `Chart of Accounts (${accounts.length}) & Period Close` },
        ]}
      />

      {tab === 'reports' && (
        <div className="grid grid-cols-1 xl:grid-cols-2 gap-6">
          {/* Trial Balance */}
          <div className="glass-card rounded-2xl p-5">
            <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
              <div>
                <h3 className="text-sm font-black text-secondary-900 dark:text-white">Trial Balance</h3>
                <p className="text-xs text-secondary-500">Cumulative account balances through selected date</p>
              </div>
              <div className="flex items-center gap-2">
                <input
                  type="date"
                  value={asOfDate}
                  onChange={(e) => setAsOfDate(e.target.value)}
                  className="input-field py-1.5 text-xs"
                />
                {trialBalance && (
                  <StatusBadge status={trialBalance.isBalanced ? 'BALANCED' : 'CRITICAL'} />
                )}
              </div>
            </div>
            <div className="overflow-x-auto">
              <table className="w-full text-xs">
                <thead>
                  <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                    <th className="py-2 pr-3">Account</th>
                    <th className="py-2 pr-3">Type</th>
                    <th className="py-2 pr-3 text-right">Debit</th>
                    <th className="py-2 pr-3 text-right">Credit</th>
                    <th className="py-2 text-right">Net</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/70">
                  {(trialBalance?.rows ?? []).length === 0 ? (
                    <tr>
                      <td colSpan={5} className="py-8 text-center text-secondary-400">
                        No posted general ledger balances yet.
                      </td>
                    </tr>
                  ) : (
                    (trialBalance?.rows ?? []).map((row) => (
                      <tr key={row.accountCode}>
                        <td className="py-2.5 pr-3 font-bold text-secondary-900 dark:text-white">
                          <span className="font-mono text-primary-600 dark:text-primary-400 mr-2">
                            {row.accountCode}
                          </span>
                          {row.accountName}
                        </td>
                        <td className="py-2.5 pr-3">
                          <StatusBadge status={row.accountType} />
                        </td>
                        <td className="py-2.5 pr-3 text-right font-mono">{fmtMoney(row.totalDebit)}</td>
                        <td className="py-2.5 pr-3 text-right font-mono">{fmtMoney(row.totalCredit)}</td>
                        <td className="py-2.5 text-right font-mono font-bold">{fmtMoney(row.netBalance)}</td>
                      </tr>
                    ))
                  )}
                </tbody>
                {trialBalance && trialBalance.rows.length > 0 && (
                  <tfoot>
                    <tr className="border-t-2 border-secondary-300 dark:border-slate-700 font-black">
                      <td colSpan={2} className="py-2.5">Grand Totals</td>
                      <td className="py-2.5 pr-3 text-right font-mono">{fmtMoney(trialBalance.grandTotalDebit)}</td>
                      <td className="py-2.5 pr-3 text-right font-mono">{fmtMoney(trialBalance.grandTotalCredit)}</td>
                      <td className="py-2.5 text-right font-mono">
                        {fmtMoney(trialBalance.grandTotalDebit - trialBalance.grandTotalCredit)}
                      </td>
                    </tr>
                  </tfoot>
                )}
              </table>
            </div>
          </div>

          {/* Income Statement (P&L) */}
          <div className="glass-card rounded-2xl p-5">
            <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
              <div>
                <h3 className="text-sm font-black text-secondary-900 dark:text-white">Income Statement (P&amp;L)</h3>
                <p className="text-xs text-secondary-500">Revenue minus operating expenses for date range</p>
              </div>
              <div className="flex items-center gap-2">
                <input
                  type="date"
                  value={pnlFrom}
                  onChange={(e) => setPnlFrom(e.target.value)}
                  className="input-field py-1.5 text-xs"
                />
                <span className="text-xs text-secondary-400">to</span>
                <input
                  type="date"
                  value={pnlTo}
                  onChange={(e) => setPnlTo(e.target.value)}
                  className="input-field py-1.5 text-xs"
                />
              </div>
            </div>

            <div className="space-y-4">
              <div>
                <div className="flex items-center justify-between text-xs font-black uppercase text-emerald-700 dark:text-emerald-400 mb-2">
                  <span>Revenue</span>
                  <span className="font-mono">{fmtMoney(incomeStatement?.totalRevenue ?? 0)}</span>
                </div>
                <div className="space-y-1.5">
                  {(incomeStatement?.revenueLines ?? []).length === 0 ? (
                    <p className="text-xs text-secondary-400 italic">No revenue entries in period.</p>
                  ) : (
                    (incomeStatement?.revenueLines ?? []).map((r) => (
                      <div key={r.accountCode} className="flex justify-between text-xs py-1 border-b border-secondary-100 dark:border-slate-800/60">
                        <span>
                          <span className="font-mono text-secondary-500 mr-2">{r.accountCode}</span>
                          {r.accountName}
                        </span>
                        <span className="font-mono font-bold text-emerald-700 dark:text-emerald-300">
                          {fmtMoney(r.netBalance)}
                        </span>
                      </div>
                    ))
                  )}
                </div>
              </div>

              <div>
                <div className="flex items-center justify-between text-xs font-black uppercase text-amber-700 dark:text-amber-400 mb-2">
                  <span>Operating Expenses</span>
                  <span className="font-mono">{fmtMoney(incomeStatement?.totalExpenses ?? 0)}</span>
                </div>
                <div className="space-y-1.5">
                  {(incomeStatement?.expenseLines ?? []).length === 0 ? (
                    <p className="text-xs text-secondary-400 italic">No expense entries in period.</p>
                  ) : (
                    (incomeStatement?.expenseLines ?? []).map((r) => (
                      <div key={r.accountCode} className="flex justify-between text-xs py-1 border-b border-secondary-100 dark:border-slate-800/60">
                        <span>
                          <span className="font-mono text-secondary-500 mr-2">{r.accountCode}</span>
                          {r.accountName}
                        </span>
                        <span className="font-mono font-bold text-amber-700 dark:text-amber-300">
                          {fmtMoney(r.netBalance)}
                        </span>
                      </div>
                    ))
                  )}
                </div>
              </div>

              <div className="pt-3 border-t-2 border-secondary-200 dark:border-slate-700 flex items-center justify-between">
                <span className="text-sm font-black text-secondary-900 dark:text-white">Net Income</span>
                <span className={`text-lg font-black font-mono ${(incomeStatement?.netIncome ?? 0) >= 0 ? 'text-emerald-600 dark:text-emerald-400' : 'text-red-600 dark:text-red-400'}`}>
                  {fmtMoney(incomeStatement?.netIncome ?? 0)}
                </span>
              </div>
            </div>
          </div>
        </div>
      )}

      {tab === 'journals' && (
        <div className="glass-card rounded-2xl p-5">
          <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white">General Ledger Journal Entries</h3>
            <select
              value={sourceFilter}
              onChange={(e) => setSourceFilter(e.target.value)}
              className="input-field py-1.5 text-xs w-48"
            >
              <option value="">All Source Modules</option>
              <option value="BILLING">BILLING</option>
              <option value="INSURANCE">INSURANCE</option>
              <option value="PROCUREMENT">PROCUREMENT</option>
              <option value="HR">HR</option>
              <option value="ASSETS">ASSETS</option>
              <option value="MANUAL">MANUAL</option>
            </select>
          </div>
          <div className="space-y-3">
            {journals.length === 0 ? (
              <p className="text-center py-8 text-xs text-secondary-400">No journal entries found.</p>
            ) : (
              journals.map((je) => {
                const expanded = expandedJournalId === je.id;
                return (
                  <div key={je.id} className="rounded-xl border border-secondary-200/70 dark:border-slate-800 overflow-hidden">
                    <button
                      type="button"
                      onClick={() => setExpandedJournalId(expanded ? null : je.id)}
                      className="w-full px-4 py-3 flex flex-wrap items-center justify-between gap-3 bg-secondary-50/50 dark:bg-slate-900/50 hover:bg-secondary-50 dark:hover:bg-slate-800/70 text-left cursor-pointer"
                    >
                      <div className="flex items-center gap-3 flex-wrap">
                        <span className="font-mono text-xs font-black text-primary-600 dark:text-primary-400">
                          {je.entryNumber}
                        </span>
                        <StatusBadge status={je.sourceModule} />
                        <span className="text-xs font-bold text-secondary-800 dark:text-slate-200">{je.memo}</span>
                      </div>
                      <div className="flex items-center gap-4 text-xs">
                        <span className="text-secondary-500">{je.entryDate}</span>
                        <span className="font-mono font-black text-secondary-900 dark:text-white">
                          {fmtMoney(je.totalDebit)}
                        </span>
                        <StatusBadge status={je.status} />
                      </div>
                    </button>
                    {expanded && (
                      <div className="p-4 bg-white dark:bg-slate-950/60 border-t border-secondary-200/60 dark:border-slate-800">
                        <table className="w-full text-xs">
                          <thead>
                            <tr className="text-left text-[11px] uppercase text-secondary-500 border-b border-secondary-100 dark:border-slate-800">
                              <th className="py-1.5">Account</th>
                              <th className="py-1.5">Description</th>
                              <th className="py-1.5 text-right">Debit</th>
                              <th className="py-1.5 text-right">Credit</th>
                            </tr>
                          </thead>
                          <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/50">
                            {je.lines.map((line) => (
                              <tr key={line.id}>
                                <td className="py-2 font-bold">
                                  <span className="font-mono text-primary-600 mr-2">{line.accountCode}</span>
                                  {line.accountName}
                                </td>
                                <td className="py-2 text-secondary-500">{line.description || '—'}</td>
                                <td className="py-2 text-right font-mono">{line.debit > 0 ? fmtMoney(line.debit) : '—'}</td>
                                <td className="py-2 text-right font-mono">{line.credit > 0 ? fmtMoney(line.credit) : '—'}</td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>
                );
              })
            )}
          </div>
        </div>
      )}

      {tab === 'accounts' && (
        <div className="grid grid-cols-1 xl:grid-cols-3 gap-6">
          <div className="xl:col-span-2 glass-card rounded-2xl p-5">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white mb-4">Chart of Accounts</h3>
            <div className="overflow-x-auto">
              <table className="w-full text-xs">
                <thead>
                  <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                    <th className="py-2">Code</th>
                    <th className="py-2">Account Name</th>
                    <th className="py-2">Type</th>
                    <th className="py-2">Normal Balance</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
                  {accounts.map((a) => (
                    <tr key={a.id}>
                      <td className="py-2.5 font-mono font-black text-primary-600 dark:text-primary-400">{a.accountCode}</td>
                      <td className="py-2.5 font-bold text-secondary-900 dark:text-white">{a.name}</td>
                      <td className="py-2.5"><StatusBadge status={a.accountType} /></td>
                      <td className="py-2.5 font-bold text-secondary-500">{a.normalBalance}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="glass-card rounded-2xl p-5 h-fit">
            <div className="flex items-center gap-2 mb-3">
              <Lock className="w-4 h-4 text-amber-500" />
              <h3 className="text-sm font-black text-secondary-900 dark:text-white">Fiscal Period Close</h3>
            </div>
            <p className="text-xs text-secondary-500 mb-4">
              Closing a fiscal month blocks all back-dated journal postings into that period across every ERP module.
            </p>
            <form onSubmit={handleClosePeriod} className="space-y-3">
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Year</label>
                  <input
                    type="number"
                    min={2000}
                    max={2100}
                    value={closeYear}
                    onChange={(e) => setCloseYear(e.target.value)}
                    className="input-field w-full py-2 text-xs"
                    required
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Month</label>
                  <input
                    type="number"
                    min={1}
                    max={12}
                    value={closeMonth}
                    onChange={(e) => setCloseMonth(e.target.value)}
                    className="input-field w-full py-2 text-xs"
                    required
                  />
                </div>
              </div>
              <button
                type="submit"
                disabled={submitting || !canClosePeriod}
                className="w-full py-2.5 rounded-xl text-xs font-black bg-amber-600 hover:bg-amber-700 text-white disabled:opacity-50 cursor-pointer"
              >
                Close &amp; Lock Fiscal Period
              </button>
            </form>
          </div>
        </div>
      )}

      {/* Post Journal Entry Modal */}
      <ErpModal open={journalModal} title="Post Double-Entry Journal" onClose={() => setJournalModal(false)}>
        <form onSubmit={handlePostJournal} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Entry Date</label>
              <input
                type="date"
                value={jeDate}
                onChange={(e) => setJeDate(e.target.value)}
                className="input-field w-full py-2 text-xs"
                required
              />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Balance Check</label>
              <div className={`px-3 py-2 rounded-xl text-xs font-black flex items-center gap-1.5 ${isDraftBalanced ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300' : 'bg-red-50 text-red-700 dark:bg-red-950/40 dark:text-red-300'}`}>
                <CheckCircle2 className="w-3.5 h-3.5" />
                DR {fmtMoney(draftTotalDebit)} / CR {fmtMoney(draftTotalCredit)}
              </div>
            </div>
          </div>

          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Memo</label>
            <input
              type="text"
              value={jeMemo}
              onChange={(e) => setJeMemo(e.target.value)}
              placeholder="e.g. Monthly depreciation or accrual adjustment"
              className="input-field w-full py-2 text-xs"
              required
            />
          </div>

          <div className="space-y-2">
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-bold uppercase text-secondary-500">Journal Lines</span>
              <button
                type="button"
                onClick={() =>
                  setJeLines((prev) => [...prev, { accountCode: accounts[0]?.accountCode || '1000', debit: '0', credit: '0', description: '' }])
                }
                className="text-xs font-bold text-primary-600 hover:underline cursor-pointer"
              >
                + Add Line
              </button>
            </div>
            {jeLines.map((line, idx) => (
              <div key={idx} className="grid grid-cols-12 gap-2 items-center">
                <select
                  value={line.accountCode}
                  onChange={(e) =>
                    setJeLines((prev) => prev.map((l, i) => (i === idx ? { ...l, accountCode: e.target.value } : l)))
                  }
                  className="col-span-5 input-field py-1.5 text-xs"
                >
                  {accounts.map((a) => (
                    <option key={a.accountCode} value={a.accountCode}>
                      {a.accountCode} - {a.name}
                    </option>
                  ))}
                  {accounts.length === 0 && (
                    <>
                      <option value="1000">1000 - Cash</option>
                      <option value="4010">4010 - Revenue</option>
                    </>
                  )}
                </select>
                <input
                  type="number"
                  step="0.01"
                  min="0"
                  value={line.debit}
                  onChange={(e) =>
                    setJeLines((prev) => prev.map((l, i) => (i === idx ? { ...l, debit: e.target.value } : l)))
                  }
                  placeholder="Debit"
                  className="col-span-3 input-field py-1.5 text-xs font-mono"
                />
                <input
                  type="number"
                  step="0.01"
                  min="0"
                  value={line.credit}
                  onChange={(e) =>
                    setJeLines((prev) => prev.map((l, i) => (i === idx ? { ...l, credit: e.target.value } : l)))
                  }
                  placeholder="Credit"
                  className="col-span-3 input-field py-1.5 text-xs font-mono"
                />
                <button
                  type="button"
                  disabled={jeLines.length <= 2}
                  onClick={() => setJeLines((prev) => prev.filter((_, i) => i !== idx))}
                  className="col-span-1 p-1.5 text-red-500 hover:bg-red-50 rounded-lg disabled:opacity-30 cursor-pointer"
                >
                  <Trash2 className="w-3.5 h-3.5" />
                </button>
              </div>
            ))}
          </div>

          <button
            type="submit"
            disabled={submitting || !isDraftBalanced}
            className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 hover:bg-primary-700 text-white disabled:opacity-50 cursor-pointer"
          >
            {submitting ? 'Posting...' : 'Post Balanced Journal'}
          </button>
        </form>
      </ErpModal>

      {/* Upsert Account Modal */}
      <ErpModal open={accountModal} title="Add / Update GL Account" onClose={() => setAccountModal(false)}>
        <form onSubmit={handleUpsertAccount} className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Account Code</label>
              <input
                type="text"
                value={acctCode}
                onChange={(e) => setAcctCode(e.target.value)}
                placeholder="e.g. 5400"
                className="input-field w-full py-2 text-xs font-mono"
                required
              />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Account Type</label>
              <select
                value={acctType}
                onChange={(e) => setAcctType(e.target.value)}
                className="input-field w-full py-2 text-xs"
              >
                <option value="ASSET">ASSET</option>
                <option value="LIABILITY">LIABILITY</option>
                <option value="EQUITY">EQUITY</option>
                <option value="REVENUE">REVENUE</option>
                <option value="EXPENSE">EXPENSE</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Account Name</label>
            <input
              type="text"
              value={acctName}
              onChange={(e) => setAcctName(e.target.value)}
              placeholder="e.g. Biomedical Calibration Expense"
              className="input-field w-full py-2 text-xs"
              required
            />
          </div>
          <button
            type="submit"
            disabled={submitting}
            className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 hover:bg-primary-700 text-white disabled:opacity-50 cursor-pointer"
          >
            {submitting ? 'Saving...' : 'Save GL Account'}
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

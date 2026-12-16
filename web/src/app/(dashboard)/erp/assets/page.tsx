'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Cpu,
  Plus,
  RefreshCw,
  Wrench,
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
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

interface BiomedicalAsset {
  id: string;
  assetTag: string;
  name: string;
  category: string;
  manufacturer: string;
  model: string;
  serialNumber: string;
  locationLabel?: string | null;
  purchaseDate: string;
  purchaseCost: number;
  warrantyExpiryDate?: string | null;
  calibrationIntervalDays: number;
  nextCalibrationDueDate?: string | null;
  nextPmDueDate?: string | null;
  status: string;
}

interface MaintenanceWorkOrder {
  id: string;
  workOrderNumber: string;
  assetId: string;
  workOrderType: string;
  priority: string;
  status: string;
  description: string;
  assignedEngineerName?: string | null;
  resolutionNotes?: string | null;
  partsCost: number;
  laborCost: number;
  glJournalEntryId?: string | null;
  openedAtUtc: string;
  completedAtUtc?: string | null;
}

interface ComplianceAlert {
  alertType: string;
  assetId: string;
  assetTag: string;
  assetName: string;
  dueDate?: string | null;
  currentStatus: string;
}

interface ComplianceSummary {
  checkedAtUtc: string;
  overdueCalibrationCount: number;
  upcomingCalibrationCount: number;
  overduePmCount: number;
  downtimeAssetCount: number;
  alerts: ComplianceAlert[];
}

const todayIso = () => new Date().toISOString().slice(0, 10);
const plusDaysIso = (days: number) => {
  const d = new Date();
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
};
const fmtMoney = (n: number) =>
  `$${n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function BiomedicalAssetsWorkspacePage() {
  const { activeBranchId } = useAppSelector((s) => s.erp);
  const canManageAssets = useErpPermission('assets.registry.manage');
  const canExecuteMaintenance = useErpPermission('assets.maintenance.execute');

  const [tab, setTab] = useState<'registry' | 'workorders'>('registry');
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState<{ tone: 'success' | 'error' | 'warning'; message: string } | null>(null);

  const [assets, setAssets] = useState<BiomedicalAsset[]>([]);
  const [workOrders, setWorkOrders] = useState<MaintenanceWorkOrder[]>([]);
  const [compliance, setCompliance] = useState<ComplianceSummary | null>(null);
  const [categoryFilter, setCategoryFilter] = useState('');

  // Register Asset Modal
  const [assetModal, setAssetModal] = useState(false);
  const [assetTag, setAssetTag] = useState('');
  const [assetName, setAssetName] = useState('');
  const [assetCategory, setAssetCategory] = useState('VENTILATOR');
  const [manufacturer, setManufacturer] = useState('');
  const [model, setModel] = useState('');
  const [serialNumber, setSerialNumber] = useState('');
  const [locationLabel, setLocationLabel] = useState('ICU Bay 1');
  const [purchaseDate, setPurchaseDate] = useState(todayIso());
  const [purchaseCost, setPurchaseCost] = useState('25000');
  const [calInterval, setCalInterval] = useState('180');
  const [nextCalDue, setNextCalDue] = useState(plusDaysIso(180));
  const [nextPmDue, setNextPmDue] = useState(plusDaysIso(90));

  // Open Work Order Modal
  const [woModal, setWoModal] = useState(false);
  const [woAssetId, setWoAssetId] = useState('');
  const [woType, setWoType] = useState('BREAKDOWN');
  const [woPriority, setWoPriority] = useState('HIGH');
  const [woDesc, setWoDesc] = useState('');
  const [woEngineer, setWoEngineer] = useState('');

  // Complete Work Order Modal
  const [completeTarget, setCompleteTarget] = useState<MaintenanceWorkOrder | null>(null);
  const [resNotes, setResNotes] = useState('');
  const [partsCost, setPartsCost] = useState('150');
  const [laborCost, setLaborCost] = useState('100');

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [assetRes, woRes, alertRes] = await Promise.all([
        erpV1Api.getBiomedicalAssets({ category: categoryFilter || undefined }),
        erpV1Api.getMaintenanceWorkOrders(),
        erpV1Api.getAssetComplianceAlerts(14),
      ]);
      setAssets((assetRes.data?.data ?? []) as BiomedicalAsset[]);
      setWorkOrders((woRes.data?.data ?? []) as MaintenanceWorkOrder[]);
      setCompliance((alertRes.data?.data ?? null) as ComplianceSummary | null);
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to load Biomedical Assets CMMS.') });
    } finally {
      setLoading(false);
    }
  }, [categoryFilter]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData, activeBranchId]);

  const assetLabel = (id: string) => {
    const a = assets.find((x) => x.id === id);
    return a ? `${a.assetTag} (${a.name})` : id.slice(0, 8);
  };

  const handleRegisterAsset = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.registerBiomedicalAsset({
        branchId: activeBranchId || undefined,
        assetTag: assetTag.trim(),
        name: assetName.trim(),
        category: assetCategory,
        manufacturer: manufacturer.trim(),
        model: model.trim(),
        serialNumber: serialNumber.trim(),
        locationLabel: locationLabel.trim() || undefined,
        purchaseDate,
        purchaseCost: parseFloat(purchaseCost) || 0,
        calibrationIntervalDays: parseInt(calInterval, 10) || 180,
        nextCalibrationDueDate: nextCalDue || undefined,
        nextPmDueDate: nextPmDue || undefined,
      });
      setAssetModal(false);
      setAssetTag('');
      setAssetName('');
      setSerialNumber('');
      setBanner({ tone: 'success', message: 'Biomedical asset registered in CMMS.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to register asset.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleOpenWorkOrder = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await erpV1Api.openMaintenanceWorkOrder({
        assetId: woAssetId || assets[0]?.id,
        workOrderType: woType,
        priority: woPriority,
        description: woDesc.trim(),
        assignedEngineerName: woEngineer.trim() || undefined,
      });
      setWoModal(false);
      setWoDesc('');
      setBanner({ tone: 'success', message: 'Maintenance work order opened.' });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to open work order.') });
    } finally {
      setSubmitting(false);
    }
  };

  const handleCompleteWorkOrder = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!completeTarget) return;
    setSubmitting(true);
    try {
      await erpV1Api.completeMaintenanceWorkOrder(completeTarget.id, {
        resolutionNotes: resNotes.trim(),
        partsCost: parseFloat(partsCost) || 0,
        laborCost: parseFloat(laborCost) || 0,
      });
      setCompleteTarget(null);
      setResNotes('');
      setBanner({
        tone: 'success',
        message: 'Work order completed, asset returned to OPERATIONAL, and maintenance expense posted to Finance GL.',
      });
      await loadData();
    } catch (err) {
      setBanner({ tone: 'error', message: extractApiError(err, 'Failed to complete work order.') });
    } finally {
      setSubmitting(false);
    }
  };

  const totalAlerts = compliance?.alerts.length ?? 0;
  const openWoCount = workOrders.filter((w) => w.status !== 'COMPLETED' && w.status !== 'CANCELLED').length;

  return (
    <div className="space-y-6">
      <ErpPageHeader
        title="Biomedical Assets & CMMS"
        subtitle="Equipment registry, calibration & preventive maintenance compliance tracking, breakdown work orders, and GL expense posting"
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
            {canExecuteMaintenance && assets.length > 0 && (
              <button
                type="button"
                onClick={() => {
                  setWoAssetId(assets[0].id);
                  setWoModal(true);
                }}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold bg-amber-600 hover:bg-amber-700 text-white cursor-pointer"
              >
                <Wrench className="w-3.5 h-3.5" />
                Open Work Order
              </button>
            )}
            {canManageAssets && (
              <button
                type="button"
                onClick={() => setAssetModal(true)}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-primary-600 hover:bg-primary-700 text-white shadow-sm cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                Register Asset
              </button>
            )}
          </>
        }
      />

      {banner && <InlineBanner tone={banner.tone} message={banner.message} onDismiss={() => setBanner(null)} />}

      {/* Live Compliance Alert Banner */}
      {compliance && totalAlerts > 0 && (
        <div className="rounded-2xl border border-red-200 dark:border-red-900/70 bg-red-50/70 dark:bg-red-950/30 p-4">
          <div className="flex items-center gap-2 text-xs font-black text-red-700 dark:text-red-300 uppercase mb-2.5">
            <AlertTriangle className="w-4 h-4" />
            <span>
              Compliance Alerts: {compliance.overdueCalibrationCount} Overdue Calibrations · {compliance.upcomingCalibrationCount} Due Soon · {compliance.overduePmCount} Overdue PM · {compliance.downtimeAssetCount} In Downtime
            </span>
          </div>
          <div className="flex flex-wrap gap-2">
            {compliance.alerts.slice(0, 8).map((al, i) => (
              <span
                key={`${al.assetId}-${al.alertType}-${i}`}
                className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-white dark:bg-slate-900 border border-red-200 dark:border-red-800 text-[11px] font-bold"
              >
                <span className="font-mono text-red-600 dark:text-red-400">{al.assetTag}</span>
                <span className="text-secondary-700 dark:text-slate-200">{al.assetName}</span>
                <StatusBadge status={al.alertType} />
              </span>
            ))}
          </div>
        </div>
      )}

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard label="Registered Assets" value={assets.length} icon={Cpu} tone="teal" />
        <KpiCard
          label="Operational"
          value={assets.filter((a) => a.status === 'OPERATIONAL').length}
          icon={CheckCircle2}
          tone="emerald"
        />
        <KpiCard
          label="Open Work Orders"
          value={openWoCount}
          sublabel={`${workOrders.length} total logged`}
          icon={Wrench}
          tone="amber"
        />
        <KpiCard
          label="Compliance Flags"
          value={totalAlerts}
          sublabel={`${compliance?.downtimeAssetCount ?? 0} in downtime`}
          icon={Activity}
          tone={totalAlerts > 0 ? 'red' : 'blue'}
        />
      </div>

      <TabBar
        active={tab}
        onChange={setTab}
        tabs={[
          { id: 'registry', label: `Equipment Registry (${assets.length})` },
          { id: 'workorders', label: `Maintenance Work Orders (${workOrders.length})`, badge: openWoCount },
        ]}
      />

      {tab === 'registry' && (
        <div className="glass-card rounded-2xl p-5">
          <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
            <h3 className="text-sm font-black text-secondary-900 dark:text-white">Biomedical Equipment Registry</h3>
            <select
              value={categoryFilter}
              onChange={(e) => setCategoryFilter(e.target.value)}
              className="input-field py-1.5 text-xs w-48"
            >
              <option value="">All Categories</option>
              <option value="VENTILATOR">VENTILATOR</option>
              <option value="MRI">MRI</option>
              <option value="CT">CT</option>
              <option value="MONITOR">MONITOR</option>
              <option value="INFUSION_PUMP">INFUSION PUMP</option>
              <option value="LAB_ANALYZER">LAB ANALYZER</option>
            </select>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead>
                <tr className="border-b border-secondary-200/70 dark:border-slate-800 text-left text-[11px] uppercase text-secondary-500">
                  <th className="py-2 pr-3">Asset Tag</th>
                  <th className="py-2 pr-3">Equipment</th>
                  <th className="py-2 pr-3">Category</th>
                  <th className="py-2 pr-3">Location</th>
                  <th className="py-2 pr-3">Next Calibration</th>
                  <th className="py-2 pr-3">Next PM</th>
                  <th className="py-2 pr-3">Status</th>
                  <th className="py-2 text-right">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/60">
                {assets.length === 0 ? (
                  <tr>
                    <td colSpan={8} className="py-8 text-center text-secondary-400">
                      No biomedical equipment registered yet.
                    </td>
                  </tr>
                ) : (
                  assets.map((a) => (
                    <tr key={a.id}>
                      <td className="py-2.5 pr-3 font-mono font-black text-primary-600 dark:text-primary-400">{a.assetTag}</td>
                      <td className="py-2.5 pr-3">
                        <p className="font-bold text-secondary-900 dark:text-white">{a.name}</p>
                        <p className="text-[11px] text-secondary-400">{a.manufacturer} {a.model} · S/N {a.serialNumber}</p>
                      </td>
                      <td className="py-2.5 pr-3"><StatusBadge status={a.category} /></td>
                      <td className="py-2.5 pr-3 text-secondary-600 dark:text-slate-300">{a.locationLabel || '—'}</td>
                      <td className="py-2.5 pr-3 font-mono">{a.nextCalibrationDueDate || '—'}</td>
                      <td className="py-2.5 pr-3 font-mono">{a.nextPmDueDate || '—'}</td>
                      <td className="py-2.5 pr-3"><StatusBadge status={a.status} /></td>
                      <td className="py-2.5 text-right">
                        {canExecuteMaintenance && (
                          <button
                            type="button"
                            onClick={() => {
                              setWoAssetId(a.id);
                              setWoModal(true);
                            }}
                            className="px-2.5 py-1 rounded-lg text-[11px] font-bold bg-secondary-100 dark:bg-slate-800 hover:bg-amber-100 hover:text-amber-800 cursor-pointer"
                          >
                            Log WO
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

      {tab === 'workorders' && (
        <div className="space-y-3">
          {workOrders.length === 0 ? (
            <div className="glass-card rounded-2xl p-8 text-center text-xs text-secondary-400">
              No maintenance work orders logged.
            </div>
          ) : (
            workOrders.map((wo) => (
              <div key={wo.id} className="glass-card rounded-2xl p-5 flex flex-wrap items-center justify-between gap-4">
                <div className="space-y-1">
                  <div className="flex items-center gap-2 flex-wrap">
                    <span className="font-mono text-sm font-black text-primary-600 dark:text-primary-400">{wo.workOrderNumber}</span>
                    <StatusBadge status={wo.workOrderType} />
                    <StatusBadge status={wo.priority} />
                    <StatusBadge status={wo.status} />
                  </div>
                  <p className="text-xs font-bold text-secondary-900 dark:text-white">{assetLabel(wo.assetId)}</p>
                  <p className="text-xs text-secondary-500">{wo.description}</p>
                  <p className="text-[11px] text-secondary-400">
                    Engineer: {wo.assignedEngineerName || 'Unassigned'}
                    {wo.status === 'COMPLETED' && ` · Parts ${fmtMoney(wo.partsCost)} + Labor ${fmtMoney(wo.laborCost)}`}
                    {wo.glJournalEntryId && ` · GL Journal ${wo.glJournalEntryId.slice(0, 8)}`}
                  </p>
                </div>
                {canExecuteMaintenance && wo.status !== 'COMPLETED' && wo.status !== 'CANCELLED' && (
                  <button
                    type="button"
                    onClick={() => {
                      setCompleteTarget(wo);
                      setResNotes('Calibrated, passed electrical safety test, returned to clinical service.');
                    }}
                    className="px-3.5 py-2 rounded-xl text-xs font-bold bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer"
                  >
                    Complete &amp; Post Cost
                  </button>
                )}
              </div>
            ))
          )}
        </div>
      )}

      {/* Register Asset Modal */}
      <ErpModal open={assetModal} title="Register Biomedical Asset" onClose={() => setAssetModal(false)}>
        <form onSubmit={handleRegisterAsset} className="space-y-3.5">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Asset Tag</label>
              <input value={assetTag} onChange={(e) => setAssetTag(e.target.value)} placeholder="BIO-VENT-001" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Category</label>
              <select value={assetCategory} onChange={(e) => setAssetCategory(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="VENTILATOR">VENTILATOR</option>
                <option value="MONITOR">MONITOR</option>
                <option value="INFUSION_PUMP">INFUSION PUMP</option>
                <option value="CT">CT</option>
                <option value="MRI">MRI</option>
                <option value="LAB_ANALYZER">LAB ANALYZER</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Equipment Name</label>
            <input value={assetName} onChange={(e) => setAssetName(e.target.value)} placeholder="Drager Evita V800 ICU Ventilator" className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Manufacturer</label>
              <input value={manufacturer} onChange={(e) => setManufacturer(e.target.value)} placeholder="Drager" className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Model</label>
              <input value={model} onChange={(e) => setModel(e.target.value)} placeholder="Evita V800" className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Serial #</label>
              <input value={serialNumber} onChange={(e) => setSerialNumber(e.target.value)} placeholder="SN-88219" className="input-field w-full py-2 text-xs font-mono" required />
            </div>
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Location</label>
              <input value={locationLabel} onChange={(e) => setLocationLabel(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Purchase Date</label>
              <input type="date" value={purchaseDate} onChange={(e) => setPurchaseDate(e.target.value)} className="input-field w-full py-2 text-xs" required />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Cost ($)</label>
              <input type="number" min="0" value={purchaseCost} onChange={(e) => setPurchaseCost(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Cal. Interval (d)</label>
              <input type="number" min="30" value={calInterval} onChange={(e) => setCalInterval(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Next Calibration</label>
              <input type="date" value={nextCalDue} onChange={(e) => setNextCalDue(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Next PM Due</label>
              <input type="date" value={nextPmDue} onChange={(e) => setNextPmDue(e.target.value)} className="input-field w-full py-2 text-xs" />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-primary-600 text-white cursor-pointer disabled:opacity-50">
            Register Biomedical Asset
          </button>
        </form>
      </ErpModal>

      {/* Open Work Order Modal */}
      <ErpModal open={woModal} title="Open Maintenance Work Order" onClose={() => setWoModal(false)}>
        <form onSubmit={handleOpenWorkOrder} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Asset</label>
            <select value={woAssetId} onChange={(e) => setWoAssetId(e.target.value)} className="input-field w-full py-2 text-xs" required>
              {assets.map((a) => (
                <option key={a.id} value={a.id}>{a.assetTag} — {a.name} ({a.status})</option>
              ))}
            </select>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Work Order Type</label>
              <select value={woType} onChange={(e) => setWoType(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="BREAKDOWN">BREAKDOWN</option>
                <option value="CALIBRATION">CALIBRATION</option>
                <option value="PREVENTIVE">PREVENTIVE</option>
              </select>
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Priority</label>
              <select value={woPriority} onChange={(e) => setWoPriority(e.target.value)} className="input-field w-full py-2 text-xs">
                <option value="CRITICAL">CRITICAL</option>
                <option value="HIGH">HIGH</option>
                <option value="MEDIUM">MEDIUM</option>
                <option value="LOW">LOW</option>
              </select>
            </div>
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Assigned Biomedical Engineer</label>
            <input value={woEngineer} onChange={(e) => setWoEngineer(e.target.value)} placeholder="e.g. Alex Rivera, CBET" className="input-field w-full py-2 text-xs" />
          </div>
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Issue / Scope Description</label>
            <textarea rows={3} value={woDesc} onChange={(e) => setWoDesc(e.target.value)} placeholder="Describe fault, alarm code, or scheduled calibration checklist..." className="input-field w-full py-2 text-xs" required />
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-amber-600 text-white cursor-pointer disabled:opacity-50">
            Open Work Order
          </button>
        </form>
      </ErpModal>

      {/* Complete Work Order Modal */}
      <ErpModal open={Boolean(completeTarget)} title={`Complete ${completeTarget?.workOrderNumber ?? ''}`} onClose={() => setCompleteTarget(null)}>
        <form onSubmit={handleCompleteWorkOrder} className="space-y-3.5">
          <div>
            <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Resolution &amp; Safety Check Notes</label>
            <textarea rows={3} value={resNotes} onChange={(e) => setResNotes(e.target.value)} className="input-field w-full py-2 text-xs" required />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Parts Cost ($)</label>
              <input type="number" step="0.01" min="0" value={partsCost} onChange={(e) => setPartsCost(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
            <div>
              <label className="block text-[11px] font-bold uppercase text-secondary-500 mb-1">Labor Cost ($)</label>
              <input type="number" step="0.01" min="0" value={laborCost} onChange={(e) => setLaborCost(e.target.value)} className="input-field w-full py-2 text-xs font-mono" />
            </div>
          </div>
          <button type="submit" disabled={submitting} className="w-full py-2.5 rounded-xl text-xs font-black bg-emerald-600 text-white cursor-pointer disabled:opacity-50">
            Complete Work Order &amp; Post Expense to GL
          </button>
        </form>
      </ErpModal>
    </div>
  );
}

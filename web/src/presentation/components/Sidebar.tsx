'use client';

import React, { useState } from 'react';
import Link from 'next/link';
import { usePathname } from 'next/navigation';
import {
  LayoutDashboard,
  Users,
  Calendar,
  ClipboardList,
  Settings,
  LogOut,
  Stethoscope,
  Sun,
  Moon,
  Pill,
  CreditCard,
  MessageSquare,
  BarChart3,
  UserRound,
  HeartPulse,
  ListOrdered,
  FileText,
  Package,
  FlaskConical,
  Receipt,
  BedDouble,
  Siren,
  ScanLine,
  ShieldCheck,
  Landmark,
  ShieldPlus,
  Truck,
  Wrench,
  Briefcase,
  Building2,
  ChevronDown,
  ChevronRight,
  PanelLeftClose,
  PanelLeftOpen,
} from 'lucide-react';
import { cn } from '@/presentation/components/Button';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { logout } from '@/presentation/store/slices/authSlice';
import { toggleSidebarCollapsed } from '@/presentation/store/slices/desktopSlice';
import { resetErpContext } from '@/presentation/store/slices/erpSlice';
import { useTheme } from '@/presentation/components/ThemeProvider';

interface MenuItem {
  icon: React.ComponentType<{ className?: string }>;
  label: string;
  href: string;
  roles: string[];
  permission?: string;
}

interface MenuGroup {
  id: string;
  title: string;
  items: MenuItem[];
}

const menuGroups: MenuGroup[] = [
  {
    id: 'portal',
    title: 'Overview & Portal',
    items: [
      { icon: LayoutDashboard, label: 'Dashboard', href: '/', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Patient', 'Nurse', 'Receptionist'] },
      { icon: Users, label: 'Patients', href: '/patients', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Nurse', 'Receptionist'], permission: 'patients.mpi.read' },
      { icon: UserRound, label: 'Doctors', href: '/doctors', roles: ['Admin', 'SuperAdmin', 'Patient', 'Nurse'] },
      { icon: HeartPulse, label: 'Nurses', href: '/nurses', roles: ['Admin', 'SuperAdmin', 'Doctor'] },
      { icon: Calendar, label: 'Appointments', href: '/appointments', roles: ['Admin', 'SuperAdmin', 'Doctor', 'Patient', 'Nurse'] },
      { icon: ClipboardList, label: 'Medical Records', href: '/medical-records', roles: ['Admin', 'SuperAdmin', 'Doctor', 'Nurse'] },
      { icon: Pill, label: 'Prescriptions', href: '/prescriptions', roles: ['Doctor', 'Patient'] },
      { icon: CreditCard, label: 'Patient Billing', href: '/billing', roles: ['Admin', 'SuperAdmin', 'Patient'] },
      { icon: MessageSquare, label: 'Chat', href: '/chat', roles: ['Admin', 'SuperAdmin', 'Doctor', 'Patient', 'Nurse'] },
      { icon: BarChart3, label: 'Reports', href: '/reports', roles: ['Admin', 'SuperAdmin'] },
    ],
  },
  {
    id: 'hims',
    title: 'Core HIMS',
    items: [
      { icon: Users, label: 'Patient MPI Registry', href: '/erp/patients', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Nurse', 'Receptionist'], permission: 'patients.mpi.read' },
      { icon: ListOrdered, label: 'OPD & Queue', href: '/erp/opd', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Nurse', 'Receptionist'], permission: 'opd.queue.read' },
      { icon: FileText, label: 'Clinical EMR', href: '/erp/clinical', roles: ['Admin', 'SuperAdmin', 'Doctor', 'Nurse'], permission: 'clinical.encounter.read' },
      { icon: Package, label: 'Pharmacy FEFO', href: '/erp/pharmacy', roles: ['Admin', 'SuperAdmin', 'Pharmacist', 'Storekeeper', 'Doctor'], permission: 'pharmacy.formulary.read' },
      { icon: FlaskConical, label: 'Laboratory LIS', href: '/erp/laboratory', roles: ['Admin', 'SuperAdmin', 'Doctor', 'Nurse', 'LabTechnician', 'Pathologist'], permission: 'lab.order.read' },
      { icon: Receipt, label: 'ERP Billing & Shifts', href: '/erp/billing', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'BillingCashier', 'BillingSupervisor', 'Receptionist'], permission: 'billing.invoice.read' },
    ],
  },
  {
    id: 'acute',
    title: 'Acute & Interop',
    items: [
      { icon: BedDouble, label: 'IPD & Bed Census', href: '/erp/ipd', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Nurse', 'Receptionist'], permission: 'ipd.ward.read' },
      { icon: Siren, label: 'Emergency (ER)', href: '/erp/emergency', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Nurse', 'Receptionist'], permission: 'er.visit.read' },
      { icon: ScanLine, label: 'Radiology RIS/PACS', href: '/erp/radiology', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor', 'Nurse'], permission: 'radiology.order.read' },
      { icon: ShieldCheck, label: 'FHIR R4 & Audit', href: '/erp/fhir', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Doctor'], permission: 'fhir.resource.read' },
    ],
  },
  {
    id: 'enterprise',
    title: 'Enterprise ERP',
    items: [
      { icon: Landmark, label: 'Finance GL', href: '/erp/finance', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'BillingSupervisor'], permission: 'finance.journal.read' },
      { icon: ShieldPlus, label: 'Insurance & TPA', href: '/erp/insurance', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'BillingSupervisor', 'BillingCashier'], permission: 'insurance.claim.read' },
      { icon: Truck, label: 'Procurement', href: '/erp/procurement', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Storekeeper'], permission: 'procurement.pr.create' },
      { icon: Wrench, label: 'Biomedical Assets', href: '/erp/assets', roles: ['Admin', 'SuperAdmin', 'BranchAdmin', 'Storekeeper'], permission: 'assets.registry.read' },
      { icon: Briefcase, label: 'HR & Payroll', href: '/erp/hr', roles: ['Admin', 'SuperAdmin', 'BranchAdmin'], permission: 'hr.roster.read' },
      { icon: Building2, label: 'Branch & RBAC Admin', href: '/erp/admin', roles: ['Admin', 'SuperAdmin', 'BranchAdmin'], permission: 'identity.branch.manage' },
    ],
  },
];

export const Sidebar = () => {
  const pathname = usePathname();
  const dispatch = useAppDispatch();
  const { user } = useAppSelector((state) => state.auth);
  const { permissions } = useAppSelector((state) => state.erp);
  const isDesktop = useAppSelector((state) => state.desktop?.isDesktop ?? false);
  const railCollapsed = useAppSelector((state) => state.desktop?.sidebarCollapsed ?? false);
  const { theme, toggleTheme } = useTheme();
  const [collapsed, setCollapsed] = useState<Record<string, boolean>>({});

  const userRole = user?.role || '';
  const hasWildcard = permissions.includes('*') || userRole === 'Admin' || userRole === 'SuperAdmin';

  const canSee = (item: MenuItem) => {
    if (hasWildcard) return true;
    if (item.permission && permissions.includes(item.permission)) return true;
    return item.roles.includes(userRole);
  };

  return (
    <div
      className={cn(
        'bg-white/85 dark:bg-slate-950/85 backdrop-blur-xl border-r border-secondary-200/50 dark:border-slate-800/80 flex flex-col fixed left-0 z-40 transition-all duration-300',
        railCollapsed ? 'w-20 px-2.5 py-3' : 'w-64 p-4',
        isDesktop ? 'top-10 h-[calc(100vh-2.5rem)]' : 'top-0 h-screen'
      )}
    >
      {/* Brand + Collapse Rail Toggle */}
      <div className={cn('flex items-center mb-4 mt-1', railCollapsed ? 'justify-center flex-col gap-2' : 'justify-between px-1.5')}>
        <div className="flex items-center space-x-2.5 min-w-0">
          <div className="p-2 bg-gradient-to-br from-primary-500 to-teal-700 rounded-xl shadow-md shadow-primary-500/20 shrink-0">
            <Stethoscope className="w-5 h-5 text-white" />
          </div>
          {!railCollapsed && (
            <div className="min-w-0">
              <h2 className="text-base font-black tracking-tight bg-gradient-to-r from-primary-600 to-teal-600 dark:from-primary-400 dark:to-teal-400 bg-clip-text text-transparent leading-tight truncate">
                PatientCare
              </h2>
              <p className="text-[10px] font-black uppercase tracking-widest text-secondary-400">
                Hospital ERP
              </p>
            </div>
          )}
        </div>

        <button
          type="button"
          onClick={() => dispatch(toggleSidebarCollapsed())}
          title={railCollapsed ? 'Expand sidebar (Ctrl+B)' : 'Collapse to slim rail (Ctrl+B)'}
          aria-label={railCollapsed ? 'Expand sidebar' : 'Collapse sidebar'}
          className="p-1.5 rounded-lg text-secondary-400 hover:text-primary-600 dark:hover:text-primary-400 hover:bg-secondary-100 dark:hover:bg-slate-800 transition-colors cursor-pointer"
        >
          {railCollapsed ? <PanelLeftOpen className="w-4 h-4" /> : <PanelLeftClose className="w-4 h-4" />}
        </button>
      </div>

      {/* Grouped Navigation */}
      <nav className="flex-1 space-y-3 overflow-y-auto pr-0.5">
        {menuGroups.map((group) => {
          const visibleItems = group.items.filter(canSee);
          if (visibleItems.length === 0) return null;
          const isGroupCollapsed = !railCollapsed && collapsed[group.id];

          return (
            <div key={group.id}>
              {!railCollapsed ? (
                <button
                  type="button"
                  onClick={() => setCollapsed((prev) => ({ ...prev, [group.id]: !prev[group.id] }))}
                  className="w-full flex items-center justify-between px-3 py-1 text-[10px] font-black uppercase tracking-widest text-secondary-400 dark:text-slate-500 hover:text-secondary-700 dark:hover:text-slate-300 cursor-pointer"
                >
                  <span>{group.title}</span>
                  {isGroupCollapsed ? <ChevronRight className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
                </button>
              ) : (
                <div className="my-2 border-t border-secondary-200/60 dark:border-slate-800/80" />
              )}

              {!isGroupCollapsed && (
                <div className="mt-1 space-y-0.5">
                  {visibleItems.map((item) => {
                    const isActive = pathname === item.href;
                    return (
                      <Link
                        key={item.href}
                        href={item.href}
                        title={railCollapsed ? item.label : undefined}
                        className={cn(
                          'flex items-center rounded-xl transition-all duration-200 text-xs font-bold',
                          railCollapsed ? 'justify-center p-2.5' : 'space-x-3 px-3.5 py-2.5',
                          isActive
                            ? railCollapsed
                              ? 'bg-primary-600 text-white shadow-md shadow-primary-500/25'
                              : 'bg-primary-50/80 dark:bg-primary-950/40 text-primary-700 dark:text-primary-300 border-l-4 border-primary-500 pl-2.5 shadow-inner'
                            : 'text-secondary-600 dark:text-secondary-400 hover:bg-secondary-100/70 dark:hover:bg-slate-800/60 hover:text-secondary-900 dark:hover:text-white'
                        )}
                      >
                        <item.icon
                          className={cn(
                            'w-4 h-4 shrink-0',
                            isActive
                              ? railCollapsed
                                ? 'text-white'
                                : 'text-primary-600 dark:text-primary-400'
                              : 'text-secondary-400'
                          )}
                        />
                        {!railCollapsed && <span className="truncate">{item.label}</span>}
                      </Link>
                    );
                  })}
                </div>
              )}
            </div>
          );
        })}
      </nav>

      {/* Bottom Section */}
      <div className="pt-3 mt-3 border-t border-secondary-200/50 dark:border-slate-800/80 space-y-1">
        <button
          type="button"
          onClick={toggleTheme}
          title={theme === 'light' ? 'Dark Mode' : 'Light Mode'}
          className={cn(
            'w-full flex items-center rounded-xl text-xs font-bold text-secondary-600 dark:text-secondary-400 hover:bg-secondary-100/70 dark:hover:bg-slate-800/60 hover:text-secondary-900 dark:hover:text-white transition-all cursor-pointer',
            railCollapsed ? 'justify-center p-2.5' : 'space-x-3 px-3.5 py-2'
          )}
        >
          {theme === 'light' ? <Moon className="w-4 h-4 text-secondary-400" /> : <Sun className="w-4 h-4 text-secondary-400" />}
          {!railCollapsed && <span>{theme === 'light' ? 'Dark Mode' : 'Light Mode'}</span>}
        </button>

        <Link
          href="/settings"
          title={railCollapsed ? 'Settings' : undefined}
          className={cn(
            'w-full flex items-center rounded-xl text-xs font-bold text-secondary-600 dark:text-secondary-400 hover:bg-secondary-100/70 dark:hover:bg-slate-800/60 hover:text-secondary-900 dark:hover:text-white transition-all',
            railCollapsed ? 'justify-center p-2.5' : 'space-x-3 px-3.5 py-2'
          )}
        >
          <Settings className="w-4 h-4 text-secondary-400" />
          {!railCollapsed && <span>Settings</span>}
        </Link>

        <button
          type="button"
          title={railCollapsed ? 'Logout' : undefined}
          onClick={async () => {
            try {
              const api = (await import('@/core/api')).default;
              const refreshToken = typeof window !== 'undefined' ? localStorage.getItem('refreshToken') : null;
              await api.post('/Auth/revoke-token', refreshToken ? { refreshToken } : {});
            } catch {
              // Proceed with local logout even if token already expired
            }
            dispatch(resetErpContext());
            dispatch(logout());
          }}
          className={cn(
            'w-full flex items-center rounded-xl text-xs font-bold text-red-600 hover:bg-red-50/70 dark:text-red-400 dark:hover:bg-red-950/30 transition-all text-left cursor-pointer',
            railCollapsed ? 'justify-center p-2.5' : 'space-x-3 px-3.5 py-2'
          )}
        >
          <LogOut className="w-4 h-4 text-red-500" />
          {!railCollapsed && <span>Logout</span>}
        </button>
      </div>
    </div>
  );
};

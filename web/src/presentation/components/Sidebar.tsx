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
} from 'lucide-react';
import { cn } from '@/presentation/components/Button';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { logout } from '@/presentation/store/slices/authSlice';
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
        'w-64 bg-white/75 dark:bg-slate-950/60 backdrop-blur-xl border-r border-secondary-200/40 dark:border-slate-900/50 flex flex-col p-4 fixed left-0 z-40 transition-all duration-300',
        isDesktop ? 'top-10 h-[calc(100vh-2.5rem)]' : 'top-0 h-screen'
      )}
    >
      {/* Brand Section */}
      <div className="flex items-center space-x-3 mb-5 px-2 mt-2">
        <div className="p-2.5 bg-gradient-to-br from-primary-500 to-primary-700 rounded-xl shadow-md shadow-primary-500/10">
          <Stethoscope className="w-5 h-5 text-white" />
        </div>
        <div>
          <h2 className="text-lg font-extrabold tracking-tight bg-gradient-to-r from-primary-600 to-teal-600 dark:from-primary-400 dark:to-teal-400 bg-clip-text text-transparent leading-tight">
            PatientCare
          </h2>
          <p className="text-[10px] font-black uppercase tracking-widest text-secondary-400">
            Hospital ERP
          </p>
        </div>
      </div>

      {/* Grouped Navigation */}
      <nav className="flex-1 space-y-3 overflow-y-auto pr-1">
        {menuGroups.map((group) => {
          const visibleItems = group.items.filter(canSee);
          if (visibleItems.length === 0) return null;
          const isCollapsed = collapsed[group.id];

          return (
            <div key={group.id}>
              <button
                type="button"
                onClick={() => setCollapsed((prev) => ({ ...prev, [group.id]: !prev[group.id] }))}
                className="w-full flex items-center justify-between px-3 py-1 text-[10px] font-black uppercase tracking-widest text-secondary-400 dark:text-slate-500 hover:text-secondary-700 dark:hover:text-slate-300 cursor-pointer"
              >
                <span>{group.title}</span>
                {isCollapsed ? <ChevronRight className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
              </button>

              {!isCollapsed && (
                <div className="mt-1 space-y-0.5">
                  {visibleItems.map((item) => {
                    const isActive = pathname === item.href;
                    return (
                      <Link
                        key={item.href}
                        href={item.href}
                        className={cn(
                          'flex items-center space-x-3 px-3.5 py-2.5 rounded-xl transition-all duration-200 text-xs font-bold',
                          isActive
                            ? 'bg-primary-50/70 dark:bg-primary-950/30 text-primary-600 dark:text-primary-400 border-l-4 border-primary-500 pl-2.5 shadow-inner'
                            : 'text-secondary-600 dark:text-secondary-400 hover:bg-secondary-50 dark:hover:bg-secondary-900/30 hover:text-secondary-900 dark:hover:text-white'
                        )}
                      >
                        <item.icon className={cn('w-4 h-4 shrink-0', isActive ? 'text-primary-600 dark:text-primary-400' : 'text-secondary-400')} />
                        <span className="truncate">{item.label}</span>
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
      <div className="pt-3 mt-3 border-t border-secondary-200/50 dark:border-secondary-900/50 space-y-1">
        <button
          type="button"
          onClick={toggleTheme}
          className="w-full flex items-center space-x-3 px-3.5 py-2 rounded-xl text-xs font-bold text-secondary-600 dark:text-secondary-400 hover:bg-secondary-50 dark:hover:bg-secondary-900/30 hover:text-secondary-900 dark:hover:text-white transition-all cursor-pointer"
        >
          {theme === 'light' ? <Moon className="w-4 h-4 text-secondary-400" /> : <Sun className="w-4 h-4 text-secondary-400" />}
          <span>{theme === 'light' ? 'Dark Mode' : 'Light Mode'}</span>
        </button>

        <Link
          href="/settings"
          className="w-full flex items-center space-x-3 px-3.5 py-2 rounded-xl text-xs font-bold text-secondary-600 dark:text-secondary-400 hover:bg-secondary-50 dark:hover:bg-secondary-900/30 hover:text-secondary-900 dark:hover:text-white transition-all"
        >
          <Settings className="w-4 h-4 text-secondary-400" />
          <span>Settings</span>
        </Link>

        <button
          type="button"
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
          className="w-full flex items-center space-x-3 px-3.5 py-2 rounded-xl text-xs font-bold text-red-600 hover:bg-red-50/50 dark:text-red-400 dark:hover:bg-red-950/20 transition-all text-left cursor-pointer"
        >
          <LogOut className="w-4 h-4 text-red-500" />
          <span>Logout</span>
        </button>
      </div>
    </div>
  );
};

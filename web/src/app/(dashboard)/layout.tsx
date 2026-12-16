'use client';

import { useEffect, useState } from 'react';
import { useRouter, usePathname } from 'next/navigation';
import { useAppSelector, useAppDispatch } from '@/presentation/store/hooks';
import { Sidebar } from '@/presentation/components/Sidebar';
import { signalRService } from '@/core/services/SignalRService';
import {
  Bell,
  Search,
  MessageSquare,
  Calendar,
  Info,
  CheckCheck,
  Trash2,
  Building2,
  Maximize,
  Minimize,
} from 'lucide-react';
import { NotificationToast } from '@/presentation/components/common/NotificationToast';
import { DesktopTabStrip } from '@/presentation/components/desktop/DesktopTabStrip';
import { DesktopSplitPane } from '@/presentation/components/desktop/DesktopSplitPane';
import { markAsRead, markAllAsRead, clearNotifications } from '@/presentation/store/slices/chatSlice';
import { loadErpContext, setActiveBranchId } from '@/presentation/store/slices/erpSlice';
import {
  openWorkspaceTab,
  setCommandPaletteOpen,
  setWideMode,
} from '@/presentation/store/slices/desktopSlice';

function resolvePageTitle(pathname: string): string {
  const paths = pathname.split('/').filter((p) => p);
  if (paths.length === 0) return 'Dashboard';

  const lastSegment = paths[paths.length - 1];
  const uuidRegex = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

  if (uuidRegex.test(lastSegment)) {
    const parent = paths[paths.length - 2];
    if (parent === 'doctors') return 'Doctor Profile';
    if (parent === 'nurses') return 'Nurse Profile';
    if (parent === 'patients') return 'Patient Profile';
    return 'Details';
  }

  const erpTitleMap: Record<string, string> = {
    patients: 'Patient MPI',
    opd: 'OPD & Queue',
    clinical: 'Clinical EMR',
    pharmacy: 'Pharmacy FEFO',
    laboratory: 'Laboratory LIS',
    billing: 'ERP Billing',
    ipd: 'IPD & Bed Census',
    emergency: 'Emergency (ER)',
    radiology: 'Radiology PACS',
    fhir: 'FHIR R4 & Audit',
    finance: 'Finance GL',
    insurance: 'Insurance & TPA',
    procurement: 'Procurement',
    assets: 'Biomedical Assets',
    hr: 'HR & Payroll',
    admin: 'Executive Admin',
  };
  if (paths[0] === 'erp' && paths[1] && erpTitleMap[paths[1]]) {
    return erpTitleMap[paths[1]];
  }

  const title = lastSegment;
  return title.charAt(0).toUpperCase() + title.slice(1).replace('-', ' ');
}

export default function DashboardLayout({
  children,
}: {
  children: React.ReactNode;
}) {
  const router = useRouter();
  const pathname = usePathname();
  const dispatch = useAppDispatch();
  const { isAuthenticated, user } = useAppSelector((state) => state.auth);
  const { notifications } = useAppSelector((state) => state.chat);
  const { branches, activeBranchId } = useAppSelector((state) => state.erp);
  const isDesktop = useAppSelector((state) => state.desktop?.isDesktop ?? false);
  const sidebarCollapsed = useAppSelector((state) => state.desktop?.sidebarCollapsed ?? false);
  const wideMode = useAppSelector((state) => state.desktop?.wideMode ?? true);
  const [mounted, setMounted] = useState(false);
  const [isEmbedded, setIsEmbedded] = useState(false);
  const [isDropdownOpen, setIsDropdownOpen] = useState(false);
  const unreadCount = notifications.filter((n) => !n.isRead).length;

  useEffect(() => {
    const timer = setTimeout(() => {
      setMounted(true);
      if (typeof window !== 'undefined') {
        const params = new URLSearchParams(window.location.search);
        setIsEmbedded(params.get('embed') === '1');
      }
    }, 0);

    const token = typeof window !== 'undefined' ? localStorage.getItem('token') : null;
    if (!isAuthenticated && !token) {
      router.push('/login');
    } else if (token) {
      signalRService.startConnections(token);
      dispatch(loadErpContext());
    }

    return () => {
      clearTimeout(timer);
      signalRService.stopConnections();
    };
  }, [isAuthenticated, router, dispatch]);

  const pageTitle = resolvePageTitle(pathname);

  useEffect(() => {
    if (!mounted || isEmbedded) return;
    dispatch(openWorkspaceTab({ href: pathname, label: pageTitle }));
  }, [dispatch, isEmbedded, mounted, pageTitle, pathname]);

  if (!mounted || (!isAuthenticated && (typeof window !== 'undefined' && !localStorage.getItem('token')))) {
    return (
      <div className="flex h-screen w-screen items-center justify-center bg-[var(--background)]">
        <div className="animate-shimmer w-8 h-8 rounded-full"></div>
      </div>
    );
  }

  // Clean chromeless rendering when mounted inside DesktopSplitPane iframe (?embed=1)
  if (isEmbedded) {
    return (
      <div className="min-h-screen bg-[var(--background)] p-5">
        {children}
      </div>
    );
  }

  return (
    <div className="flex min-h-screen bg-[var(--background)]">
      <Sidebar />

      <div
        className={`flex-1 flex flex-col min-h-screen min-w-0 transition-all duration-300 ${
          sidebarCollapsed ? 'ml-20' : 'ml-64'
        }`}
      >
        {/* Ultra-Wide Executive TopBar */}
        <header
          className={`h-16 border-b border-secondary-200/40 dark:border-slate-800/80 px-6 flex items-center justify-between sticky ${
            isDesktop ? 'top-10' : 'top-0'
          } z-30 bg-white/80 dark:bg-slate-950/80 backdrop-blur-xl transition-all duration-300`}
        >
          <div className="flex items-center space-x-3 min-w-0">
            <h1 className="text-xl font-black text-secondary-900 dark:text-white tracking-tight truncate">
              {pageTitle}
            </h1>
          </div>

          <div className="flex items-center space-x-3">
            {/* Wide / Standard Canvas Toggle */}
            <button
              type="button"
              onClick={() => dispatch(setWideMode(!wideMode))}
              title={wideMode ? 'Switch to standard centered width' : 'Switch to Ultra-Wide desktop canvas'}
              className="hidden xl:inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-xl text-[11px] font-bold bg-secondary-100/70 dark:bg-slate-900 border border-secondary-200/60 dark:border-slate-800 text-secondary-700 dark:text-slate-300 hover:border-primary-400 transition-colors cursor-pointer"
            >
              {wideMode ? <Maximize className="w-3.5 h-3.5 text-primary-600" /> : <Minimize className="w-3.5 h-3.5" />}
              <span>{wideMode ? 'Wide' : 'Compact'}</span>
            </button>

            {branches.length > 0 && (
              <div className="hidden lg:flex items-center gap-2 px-3 py-1.5 rounded-xl bg-primary-50/70 dark:bg-primary-950/30 border border-primary-200/60 dark:border-primary-800/50">
                <Building2 className="w-4 h-4 text-primary-600 dark:text-primary-400 shrink-0" />
                <select
                  aria-label="Active Hospital Branch"
                  value={activeBranchId || branches[0]?.id || ''}
                  onChange={(e) => dispatch(setActiveBranchId(e.target.value))}
                  className="bg-transparent text-xs font-extrabold text-secondary-900 dark:text-white outline-none cursor-pointer pr-1"
                >
                  {branches.map((b) => (
                    <option key={b.id} value={b.id} className="bg-white dark:bg-slate-900 text-secondary-900 dark:text-white">
                      {b.code} — {b.name}
                    </option>
                  ))}
                </select>
              </div>
            )}

            <button
              type="button"
              onClick={() => dispatch(setCommandPaletteOpen(true))}
              className="hidden md:flex items-center gap-2 px-3 py-1.5 text-xs w-60 rounded-xl bg-secondary-50/70 dark:bg-slate-900/70 border border-secondary-200/60 dark:border-slate-800 text-secondary-400 hover:border-primary-400 transition-colors cursor-pointer"
            >
              <Search className="w-4 h-4 shrink-0" />
              <span className="flex-1 text-left truncate">Search ERP or MPI...</span>
              <kbd className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-secondary-200/70 dark:bg-slate-800 text-secondary-500">
                Ctrl+K
              </kbd>
            </button>

            <div className="relative">
              <button
                onClick={() => setIsDropdownOpen(!isDropdownOpen)}
                className="relative p-2 text-secondary-500 hover:text-primary-600 dark:hover:text-primary-400 hover:bg-primary-50 dark:hover:bg-primary-950/20 transition-all rounded-xl cursor-pointer"
              >
                <Bell className="w-5 h-5" />
                {unreadCount > 0 && (
                  <span className="absolute top-1.5 right-1.5 px-1.5 py-0.5 text-[9px] font-bold text-white bg-red-500 rounded-full leading-none flex items-center justify-center min-w-[16px] min-h-[16px] border border-white dark:border-slate-950">
                    {unreadCount}
                  </span>
                )}
              </button>

              {isDropdownOpen && (
                <>
                  <div className="fixed inset-0 z-40" onClick={() => setIsDropdownOpen(false)} />
                  <div className="absolute right-0 mt-3 w-80 md:w-96 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl shadow-2xl z-50 overflow-hidden">
                    <div className="px-4 py-3.5 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between bg-slate-50 dark:bg-slate-900/50">
                      <h3 className="text-sm font-extrabold text-secondary-900 dark:text-white flex items-center">
                        <Bell className="w-4 h-4 mr-2 text-primary-500" />
                        Notifications
                      </h3>
                      {unreadCount > 0 && (
                        <button
                          onClick={() => dispatch(markAllAsRead())}
                          className="text-xs font-bold text-primary-600 dark:text-primary-400 hover:underline flex items-center cursor-pointer"
                        >
                          <CheckCheck className="w-3.5 h-3.5 mr-1" />
                          Read all
                        </button>
                      )}
                    </div>

                    <div className="max-h-[320px] overflow-y-auto">
                      {notifications.length === 0 ? (
                        <div className="px-4 py-8 text-center text-secondary-400 dark:text-slate-500">
                          <Bell className="w-8 h-8 mx-auto mb-2 opacity-40" />
                          <p className="text-xs font-semibold">No notifications yet</p>
                        </div>
                      ) : (
                        notifications.map((item) => {
                          const isChat = item.message.toLowerCase().includes('message') || item.message.toLowerCase().includes('chat');
                          const isAppt = item.message.toLowerCase().includes('appointment') || item.message.toLowerCase().includes('schedule');

                          return (
                            <div
                              key={item.id}
                              onClick={() => !item.isRead && dispatch(markAsRead(item.id))}
                              className={`px-4 py-3 border-b border-slate-100 dark:border-slate-800/50 flex items-start space-x-3 transition-colors cursor-pointer hover:bg-slate-50 dark:hover:bg-slate-800/30 ${
                                !item.isRead ? 'bg-primary-50/20 dark:bg-primary-950/5' : ''
                              }`}
                            >
                              <div
                                className={`p-2 rounded-lg shrink-0 ${
                                  isChat
                                    ? 'bg-green-50 dark:bg-green-950/20 text-green-600 dark:text-green-400'
                                    : isAppt
                                      ? 'bg-blue-50 dark:bg-blue-950/20 text-blue-600 dark:text-blue-400'
                                      : 'bg-primary-50 dark:bg-primary-950/20 text-primary-600 dark:text-primary-400'
                                }`}
                              >
                                {isChat ? <MessageSquare className="w-4 h-4" /> : isAppt ? <Calendar className="w-4 h-4" /> : <Info className="w-4 h-4" />}
                              </div>
                              <div className="flex-1 min-w-0">
                                <p className={`text-xs leading-normal ${!item.isRead ? 'font-bold text-slate-900 dark:text-white' : 'text-slate-500 dark:text-slate-400'}`}>
                                  {item.message}
                                </p>
                                <span className="text-[10px] text-slate-400 dark:text-slate-500 mt-1 block font-medium">
                                  {new Date(item.sentAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}
                                </span>
                              </div>
                              {!item.isRead && <div className="w-2 h-2 rounded-full bg-primary-500 mt-1.5 shrink-0" />}
                            </div>
                          );
                        })
                      )}
                    </div>

                    {notifications.length > 0 && (
                      <div className="px-4 py-2 border-t border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-900/50 flex justify-center">
                        <button
                          onClick={() => dispatch(clearNotifications())}
                          className="text-xs font-bold text-red-600 dark:text-red-400 hover:underline flex items-center cursor-pointer py-1"
                        >
                          <Trash2 className="w-3.5 h-3.5 mr-1" />
                          Clear all
                        </button>
                      </div>
                    )}
                  </div>
                </>
              )}
            </div>

            <div className="flex items-center space-x-2.5 pl-3 border-l border-secondary-200/50 dark:border-slate-800/60">
              <div className="text-right hidden sm:block">
                <p className="text-xs font-extrabold text-secondary-900 dark:text-white leading-tight">
                  {user?.firstName} {user?.lastName}
                </p>
                <p className="text-[10px] font-black text-primary-600 dark:text-primary-400 uppercase tracking-widest mt-0.5">
                  {user?.role}
                </p>
              </div>
              <div className="w-8 h-8 rounded-xl bg-gradient-to-br from-primary-500 to-teal-600 flex items-center justify-center text-white font-black text-xs shadow-md shadow-primary-500/20">
                {user?.firstName?.[0] || 'U'}
              </div>
            </div>
          </div>
        </header>

        {/* Multi-Tab Desktop Workspace Strip */}
        <DesktopTabStrip />

        {/* Main Ultra-Wide / Dual-Pane Content Area */}
        <main className={`flex-1 ${wideMode ? 'p-6 lg:px-8' : 'p-8'}`}>
          <div className={wideMode ? 'w-full max-w-[2000px] mx-auto' : 'max-w-7xl mx-auto'}>
            <DesktopSplitPane>{children}</DesktopSplitPane>
          </div>
        </main>

        <NotificationToast />
      </div>
    </div>
  );
}

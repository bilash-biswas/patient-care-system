'use client';

import React, { useState } from 'react';
import { useRouter } from 'next/navigation';
import { Lock, LogOut, ShieldCheck } from 'lucide-react';
import { authApi } from '@/core/api';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { logout, setCredentials } from '@/presentation/store/slices/authSlice';
import { setWorkstationLocked } from '@/presentation/store/slices/desktopSlice';
import { resetErpContext } from '@/presentation/store/slices/erpSlice';

export function WorkstationLockOverlay() {
  const router = useRouter();
  const dispatch = useAppDispatch();
  const { isWorkstationLocked } = useAppSelector((s) => s.desktop);
  const { user, isAuthenticated } = useAppSelector((s) => s.auth);
  const { branches, activeBranchId } = useAppSelector((s) => s.erp);

  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (!isWorkstationLocked || !isAuthenticated || !user) return null;

  const activeBranch = branches.find((b) => b.id === activeBranchId);

  const handleUnlock = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!password.trim()) return;
    setBusy(true);
    setError(null);
    try {
      const res = await authApi.login({ email: user.email, password });
      const data = res.data?.data;
      if (data?.token && data?.user) {
        dispatch(
          setCredentials({
            user: data.user,
            token: data.token,
            refreshToken: data.refreshToken,
          })
        );
        if (data.refreshToken) {
          void getDesktopBridge()?.secrets.set('refreshToken', data.refreshToken);
        }
        setPassword('');
        dispatch(setWorkstationLocked(false));
      } else {
        setError('Unable to verify workstation credentials.');
      }
    } catch {
      setError('Incorrect password. Please try again or switch user.');
    } finally {
      setBusy(false);
    }
  };

  const handleSwitchUser = async () => {
    void getDesktopBridge()?.secrets.delete('refreshToken');
    dispatch(setWorkstationLocked(false));
    dispatch(resetErpContext());
    dispatch(logout());
    router.push('/login');
  };

  return (
    <div
      data-testid="workstation-lock-overlay"
      className="fixed inset-0 z-[80] bg-slate-950/90 backdrop-blur-xl flex items-center justify-center p-4"
    >
      <div className="w-full max-w-md bg-white dark:bg-slate-900 border border-secondary-200 dark:border-slate-800 rounded-3xl shadow-2xl p-8 text-center">
        <div className="w-14 h-14 mx-auto rounded-2xl bg-gradient-to-br from-teal-500 to-teal-700 flex items-center justify-center text-white shadow-lg shadow-teal-500/20 mb-4">
          <Lock className="w-7 h-7" />
        </div>
        <h2 className="text-xl font-black text-secondary-900 dark:text-white">Workstation Locked</h2>
        <p className="text-xs text-secondary-500 mt-1">
          PHI screen protection active for{' '}
          <span className="font-bold text-secondary-800 dark:text-slate-200">
            {user.firstName} {user.lastName}
          </span>{' '}
          ({user.role})
        </p>
        {activeBranch && (
          <p className="text-[11px] font-bold text-primary-600 dark:text-primary-400 mt-1">
            Branch: {activeBranch.code} — {activeBranch.name}
          </p>
        )}

        <form onSubmit={handleUnlock} className="mt-6 space-y-3 text-left">
          <label className="block text-xs font-extrabold text-secondary-700 dark:text-slate-200">
            Re-enter password to unlock ({user.email})
          </label>
          <input
            type="password"
            autoFocus
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Enter your password"
            className="input-field w-full py-2.5 text-sm"
          />
          {error && <p className="text-xs font-bold text-red-600 dark:text-red-400">{error}</p>}
          <button
            type="submit"
            disabled={busy}
            className="w-full py-2.5 rounded-xl bg-primary-600 hover:bg-primary-700 text-white text-xs font-extrabold flex items-center justify-center gap-2 cursor-pointer disabled:opacity-50"
          >
            <ShieldCheck className="w-4 h-4" />
            {busy ? 'Verifying...' : 'Unlock Workstation'}
          </button>
        </form>

        <button
          type="button"
          onClick={handleSwitchUser}
          className="mt-4 inline-flex items-center gap-1.5 text-xs font-bold text-secondary-500 hover:text-red-600 cursor-pointer"
        >
          <LogOut className="w-3.5 h-3.5" />
          Sign out &amp; switch clinician
        </button>
      </div>
    </div>
  );
}

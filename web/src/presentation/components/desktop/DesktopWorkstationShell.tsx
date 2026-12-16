'use client';

import React, { useEffect } from 'react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  hydrateDesktopWorkstation,
  setCommandPaletteOpen,
  setServerSettingsOpen,
  setWorkstationLocked,
} from '@/presentation/store/slices/desktopSlice';
import { CommandPalette } from './CommandPalette';
import { DesktopTitleBar } from './DesktopTitleBar';
import { ServerSettingsModal } from './ServerSettingsModal';
import { WorkstationLockOverlay } from './WorkstationLockOverlay';

export function DesktopWorkstationShell({ children }: { children: React.ReactNode }) {
  const dispatch = useAppDispatch();
  const { isDesktop, idleLockMinutes, isCommandPaletteOpen } = useAppSelector((s) => s.desktop);
  const { isAuthenticated, refreshToken } = useAppSelector((s) => s.auth);

  // 1. Hydrate workstation config from Electron preload IPC on startup
  useEffect(() => {
    void dispatch(hydrateDesktopWorkstation());
  }, [dispatch]);

  // 2. Sync refresh token into OS-encrypted safeStorage vault on Desktop
  useEffect(() => {
    const bridge = getDesktopBridge();
    if (!bridge) return;
    if (isAuthenticated && refreshToken) {
      void bridge.secrets.set('refreshToken', refreshToken);
    } else if (!isAuthenticated) {
      void bridge.secrets.delete('refreshToken');
    }
  }, [isAuthenticated, refreshToken]);

  // 3. Subscribe to Electron tray / menu shortcut events
  useEffect(() => {
    const bridge = getDesktopBridge();
    if (!bridge) return;
    return bridge.events.onShortcut((evt) => {
      if (evt === 'open-command-palette') {
        dispatch(setCommandPaletteOpen(true));
      } else if (evt === 'open-server-settings') {
        dispatch(setServerSettingsOpen(true));
      } else if (evt === 'lock-workstation' && isAuthenticated) {
        dispatch(setWorkstationLocked(true));
      }
    });
  }, [dispatch, isAuthenticated]);

  // 4. Global keyboard shortcuts (Ctrl+K Command Palette, Ctrl+Shift+L Lock, Ctrl+, Settings)
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const mod = e.ctrlKey || e.metaKey;
      if (mod && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        dispatch(setCommandPaletteOpen(!isCommandPaletteOpen));
      } else if (isDesktop && mod && e.shiftKey && e.key.toLowerCase() === 'l' && isAuthenticated) {
        e.preventDefault();
        dispatch(setWorkstationLocked(true));
      } else if (isDesktop && mod && e.key === ',') {
        e.preventDefault();
        dispatch(setServerSettingsOpen(true));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [dispatch, isAuthenticated, isCommandPaletteOpen, isDesktop]);

  // 5. HIPAA workstation idle auto-lock timer
  useEffect(() => {
    if (!isDesktop || !isAuthenticated || idleLockMinutes <= 0) return;

    let timer: ReturnType<typeof setTimeout>;
    const resetTimer = () => {
      clearTimeout(timer);
      timer = setTimeout(() => {
        dispatch(setWorkstationLocked(true));
      }, idleLockMinutes * 60 * 1000);
    };

    const events = ['mousemove', 'mousedown', 'keydown', 'scroll', 'touchstart'];
    events.forEach((evt) => window.addEventListener(evt, resetTimer, { passive: true }));
    resetTimer();

    return () => {
      clearTimeout(timer);
      events.forEach((evt) => window.removeEventListener(evt, resetTimer));
    };
  }, [dispatch, idleLockMinutes, isAuthenticated, isDesktop]);

  return (
    <>
      <DesktopTitleBar />
      <div className={isDesktop ? 'pt-10 min-h-screen flex flex-col flex-1' : 'min-h-screen flex flex-col flex-1'}>
        {children}
      </div>
      <CommandPalette />
      <ServerSettingsModal />
      <WorkstationLockOverlay />
    </>
  );
}

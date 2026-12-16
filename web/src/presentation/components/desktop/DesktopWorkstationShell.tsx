'use client';

import React, { useEffect } from 'react';
import { getDesktopBridge } from '@/core/desktop';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import {
  hydrateDesktopWorkstation,
  setCommandPaletteOpen,
  setServerHeartbeat,
  setServerSettingsOpen,
  setSplitPaneRoute,
  setWorkstationLocked,
  toggleSidebarCollapsed,
  updateDesktopZoom,
} from '@/presentation/store/slices/desktopSlice';
import { CommandPalette } from './CommandPalette';
import { DesktopTitleBar } from './DesktopTitleBar';
import { ServerSettingsModal } from './ServerSettingsModal';
import { WorkstationLockOverlay } from './WorkstationLockOverlay';

export function DesktopWorkstationShell({ children }: { children: React.ReactNode }) {
  const dispatch = useAppDispatch();
  const {
    isDesktop,
    apiBaseUrl,
    idleLockMinutes,
    isCommandPaletteOpen,
    zoomPercent,
    splitPaneRoute,
  } = useAppSelector((s) => s.desktop);
  const { isAuthenticated, refreshToken } = useAppSelector((s) => s.auth);

  // 1. Hydrate workstation config from Electron preload IPC on startup
  useEffect(() => {
    void dispatch(hydrateDesktopWorkstation());
  }, [dispatch]);

  // 2. Live Hospital API Server health heartbeat every 30s in Desktop mode
  useEffect(() => {
    const bridge = getDesktopBridge();
    if (!bridge || !isDesktop) return;

    let active = true;
    const probe = async () => {
      try {
        const res = await bridge.config.probeServer(apiBaseUrl);
        if (!active) return;
        dispatch(
          setServerHeartbeat({
            status: res.reachable ? 'online' : 'offline',
            latencyMs: res.reachable ? res.latencyMs : null,
          })
        );
      } catch {
        if (active) dispatch(setServerHeartbeat({ status: 'offline', latencyMs: null }));
      }
    };

    void probe();
    const interval = setInterval(() => void probe(), 30000);
    return () => {
      active = false;
      clearInterval(interval);
    };
  }, [apiBaseUrl, dispatch, isDesktop]);

  // 3. Sync refresh token into OS-encrypted safeStorage vault on Desktop
  useEffect(() => {
    const bridge = getDesktopBridge();
    if (!bridge) return;
    if (isAuthenticated && refreshToken) {
      void bridge.secrets.set('refreshToken', refreshToken);
    } else if (!isAuthenticated) {
      void bridge.secrets.delete('refreshToken');
    }
  }, [isAuthenticated, refreshToken]);

  // 4. Subscribe to Electron tray / menu shortcut events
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
      } else if (evt === 'toggle-split-view') {
        dispatch(setSplitPaneRoute(splitPaneRoute ? null : '/erp/emergency'));
      } else if (evt === 'toggle-sidebar') {
        dispatch(toggleSidebarCollapsed());
      }
    });
  }, [dispatch, isAuthenticated, splitPaneRoute]);

  // 5. Global keyboard shortcuts
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const mod = e.ctrlKey || e.metaKey;
      if (mod && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        dispatch(setCommandPaletteOpen(!isCommandPaletteOpen));
      } else if (mod && e.key.toLowerCase() === 'b') {
        e.preventDefault();
        dispatch(toggleSidebarCollapsed());
      } else if (mod && e.key === '\\') {
        e.preventDefault();
        dispatch(setSplitPaneRoute(splitPaneRoute ? null : '/erp/emergency'));
      } else if (isDesktop && mod && e.shiftKey && e.key.toLowerCase() === 'l' && isAuthenticated) {
        e.preventDefault();
        dispatch(setWorkstationLocked(true));
      } else if (isDesktop && mod && e.key === ',') {
        e.preventDefault();
        dispatch(setServerSettingsOpen(true));
      } else if (isDesktop && mod && (e.key === '=' || e.key === '+')) {
        e.preventDefault();
        void dispatch(updateDesktopZoom(zoomPercent + 10));
      } else if (isDesktop && mod && e.key === '-') {
        e.preventDefault();
        void dispatch(updateDesktopZoom(zoomPercent - 10));
      } else if (isDesktop && mod && e.key === '0') {
        e.preventDefault();
        void dispatch(updateDesktopZoom(100));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [dispatch, isAuthenticated, isCommandPaletteOpen, isDesktop, splitPaneRoute, zoomPercent]);

  // 6. HIPAA workstation idle auto-lock timer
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

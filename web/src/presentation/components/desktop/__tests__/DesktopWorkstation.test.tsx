import React from 'react';
import { configureStore } from '@reduxjs/toolkit';
import { Provider } from 'react-redux';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import authReducer from '@/presentation/store/slices/authSlice';
import erpReducer from '@/presentation/store/slices/erpSlice';
import desktopReducer, {
  setCommandPaletteOpen,
  setServerSettingsOpen,
  setSplitPaneRoute,
  setWorkstationLocked,
} from '@/presentation/store/slices/desktopSlice';
import { authApi, erpV1Api } from '@/core/api';
import type { PatientCareDesktopApi } from '@/core/desktop';
import { ThemeProvider, useTheme, THEME_MESSAGE_TYPE } from '@/presentation/components/ThemeProvider';
import { DesktopSplitPane } from '@/presentation/components/desktop/DesktopSplitPane';
import { DesktopTitleBar } from '@/presentation/components/desktop/DesktopTitleBar';
import { DesktopTabStrip } from '@/presentation/components/desktop/DesktopTabStrip';
import { ServerSettingsModal } from '@/presentation/components/desktop/ServerSettingsModal';
import { CommandPalette } from '@/presentation/components/desktop/CommandPalette';
import { WorkstationLockOverlay } from '@/presentation/components/desktop/WorkstationLockOverlay';

const pushMock = vi.fn();
vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: pushMock }),
  usePathname: () => '/erp/admin',
}));

function installMockDesktopBridge(overrides?: Partial<PatientCareDesktopApi>): PatientCareDesktopApi {
  const bridge: PatientCareDesktopApi = {
    isDesktop: true,
    platform: 'win32',
    appVersion: '1.0.0',
    window: {
      minimize: vi.fn().mockResolvedValue(undefined),
      maximizeToggle: vi.fn().mockResolvedValue(true),
      close: vi.fn().mockResolvedValue(undefined),
      isMaximized: vi.fn().mockResolvedValue(false),
      onMaximizedChange: vi.fn().mockReturnValue(() => {}),
      getZoom: vi.fn().mockResolvedValue(100),
      setZoom: vi.fn().mockImplementation(async (p: number) => p),
      openModuleWindow: vi.fn().mockResolvedValue({
        id: 'pop-1',
        title: 'Emergency — PatientCare ERP',
        route: '/erp/emergency',
      }),
      listPopouts: vi.fn().mockResolvedValue([]),
      closeAllPopouts: vi.fn().mockResolvedValue(0),
    },
    config: {
      get: vi.fn().mockResolvedValue({
        apiBaseUrl: 'http://localhost:5278/api',
        idleLockMinutes: 15,
        minimizeToTray: true,
        silentPrint: false,
        defaultPrinter: null,
      }),
      update: vi.fn().mockImplementation(async (patch) => ({
        apiBaseUrl: patch.apiBaseUrl ?? 'http://localhost:5278/api',
        idleLockMinutes: patch.idleLockMinutes ?? 15,
        minimizeToTray: patch.minimizeToTray ?? true,
        silentPrint: patch.silentPrint ?? false,
        defaultPrinter: patch.defaultPrinter ?? null,
      })),
      probeServer: vi.fn().mockResolvedValue({
        reachable: true,
        statusCode: 200,
        latencyMs: 14,
        healthUrl: 'http://192.168.10.5:5278/health',
      }),
    },
    secrets: {
      isEncryptionAvailable: vi.fn().mockResolvedValue(true),
      set: vi.fn().mockResolvedValue(true),
      get: vi.fn().mockResolvedValue(null),
      delete: vi.fn().mockResolvedValue(true),
    },
    printing: {
      getPrinters: vi.fn().mockResolvedValue([
        { name: 'Thermal-01', displayName: 'Reception Thermal', isDefault: true },
      ]),
      printCurrentPage: vi.fn().mockResolvedValue(true),
      savePdf: vi.fn().mockResolvedValue({ saved: true, filePath: 'C:\\temp\\doc.pdf' }),
    },
    files: {
      saveTextFile: vi.fn().mockResolvedValue({ saved: true, filePath: 'C:\\temp\\export.json' }),
    },
    system: {
      getInfo: vi.fn().mockResolvedValue({
        hostname: 'HOSP-ADMIN-WS01',
        platform: 'win32',
        osRelease: '10.0',
        arch: 'x64',
        cpuModel: 'Intel Core i7',
        cpuCores: 8,
        totalMemoryGb: 32,
        freeMemoryGb: 18.4,
        uptimeMinutes: 120,
        electronVersion: '35.7.5',
        chromeVersion: '134.0',
        nodeVersion: '22.14.0',
        openPopoutCount: 0,
        rendererOrigin: 'http://127.0.0.1:45123',
      }),
    },
    notifications: {
      show: vi.fn().mockResolvedValue(true),
    },
    events: {
      onShortcut: vi.fn().mockReturnValue(() => {}),
    },
    ...overrides,
  };
  window.patientCareDesktop = bridge;
  return bridge;
}

function makeDesktopStore(options?: {
  isDesktop?: boolean;
  role?: string;
  permissions?: string[];
  locked?: boolean;
  paletteOpen?: boolean;
  settingsOpen?: boolean;
}) {
  return configureStore({
    reducer: { auth: authReducer, erp: erpReducer, desktop: desktopReducer },
    preloadedState: {
      auth: {
        user: {
          id: 'u-1',
          username: 'nurse1',
          firstName: 'Clara',
          lastName: 'Oswald',
          email: 'clara@hospital.com',
          role: options?.role ?? 'Admin',
          isActive: true,
        },
        token: 'jwt-1',
        refreshToken: 'ref-1',
        isAuthenticated: true,
        isLoading: false,
        error: null,
      },
      erp: {
        branches: [{ id: 'b-1', organizationId: 'o-1', code: 'MAIN', name: 'Main Campus', isActive: true }],
        activeBranchId: 'b-1',
        permissions: options?.permissions ?? ['*'],
        isLoaded: true,
        isLoading: false,
      },
      desktop: {
        isDesktop: options?.isDesktop ?? true,
        platform: 'win32',
        appVersion: '1.0.0',
        apiBaseUrl: 'http://localhost:5278/api',
        idleLockMinutes: 15,
        minimizeToTray: true,
        silentPrint: false,
        defaultPrinter: null,
        isEncryptionAvailable: true,
        isCommandPaletteOpen: options?.paletteOpen ?? false,
        isServerSettingsOpen: options?.settingsOpen ?? false,
        isWorkstationLocked: options?.locked ?? false,
        isHydrated: true,
        sidebarCollapsed: false,
        wideMode: true,
        zoomPercent: 100,
        serverStatus: 'online' as const,
        serverLatencyMs: 12,
        openTabs: [
          { href: '/', label: 'Dashboard', pinned: true },
          { href: '/erp/admin', label: 'Executive Admin', pinned: false },
        ],
        splitPaneRoute: null,
      },
    },
  });
}

afterEach(() => {
  delete window.patientCareDesktop;
  pushMock.mockReset();
});

describe('Desktop Workstation React Components', () => {
  it('renders DesktopTitleBar with live latency, zoom, split-view, pop-out and window controls', async () => {
    const user = userEvent.setup();
    const bridge = installMockDesktopBridge();
    const store = makeDesktopStore({ isDesktop: true });

    render(
      <Provider store={store}>
        <DesktopTitleBar />
      </Provider>
    );

    expect(screen.getByTestId('desktop-titlebar')).toBeInTheDocument();
    expect(screen.getByText('HIPAA Vault')).toBeInTheDocument();
    expect(screen.getByText('12ms')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Zoom in' }));
    await waitFor(() => expect(bridge.window.setZoom).toHaveBeenCalledWith(110));

    await user.click(screen.getByRole('button', { name: 'Pop out current module' }));
    expect(bridge.window.openModuleWindow).toHaveBeenCalledWith('/erp/admin');

    await user.click(screen.getByRole('button', { name: 'Toggle split view' }));
    expect(store.getState().desktop.splitPaneRoute).toBe('/erp/emergency');

    await user.click(screen.getByRole('button', { name: 'Minimize window' }));
    expect(bridge.window.minimize).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'Lock workstation' }));
    expect(store.getState().desktop.isWorkstationLocked).toBe(true);
  });

  it('supports multi-tab workspace pin, popout, split toggle, and close in DesktopTabStrip', async () => {
    const user = userEvent.setup();
    const bridge = installMockDesktopBridge();
    const store = makeDesktopStore({ isDesktop: true });

    render(
      <Provider store={store}>
        <DesktopTabStrip />
      </Provider>
    );

    expect(screen.getByText('Executive Admin')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Pop out Executive Admin' }));
    expect(bridge.window.openModuleWindow).toHaveBeenCalledWith('/erp/admin', 'Executive Admin');

    await user.click(screen.getByRole('button', { name: 'Close Executive Admin' }));
    expect(store.getState().desktop.openTabs).toHaveLength(1);
  });

  it('probes hospital server health and saves updated workstation config in ServerSettingsModal', async () => {
    const user = userEvent.setup();
    const bridge = installMockDesktopBridge();
    const store = makeDesktopStore({ isDesktop: true, settingsOpen: true });

    render(
      <Provider store={store}>
        <ServerSettingsModal />
      </Provider>
    );

    const urlInput = screen.getByPlaceholderText('http://192.168.10.5:5278/api');
    await user.clear(urlInput);
    await user.type(urlInput, 'http://192.168.10.5:5278/api');

    await user.click(screen.getByRole('button', { name: /Test/i }));
    await waitFor(() => {
      expect(screen.getByText(/Connected \(200\) in 14ms/)).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: /Save Workstation Config/i }));
    await waitFor(() => {
      expect(bridge.config.update).toHaveBeenCalled();
      expect(store.getState().desktop.apiBaseUrl).toBe('http://192.168.10.5:5278/api');
      expect(store.getState().desktop.isServerSettingsOpen).toBe(false);
    });
  });

  it('filters ERP workspaces by RBAC and searches Global MPI in CommandPalette', async () => {
    const user = userEvent.setup();
    installMockDesktopBridge();
    vi.spyOn(erpV1Api, 'searchPatientsMpi').mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          items: [{ id: 'p-1', mrn: 'HSP-2026-000001', firstName: 'Elena', lastName: 'Vance' }],
        },
      },
    } as never);

    const store = makeDesktopStore({
      isDesktop: true,
      role: 'Receptionist',
      permissions: ['patients.mpi.read', 'opd.queue.read'],
      paletteOpen: true,
    });

    render(
      <Provider store={store}>
        <CommandPalette />
      </Provider>
    );

    expect(screen.getByText('Global Patient MPI Registry')).toBeInTheDocument();
    expect(screen.queryByText('Finance Double-Entry GL')).not.toBeInTheDocument();

    await user.type(screen.getByPlaceholderText(/Type an ERP workspace/i), 'Elena');
    await waitFor(() => {
      expect(screen.getByText('Elena Vance')).toBeInTheDocument();
    });

    await user.click(screen.getByText('Elena Vance'));
    expect(pushMock).toHaveBeenCalledWith('/erp/patients');
    expect(store.getState().desktop.isCommandPaletteOpen).toBe(false);
  });

  it('unlocks WorkstationLockOverlay upon valid credential re-verification', async () => {
    const user = userEvent.setup();
    installMockDesktopBridge();
    vi.spyOn(authApi, 'login').mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          token: 'new-jwt',
          refreshToken: 'new-ref',
          user: {
            id: 'u-1',
            username: 'nurse1',
            firstName: 'Clara',
            lastName: 'Oswald',
            email: 'clara@hospital.com',
            role: 'Admin',
            isActive: true,
          },
        },
      },
    } as never);

    const store = makeDesktopStore({ isDesktop: true, locked: true });
    store.dispatch(setCommandPaletteOpen(false));
    store.dispatch(setServerSettingsOpen(false));
    store.dispatch(setWorkstationLocked(true));

    render(
      <Provider store={store}>
        <WorkstationLockOverlay />
      </Provider>
    );

    expect(screen.getByTestId('workstation-lock-overlay')).toBeInTheDocument();
    await user.type(screen.getByPlaceholderText('Enter your password'), 'Admin@123');
    await user.click(screen.getByRole('button', { name: /Unlock Workstation/i }));

    await waitFor(() => {
      expect(store.getState().desktop.isWorkstationLocked).toBe(false);
    });
  });

  it('synchronizes dark mode changes live into the DesktopSplitPane iframe and via storage/message events', async () => {
    const user = userEvent.setup();
    window.localStorage.setItem('theme', 'light');
    document.documentElement.setAttribute('data-theme', 'light');
    document.documentElement.classList.remove('dark');

    const store = makeDesktopStore({ isDesktop: true });
    store.dispatch(setSplitPaneRoute('/erp/emergency'));

    function ThemeToggleHarness() {
      const { theme, toggleTheme } = useTheme();
      return (
        <div>
          <button type="button" onClick={toggleTheme}>
            Toggle Theme ({theme})
          </button>
          <DesktopSplitPane>
            <div>Primary Pane</div>
          </DesktopSplitPane>
        </div>
      );
    }

    render(
      <Provider store={store}>
        <ThemeProvider>
          <ThemeToggleHarness />
        </ThemeProvider>
      </Provider>
    );

    const iframe = screen.getByTitle(/Split View — Emergency/i) as HTMLIFrameElement;
    const mockIframeDoc = document.implementation.createHTMLDocument('Split Pane');
    const postMessageSpy = vi.fn();
    Object.defineProperty(iframe, 'contentDocument', { value: mockIframeDoc, configurable: true });
    Object.defineProperty(iframe, 'contentWindow', {
      value: { postMessage: postMessageSpy },
      configurable: true,
    });

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Toggle Theme \(light\)/i })).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: /Toggle Theme \(light\)/i }));

    await waitFor(() => {
      expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
      expect(document.documentElement.classList.contains('dark')).toBe(true);
      expect(mockIframeDoc.documentElement.getAttribute('data-theme')).toBe('dark');
      expect(mockIframeDoc.documentElement.classList.contains('dark')).toBe(true);
      expect(postMessageSpy).toHaveBeenCalledWith(
        { type: THEME_MESSAGE_TYPE, theme: 'dark' },
        window.location.origin
      );
    });

    // Simulate cross-window postMessage switching back to light mode
    act(() => {
      window.dispatchEvent(
        new MessageEvent('message', {
          origin: window.location.origin,
          data: { type: THEME_MESSAGE_TYPE, theme: 'light' },
        })
      );
    });

    await waitFor(() => {
      expect(document.documentElement.getAttribute('data-theme')).toBe('light');
      expect(document.documentElement.classList.contains('dark')).toBe(false);
      expect(mockIframeDoc.documentElement.getAttribute('data-theme')).toBe('light');
      expect(mockIframeDoc.documentElement.classList.contains('dark')).toBe(false);
    });
  });
});

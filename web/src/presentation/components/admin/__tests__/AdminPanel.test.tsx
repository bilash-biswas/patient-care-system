import React from 'react';
import { configureStore } from '@reduxjs/toolkit';
import { Provider } from 'react-redux';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import authReducer from '@/presentation/store/slices/authSlice';
import erpReducer from '@/presentation/store/slices/erpSlice';
import desktopReducer from '@/presentation/store/slices/desktopSlice';
import { ExecutiveOverviewTab } from '@/presentation/components/admin/ExecutiveOverviewTab';
import { DesktopWorkstationTab } from '@/presentation/components/admin/DesktopWorkstationTab';

function createAdminStore(isDesktop = true) {
  return configureStore({
    reducer: { auth: authReducer, erp: erpReducer, desktop: desktopReducer },
    preloadedState: {
      auth: {
        user: {
          id: 'u-1',
          username: 'admin',
          firstName: 'Chief',
          lastName: 'Admin',
          email: 'admin@hospital.com',
          role: 'SuperAdmin',
          isActive: true,
        },
        token: 'jwt',
        refreshToken: null,
        isAuthenticated: true,
        isLoading: false,
        error: null,
      },
      erp: {
        branches: [
          { id: 'b-1', organizationId: 'o-1', code: 'MAIN', name: 'Main Campus', isActive: true },
          { id: 'b-2', organizationId: 'o-1', code: 'NORTH', name: 'North Clinic', isActive: true },
        ],
        activeBranchId: 'b-1',
        permissions: ['*'],
        isLoaded: true,
        isLoading: false,
      },
      desktop: {
        isDesktop,
        platform: 'win32',
        appVersion: '1.0.0',
        apiBaseUrl: 'http://localhost:5278/api',
        idleLockMinutes: 15,
        minimizeToTray: true,
        silentPrint: false,
        defaultPrinter: null,
        isEncryptionAvailable: true,
        isCommandPaletteOpen: false,
        isServerSettingsOpen: false,
        isWorkstationLocked: false,
        isHydrated: true,
        sidebarCollapsed: false,
        wideMode: true,
        zoomPercent: 100,
        serverStatus: 'online' as const,
        serverLatencyMs: 9,
        openTabs: [{ href: '/', label: 'Dashboard', pinned: true }],
        splitPaneRoute: null,
      },
    },
  });
}

afterEach(() => {
  delete window.patientCareDesktop;
});

describe('Wide Executive Admin Panel Components', () => {
  it('renders IPD ward bars, ER ESI distribution, GL pulse, and switches active campus in ExecutiveOverviewTab', async () => {
    const user = userEvent.setup();
    const store = createAdminStore(false);

    render(
      <Provider store={store}>
        <ExecutiveOverviewTab
          branches={[
            { id: 'b-1', code: 'MAIN', name: 'Main Campus', address: 'Downtown', isActive: true },
            { id: 'b-2', code: 'NORTH', name: 'North Clinic', address: 'Uptown', isActive: true },
          ]}
          telemetry={{
            mpiPatients: 240,
            censusRows: [
              {
                wardId: 'w-1',
                wardCode: 'WARD-ICU',
                wardName: 'Intensive Care',
                totalBeds: 10,
                occupiedBeds: 8,
                availableBeds: 1,
                cleaningBeds: 1,
              },
            ],
            erTotalActive: 6,
            erEsi1: 2,
            erEsi2: 1,
            erEsi3: 2,
            erEsi45: 1,
            erUntriaged: 0,
            totalRevenue: 48200,
            totalExpenses: 21500,
            netIncome: 26700,
            trialBalanced: true,
            pharmacyAlerts: 3,
            assetAlerts: 1,
          }}
        />
      </Provider>
    );

    expect(screen.getByText('Intensive Care')).toBeInTheDocument();
    expect(screen.getByText(/8\/10 occupied \(80%\)/)).toBeInTheDocument();
    expect(screen.getByText('BALANCED')).toBeInTheDocument();

    await user.click(screen.getByText('North Clinic'));
    expect(store.getState().erp.activeBranchId).toBe('b-2');
  });

  it('loads workstation hardware telemetry, local printers, and launches multi-monitor wallboards in DesktopWorkstationTab', async () => {
    const user = userEvent.setup();
    const openModuleWindow = vi.fn().mockResolvedValue({
      id: 'pop-1',
      title: 'Emergency ESI 1-5 Wallboard — PatientCare ERP',
      route: '/erp/emergency',
    });

    window.patientCareDesktop = {
      isDesktop: true,
      platform: 'win32',
      appVersion: '1.0.0',
      window: {
        minimize: vi.fn(),
        maximizeToggle: vi.fn(),
        close: vi.fn(),
        isMaximized: vi.fn().mockResolvedValue(false),
        onMaximizedChange: vi.fn().mockReturnValue(() => {}),
        getZoom: vi.fn().mockResolvedValue(100),
        setZoom: vi.fn().mockResolvedValue(110),
        openModuleWindow,
        listPopouts: vi.fn().mockResolvedValue([]),
        closeAllPopouts: vi.fn().mockResolvedValue(0),
      },
      config: {
        get: vi.fn(),
        update: vi.fn(),
        probeServer: vi.fn(),
      },
      secrets: {
        isEncryptionAvailable: vi.fn().mockResolvedValue(true),
        set: vi.fn(),
        get: vi.fn(),
        delete: vi.fn(),
      },
      printing: {
        getPrinters: vi.fn().mockResolvedValue([
          { name: 'Zebra-01', displayName: 'Zebra Thermal Label', isDefault: true },
        ]),
        printCurrentPage: vi.fn().mockResolvedValue(true),
        savePdf: vi.fn(),
      },
      files: {
        saveTextFile: vi.fn(),
      },
      system: {
        getInfo: vi.fn().mockResolvedValue({
          hostname: 'ICU-STATION-04',
          platform: 'win32',
          osRelease: '10.0',
          arch: 'x64',
          cpuModel: 'AMD Ryzen 7',
          cpuCores: 16,
          totalMemoryGb: 32,
          freeMemoryGb: 20.5,
          uptimeMinutes: 45,
          electronVersion: '35.7.5',
          chromeVersion: '134.0',
          nodeVersion: '22.14.0',
          openPopoutCount: 0,
          rendererOrigin: 'http://127.0.0.1:45123',
        }),
      },
      notifications: { show: vi.fn() },
      events: { onShortcut: vi.fn().mockReturnValue(() => {}) },
    };

    const store = createAdminStore(true);
    render(
      <Provider store={store}>
        <DesktopWorkstationTab />
      </Provider>
    );

    await waitFor(() => {
      expect(screen.getByText('ICU-STATION-04')).toBeInTheDocument();
      expect(screen.getByText('Zebra Thermal Label')).toBeInTheDocument();
    });

    await user.click(screen.getByText('Emergency ESI 1-5 Wallboard'));
    expect(openModuleWindow).toHaveBeenCalledWith('/erp/emergency', 'Emergency ESI 1-5 Wallboard');
  });
});

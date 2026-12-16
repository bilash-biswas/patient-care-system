import React from 'react';
import { configureStore } from '@reduxjs/toolkit';
import { Provider } from 'react-redux';
import { render, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import authReducer from '@/presentation/store/slices/authSlice';
import erpReducer from '@/presentation/store/slices/erpSlice';
import { erpV1Api } from '@/core/api';
import { ErpCommandCenter } from '@/presentation/components/dashboard/ErpCommandCenter';

function mockTelemetryApis() {
  vi.spyOn(erpV1Api, 'searchPatientsMpi').mockResolvedValue({
    data: { success: true, data: { totalCount: 128, items: [] } },
  } as never);
  vi.spyOn(erpV1Api, 'getIpdCensus').mockResolvedValue({
    data: { success: true, data: [{ totalBeds: 20, occupiedBeds: 10 }] },
  } as never);
  vi.spyOn(erpV1Api, 'getErTrackingBoard').mockResolvedValue({
    data: {
      success: true,
      data: {
        totalActive: 4,
        esi1Count: 1,
        visits: [{ id: 'v1' }, { id: 'v2' }, { id: 'v3' }, { id: 'v4' }],
      },
    },
  } as never);
  vi.spyOn(erpV1Api, 'getTrialBalance').mockResolvedValue({
    data: { success: true, data: { isBalanced: true } },
  } as never);
  vi.spyOn(erpV1Api, 'getIncomeStatement').mockResolvedValue({
    data: { success: true, data: { netIncome: 12450.5 } },
  } as never);
  vi.spyOn(erpV1Api, 'getPharmacyAlerts').mockResolvedValue({
    data: { success: true, data: { lowStockCount: 2, nearExpiryCount: 1, expiredCount: 0 } },
  } as never);
  vi.spyOn(erpV1Api, 'getAssetComplianceAlerts').mockResolvedValue({
    data: { success: true, data: { alerts: [{ id: 'a1' }, { id: 'a2' }] } },
  } as never);
}

describe('ErpCommandCenter Dashboard', () => {
  it('renders live branch telemetry KPIs including ErTrackingBoardDto totalActive count', async () => {
    mockTelemetryApis();
    const store = configureStore({
      reducer: { auth: authReducer, erp: erpReducer },
      preloadedState: {
        auth: {
          user: { id: 'u1', username: 'admin', firstName: 'Sys', lastName: 'Admin', email: 'admin@hospital.com', role: 'Admin', isActive: true },
          token: 'tok',
          refreshToken: null,
          isAuthenticated: true,
          isLoading: false,
          error: null,
        },
        erp: {
          branches: [{ id: 'b1', organizationId: 'o1', code: 'MAIN', name: 'Main Campus', isActive: true }],
          activeBranchId: 'b1',
          permissions: ['*'],
          isLoaded: true,
          isLoading: false,
        },
      },
    });

    render(
      <Provider store={store}>
        <ErpCommandCenter />
      </Provider>
    );

    await waitFor(() => {
      expect(screen.getByText('128')).toBeInTheDocument();
      expect(screen.getByText('50%')).toBeInTheDocument();
      expect(screen.getByText('4')).toBeInTheDocument();
      expect(screen.getByText('$12,450.50')).toBeInTheDocument();
      expect(screen.getByText('5')).toBeInTheDocument();
    });
    expect(screen.getByText(/Quick-Launch Hospital ERP Workspaces \(15\)/)).toBeInTheDocument();
  });

  it('filters quick-launch tiles strictly by RBAC permissions for non-Admin roles', async () => {
    mockTelemetryApis();
    const store = configureStore({
      reducer: { auth: authReducer, erp: erpReducer },
      preloadedState: {
        auth: {
          user: { id: 'u2', username: 'labtech', firstName: 'Lab', lastName: 'Tech', email: 'lab@hospital.com', role: 'LabTechnician', isActive: true },
          token: 'tok',
          refreshToken: null,
          isAuthenticated: true,
          isLoading: false,
          error: null,
        },
        erp: {
          branches: [],
          activeBranchId: null,
          permissions: ['lab.order.read'],
          isLoaded: true,
          isLoading: false,
        },
      },
    });

    render(
      <Provider store={store}>
        <ErpCommandCenter />
      </Provider>
    );

    expect(screen.getByText(/Quick-Launch Hospital ERP Workspaces \(1\)/)).toBeInTheDocument();
    expect(screen.getByText('Laboratory LIS')).toBeInTheDocument();
    expect(screen.queryByText('Finance GL')).not.toBeInTheDocument();
  });
});

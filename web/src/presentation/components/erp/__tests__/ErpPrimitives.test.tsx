import React from 'react';
import { configureStore } from '@reduxjs/toolkit';
import { Provider } from 'react-redux';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { Activity } from 'lucide-react';
import authReducer from '@/presentation/store/slices/authSlice';
import erpReducer from '@/presentation/store/slices/erpSlice';
import { erpV1Api } from '@/core/api';
import {
  ErpModal,
  ErpPageHeader,
  extractApiError,
  InlineBanner,
  KpiCard,
  newIdempotencyKey,
  PatientMpiPicker,
  StatusBadge,
  TabBar,
  useErpPermission,
} from '@/presentation/components/erp/ErpPrimitives';

function makeStore(role = 'Receptionist', permissions: string[] = ['patients.mpi.read']) {
  return configureStore({
    reducer: { auth: authReducer, erp: erpReducer },
    preloadedState: {
      auth: {
        user: { id: 'u1', username: 'user1', firstName: 'A', lastName: 'B', email: 'a@b.com', role, isActive: true },
        token: 'tok',
        refreshToken: null,
        isAuthenticated: true,
        isLoading: false,
        error: null,
      },
      erp: {
        branches: [{ id: 'b1', organizationId: 'o1', code: 'MAIN', name: 'Main Hospital', isActive: true }],
        activeBranchId: 'b1',
        permissions,
        isLoaded: true,
        isLoading: false,
      },
    },
  });
}

function PermissionProbe({ perm }: { perm?: string }) {
  const allowed = useErpPermission(perm);
  return <div>{allowed ? 'ALLOWED' : 'DENIED'}</div>;
}

describe('ErpPrimitives utilities', () => {
  it('extracts structured API messages and falls back cleanly', () => {
    expect(extractApiError({ response: { data: { message: 'Severe allergy blocked' } } })).toBe(
      'Severe allergy blocked'
    );
    expect(extractApiError({ response: { data: { error: 'Bed unavailable' } } })).toBe('Bed unavailable');
    expect(extractApiError(new Error('Network down'))).toBe('Network down');
    expect(extractApiError(null, 'Custom fallback')).toBe('Custom fallback');
  });

  it('generates unique prefixed idempotency keys', () => {
    const k1 = newIdempotencyKey('DSP');
    const k2 = newIdempotencyKey('DSP');
    expect(k1.startsWith('DSP-')).toBe(true);
    expect(k2.startsWith('DSP-')).toBe(true);
    expect(k1).not.toBe(k2);
  });
});

describe('ErpPrimitives components', () => {
  it('renders StatusBadge tones and replaces underscores', () => {
    const { rerender } = render(<StatusBadge status="CRITICAL_HIGH" />);
    const crit = screen.getByText('CRITICAL HIGH');
    expect(crit.className).toContain('bg-red-100');

    rerender(<StatusBadge status="PAID" />);
    expect(screen.getByText('PAID').className).toContain('bg-emerald-100');

    rerender(<StatusBadge status="PENDING_PAYMENT" />);
    expect(screen.getByText('PENDING PAYMENT').className).toContain('bg-amber-100');
  });

  it('renders KpiCard, TabBar with badges, InlineBanner dismiss, and ErpModal', async () => {
    const user = userEvent.setup();
    const onTab = vi.fn();
    const onDismiss = vi.fn();
    const onClose = vi.fn();

    render(
      <div>
        <KpiCard label="Bed Occupancy" value="72%" sublabel="36 / 50 beds" icon={Activity} tone="blue" />
        <TabBar
          tabs={[
            { id: 'orders', label: 'Orders', badge: 3 },
            { id: 'catalog', label: 'Catalog' },
          ]}
          active="orders"
          onChange={onTab}
        />
        <InlineBanner tone="warning" message="Low stock warning" onDismiss={onDismiss} />
        <ErpModal open={true} title="Admit Patient" onClose={onClose}>
          <p>Modal Content</p>
        </ErpModal>
      </div>
    );

    expect(screen.getByText('Bed Occupancy')).toBeInTheDocument();
    expect(screen.getByText('72%')).toBeInTheDocument();
    expect(screen.getByText('3')).toBeInTheDocument();
    expect(screen.getByText('Low stock warning')).toBeInTheDocument();
    expect(screen.getByText('Modal Content')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Catalog' }));
    expect(onTab).toHaveBeenCalledWith('catalog');
  });

  it('renders ErpPageHeader with active branch badge and evaluates useErpPermission accurately', () => {
    const store = makeStore('Receptionist', ['patients.mpi.read']);
    render(
      <Provider store={store}>
        <ErpPageHeader title="Patient MPI" subtitle="Global MRN index" />
        <PermissionProbe perm="patients.mpi.read" />
      </Provider>
    );
    expect(screen.getByText('Main Hospital')).toBeInTheDocument();
    expect(screen.getByText('ALLOWED')).toBeInTheDocument();

    const deniedStore = makeStore('Receptionist', ['patients.mpi.read']);
    render(
      <Provider store={deniedStore}>
        <PermissionProbe perm="finance.journal.post" />
      </Provider>
    );
    expect(screen.getByText('DENIED')).toBeInTheDocument();

    const adminStore = makeStore('SuperAdmin', []);
    render(
      <Provider store={adminStore}>
        <PermissionProbe perm="finance.journal.post" />
      </Provider>
    );
    expect(screen.getAllByText('ALLOWED')).toHaveLength(2);
  });

  it('searches and selects a Global MPI patient in PatientMpiPicker', async () => {
    const user = userEvent.setup();
    const onSelect = vi.fn();
    vi.spyOn(erpV1Api, 'searchPatientsMpi').mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          items: [
            {
              id: 'p-1',
              mrn: 'HSP-2026-000001',
              firstName: 'Elena',
              lastName: 'Vance',
              gender: 'Female',
              dateOfBirth: '1991-03-14',
            },
          ],
        },
      },
    } as never);

    render(<PatientMpiPicker selected={null} onSelect={onSelect} />);
    await user.type(screen.getByPlaceholderText(/Search patient by MRN/i), 'Elena');

    await waitFor(() => {
      expect(screen.getByText('Elena Vance')).toBeInTheDocument();
    });

    await user.click(screen.getByText('Elena Vance'));
    expect(onSelect).toHaveBeenCalledWith(
      expect.objectContaining({ id: 'p-1', mrn: 'HSP-2026-000001' })
    );
  });
});

import React from 'react';
import { configureStore } from '@reduxjs/toolkit';
import { Provider } from 'react-redux';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import authReducer from '@/presentation/store/slices/authSlice';
import erpReducer from '@/presentation/store/slices/erpSlice';
import { Sidebar } from '@/presentation/components/Sidebar';

vi.mock('next/navigation', () => ({
  usePathname: () => '/erp/patients',
}));

vi.mock('@/presentation/components/ThemeProvider', () => ({
  useTheme: () => ({ theme: 'light', toggleTheme: vi.fn() }),
}));

function renderSidebar(role: string, permissions: string[] = []) {
  const store = configureStore({
    reducer: { auth: authReducer, erp: erpReducer },
    preloadedState: {
      auth: {
        user: { id: 'u1', username: 'testuser', firstName: 'Test', lastName: 'User', email: 'test@hospital.com', role, isActive: true },
        token: 'jwt-token',
        refreshToken: 'ref-token',
        isAuthenticated: true,
        isLoading: false,
        error: null,
      },
      erp: {
        branches: [],
        activeBranchId: null,
        permissions,
        isLoaded: true,
        isLoading: false,
      },
    },
  });
  return {
    store,
    ...render(
      <Provider store={store}>
        <Sidebar />
      </Provider>
    ),
  };
}

describe('Sidebar RBAC Navigation', () => {
  it('shows all 4 ERP navigation groups for SuperAdmin', () => {
    renderSidebar('SuperAdmin', ['*']);
    expect(screen.getByText('Overview & Portal')).toBeInTheDocument();
    expect(screen.getByText('Core HIMS')).toBeInTheDocument();
    expect(screen.getByText('Acute & Interop')).toBeInTheDocument();
    expect(screen.getByText('Enterprise ERP')).toBeInTheDocument();
    expect(screen.getByText('Finance GL')).toBeInTheDocument();
    expect(screen.getByText('Branch & RBAC Admin')).toBeInTheDocument();
  });

  it('restricts Pharmacist to Pharmacy FEFO without exposing Finance GL or HR', () => {
    renderSidebar('Pharmacist', ['pharmacy.formulary.read']);
    expect(screen.getByText('Pharmacy FEFO')).toBeInTheDocument();
    expect(screen.queryByText('Finance GL')).not.toBeInTheDocument();
    expect(screen.queryByText('HR & Payroll')).not.toBeInTheDocument();
  });

  it('allows collapsing a navigation group on click', async () => {
    const user = userEvent.setup();
    renderSidebar('Admin', ['*']);

    expect(screen.getByText('Patient MPI Registry')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /Core HIMS/i }));
    expect(screen.queryByText('Patient MPI Registry')).not.toBeInTheDocument();
  });
});

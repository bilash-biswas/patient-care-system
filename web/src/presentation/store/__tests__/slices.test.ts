import { configureStore } from '@reduxjs/toolkit';
import { describe, expect, it, vi } from 'vitest';
import authReducer, { logout, setCredentials, setError, setLoading } from '@/presentation/store/slices/authSlice';
import erpReducer, {
  loadErpContext,
  resetErpContext,
  setActiveBranchId,
} from '@/presentation/store/slices/erpSlice';
import { erpV1Api } from '@/core/api';
import type { User } from '@/domain/entities';

const mockUser: User = {
  id: 'user-1',
  username: 'elena',
  firstName: 'Elena',
  lastName: 'Vance',
  email: 'elena@hospital.com',
  role: 'Admin',
  isActive: true,
};

describe('Redux authSlice', () => {
  it('stores credentials and syncs localStorage on login and clears on logout', () => {
    const store = configureStore({ reducer: { auth: authReducer } });

    store.dispatch(setCredentials({ user: mockUser, token: 'tok-1', refreshToken: 'ref-1' }));
    expect(store.getState().auth.isAuthenticated).toBe(true);
    expect(store.getState().auth.user?.email).toBe('elena@hospital.com');
    expect(localStorage.getItem('token')).toBe('tok-1');
    expect(localStorage.getItem('refreshToken')).toBe('ref-1');

    store.dispatch(setLoading(true));
    expect(store.getState().auth.isLoading).toBe(true);

    store.dispatch(setError('Invalid credentials'));
    expect(store.getState().auth.error).toBe('Invalid credentials');
    expect(store.getState().auth.isLoading).toBe(false);

    store.dispatch(logout());
    expect(store.getState().auth.isAuthenticated).toBe(false);
    expect(store.getState().auth.user).toBeNull();
    expect(localStorage.getItem('token')).toBeNull();
    expect(localStorage.getItem('refreshToken')).toBeNull();
  });
});

describe('Redux erpSlice', () => {
  it('loads branches and permissions, auto-selects first branch, and persists activeBranchId', async () => {
    vi.spyOn(erpV1Api, 'getMyPermissions').mockResolvedValueOnce({
      data: { success: true, data: { permissions: ['patients.mpi.read', 'opd.queue.read'] } },
    } as never);
    vi.spyOn(erpV1Api, 'getBranches').mockResolvedValueOnce({
      data: {
        success: true,
        data: [
          { id: 'b-1', organizationId: 'org-1', code: 'MAIN', name: 'Main Campus', isActive: true },
          { id: 'b-2', organizationId: 'org-1', code: 'NORTH', name: 'North Clinic', isActive: true },
        ],
      },
    } as never);

    const store = configureStore({ reducer: { erp: erpReducer } });
    await store.dispatch(loadErpContext());

    const state = store.getState().erp;
    expect(state.isLoaded).toBe(true);
    expect(state.branches).toHaveLength(2);
    expect(state.permissions).toEqual(['patients.mpi.read', 'opd.queue.read']);
    expect(state.activeBranchId).toBe('b-1');
    expect(localStorage.getItem('activeBranchId')).toBe('b-1');

    store.dispatch(setActiveBranchId('b-2'));
    expect(store.getState().erp.activeBranchId).toBe('b-2');
    expect(localStorage.getItem('activeBranchId')).toBe('b-2');

    store.dispatch(resetErpContext());
    expect(store.getState().erp.branches).toEqual([]);
    expect(store.getState().erp.permissions).toEqual([]);
    expect(store.getState().erp.isLoaded).toBe(false);
  });

  it('gracefully handles Patient accounts without branch-list permission', async () => {
    vi.spyOn(erpV1Api, 'getMyPermissions').mockRejectedValueOnce(new Error('403'));
    vi.spyOn(erpV1Api, 'getBranches').mockRejectedValueOnce(new Error('403'));

    const store = configureStore({ reducer: { erp: erpReducer } });
    await store.dispatch(loadErpContext());

    expect(store.getState().erp.isLoaded).toBe(true);
    expect(store.getState().erp.branches).toEqual([]);
    expect(store.getState().erp.permissions).toEqual([]);
  });
});

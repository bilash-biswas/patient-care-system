import { createAsyncThunk, createSlice, PayloadAction } from '@reduxjs/toolkit';
import { erpV1Api } from '@/core/api';

export interface ErpBranch {
  id: string;
  organizationId: string;
  code: string;
  name: string;
  address?: string | null;
  phone?: string | null;
  email?: string | null;
  licenseNumber?: string | null;
  isActive: boolean;
}

interface ErpState {
  branches: ErpBranch[];
  activeBranchId: string | null;
  permissions: string[];
  isLoaded: boolean;
  isLoading: boolean;
}

const initialState: ErpState = {
  branches: [],
  activeBranchId: typeof window !== 'undefined' ? localStorage.getItem('activeBranchId') : null,
  permissions: [],
  isLoaded: false,
  isLoading: false,
};

export const loadErpContext = createAsyncThunk('erp/loadContext', async () => {
  let branches: ErpBranch[] = [];
  let permissions: string[] = [];

  try {
    const permRes = await erpV1Api.getMyPermissions();
    const rawPerms = permRes.data?.data?.permissions ?? permRes.data?.data ?? [];
    if (Array.isArray(rawPerms)) {
      permissions = rawPerms.filter((p): p is string => typeof p === 'string');
    }
  } catch {
    // Non-fatal: fallback to legacy role mapping
  }

  try {
    const branchRes = await erpV1Api.getBranches();
    const rawBranches = branchRes.data?.data ?? [];
    if (Array.isArray(rawBranches)) {
      branches = rawBranches as ErpBranch[];
    }
  } catch {
    // Non-fatal for Patient portal accounts without identity.branch.read
  }

  return { branches, permissions };
});

const erpSlice = createSlice({
  name: 'erp',
  initialState,
  reducers: {
    setActiveBranchId: (state, action: PayloadAction<string>) => {
      state.activeBranchId = action.payload;
      if (typeof window !== 'undefined') {
        localStorage.setItem('activeBranchId', action.payload);
      }
    },
    resetErpContext: (state) => {
      state.branches = [];
      state.permissions = [];
      state.isLoaded = false;
      state.isLoading = false;
    },
  },
  extraReducers: (builder) => {
    builder
      .addCase(loadErpContext.pending, (state) => {
        state.isLoading = true;
      })
      .addCase(loadErpContext.fulfilled, (state, action) => {
        state.isLoading = false;
        state.isLoaded = true;
        state.branches = action.payload.branches;
        state.permissions = action.payload.permissions;

        if (action.payload.branches.length > 0) {
          const validCurrent = action.payload.branches.some((b) => b.id === state.activeBranchId);
          if (!validCurrent) {
            state.activeBranchId = action.payload.branches[0].id;
            if (typeof window !== 'undefined') {
              localStorage.setItem('activeBranchId', state.activeBranchId);
            }
          }
        }
      })
      .addCase(loadErpContext.rejected, (state) => {
        state.isLoading = false;
        state.isLoaded = true;
      });
  },
});

export const { setActiveBranchId, resetErpContext } = erpSlice.actions;
export default erpSlice.reducer;

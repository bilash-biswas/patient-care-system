import { createAsyncThunk, createSlice, PayloadAction } from '@reduxjs/toolkit';
import api from '@/core/api';
import {
  getDesktopBridge,
  getRuntimeApiBaseUrl,
  setRuntimeApiBaseUrl,
  WorkstationConfig,
} from '@/core/desktop';

export interface WorkspaceTab {
  href: string;
  label: string;
  pinned?: boolean;
}

export interface DesktopState {
  isDesktop: boolean;
  platform: string;
  appVersion: string;
  apiBaseUrl: string;
  idleLockMinutes: number;
  minimizeToTray: boolean;
  silentPrint: boolean;
  defaultPrinter: string | null;
  isEncryptionAvailable: boolean;
  isCommandPaletteOpen: boolean;
  isServerSettingsOpen: boolean;
  isWorkstationLocked: boolean;
  isHydrated: boolean;
  // Wide Admin & Multi-Tab / Split-Pane UX
  sidebarCollapsed: boolean;
  wideMode: boolean;
  zoomPercent: number;
  serverStatus: 'unknown' | 'online' | 'offline';
  serverLatencyMs: number | null;
  openTabs: WorkspaceTab[];
  splitPaneRoute: string | null;
}

const DEFAULT_TABS: WorkspaceTab[] = [
  { href: '/', label: 'Dashboard', pinned: true },
  { href: '/erp/admin', label: 'Executive Admin', pinned: false },
];

const initialState: DesktopState = {
  isDesktop: false,
  platform: 'web',
  appVersion: '1.0.0',
  apiBaseUrl: getRuntimeApiBaseUrl(),
  idleLockMinutes: 15,
  minimizeToTray: true,
  silentPrint: false,
  defaultPrinter: null,
  isEncryptionAvailable: false,
  isCommandPaletteOpen: false,
  isServerSettingsOpen: false,
  isWorkstationLocked: false,
  isHydrated: false,
  sidebarCollapsed: false,
  wideMode: true,
  zoomPercent: 100,
  serverStatus: 'unknown',
  serverLatencyMs: null,
  openTabs: DEFAULT_TABS,
  splitPaneRoute: null,
};

export const hydrateDesktopWorkstation = createAsyncThunk('desktop/hydrate', async () => {
  const bridge = getDesktopBridge();
  const savedSidebar =
    typeof window !== 'undefined' ? localStorage.getItem('patientcare.ui.sidebarCollapsed') === 'true' : false;
  const savedWide =
    typeof window !== 'undefined' ? localStorage.getItem('patientcare.ui.wideMode') !== 'false' : true;

  if (!bridge) {
    return {
      isDesktop: false,
      platform: 'web',
      appVersion: '1.0.0',
      config: null as WorkstationConfig | null,
      isEncryptionAvailable: false,
      zoomPercent: 100,
      sidebarCollapsed: savedSidebar,
      wideMode: savedWide,
    };
  }

  const [config, isEncryptionAvailable, zoomPercent] = await Promise.all([
    bridge.config.get(),
    bridge.secrets.isEncryptionAvailable().catch(() => false),
    bridge.window.getZoom ? bridge.window.getZoom().catch(() => 100) : Promise.resolve(100),
  ]);

  if (config?.apiBaseUrl) {
    const normalized = setRuntimeApiBaseUrl(config.apiBaseUrl);
    api.defaults.baseURL = normalized;
  }

  return {
    isDesktop: true,
    platform: bridge.platform,
    appVersion: bridge.appVersion,
    config,
    isEncryptionAvailable,
    zoomPercent,
    sidebarCollapsed: savedSidebar,
    wideMode: savedWide,
  };
});

export const saveDesktopWorkstationConfig = createAsyncThunk(
  'desktop/saveConfig',
  async (patch: Partial<WorkstationConfig>) => {
    const bridge = getDesktopBridge();
    if (bridge) {
      const updated = await bridge.config.update(patch);
      const normalized = setRuntimeApiBaseUrl(updated.apiBaseUrl);
      api.defaults.baseURL = normalized;
      return updated;
    }

    const nextApiUrl = patch.apiBaseUrl ? setRuntimeApiBaseUrl(patch.apiBaseUrl) : getRuntimeApiBaseUrl();
    api.defaults.baseURL = nextApiUrl;
    return {
      apiBaseUrl: nextApiUrl,
      idleLockMinutes: patch.idleLockMinutes ?? 15,
      minimizeToTray: patch.minimizeToTray ?? true,
      silentPrint: patch.silentPrint ?? false,
      defaultPrinter: patch.defaultPrinter ?? null,
    } satisfies WorkstationConfig;
  }
);

export const updateDesktopZoom = createAsyncThunk('desktop/setZoom', async (percent: number) => {
  const clamped = Math.max(80, Math.min(130, Math.round(percent)));
  const bridge = getDesktopBridge();
  if (bridge?.window?.setZoom) {
    return bridge.window.setZoom(clamped);
  }
  return clamped;
});

const desktopSlice = createSlice({
  name: 'desktop',
  initialState,
  reducers: {
    setCommandPaletteOpen: (state, action: PayloadAction<boolean>) => {
      state.isCommandPaletteOpen = action.payload;
    },
    setServerSettingsOpen: (state, action: PayloadAction<boolean>) => {
      state.isServerSettingsOpen = action.payload;
    },
    setWorkstationLocked: (state, action: PayloadAction<boolean>) => {
      state.isWorkstationLocked = action.payload;
      if (action.payload) {
        state.isCommandPaletteOpen = false;
      }
    },
    toggleSidebarCollapsed: (state) => {
      state.sidebarCollapsed = !state.sidebarCollapsed;
      if (typeof window !== 'undefined') {
        localStorage.setItem('patientcare.ui.sidebarCollapsed', String(state.sidebarCollapsed));
      }
    },
    setWideMode: (state, action: PayloadAction<boolean>) => {
      state.wideMode = action.payload;
      if (typeof window !== 'undefined') {
        localStorage.setItem('patientcare.ui.wideMode', String(action.payload));
      }
    },
    setServerHeartbeat: (
      state,
      action: PayloadAction<{ status: 'unknown' | 'online' | 'offline'; latencyMs: number | null }>
    ) => {
      state.serverStatus = action.payload.status;
      state.serverLatencyMs = action.payload.latencyMs;
    },
    openWorkspaceTab: (state, action: PayloadAction<{ href: string; label: string }>) => {
      const { href, label } = action.payload;
      if (!href || href.startsWith('/login') || href.startsWith('/register')) return;
      const existing = state.openTabs.find((t) => t.href === href);
      if (existing) {
        existing.label = label;
        return;
      }
      if (state.openTabs.length >= 10) {
        const removableIdx = state.openTabs.findIndex((t) => !t.pinned);
        if (removableIdx >= 0) state.openTabs.splice(removableIdx, 1);
      }
      state.openTabs.push({ href, label, pinned: href === '/' });
    },
    closeWorkspaceTab: (state, action: PayloadAction<string>) => {
      const target = state.openTabs.find((t) => t.href === action.payload);
      if (!target || target.pinned) return;
      state.openTabs = state.openTabs.filter((t) => t.href !== action.payload);
    },
    togglePinWorkspaceTab: (state, action: PayloadAction<string>) => {
      const target = state.openTabs.find((t) => t.href === action.payload);
      if (target) target.pinned = !target.pinned;
    },
    setSplitPaneRoute: (state, action: PayloadAction<string | null>) => {
      state.splitPaneRoute = action.payload;
    },
  },
  extraReducers: (builder) => {
    builder
      .addCase(hydrateDesktopWorkstation.fulfilled, (state, action) => {
        state.isDesktop = action.payload.isDesktop;
        state.platform = action.payload.platform;
        state.appVersion = action.payload.appVersion;
        state.isEncryptionAvailable = action.payload.isEncryptionAvailable;
        state.zoomPercent = action.payload.zoomPercent;
        state.sidebarCollapsed = action.payload.sidebarCollapsed;
        state.wideMode = action.payload.wideMode;
        if (action.payload.config) {
          state.apiBaseUrl = action.payload.config.apiBaseUrl;
          state.idleLockMinutes = action.payload.config.idleLockMinutes;
          state.minimizeToTray = action.payload.config.minimizeToTray;
          state.silentPrint = action.payload.config.silentPrint;
          state.defaultPrinter = action.payload.config.defaultPrinter;
        }
        state.isHydrated = true;
      })
      .addCase(saveDesktopWorkstationConfig.fulfilled, (state, action) => {
        state.apiBaseUrl = action.payload.apiBaseUrl;
        state.idleLockMinutes = action.payload.idleLockMinutes;
        state.minimizeToTray = action.payload.minimizeToTray;
        state.silentPrint = action.payload.silentPrint;
        state.defaultPrinter = action.payload.defaultPrinter;
      })
      .addCase(updateDesktopZoom.fulfilled, (state, action) => {
        state.zoomPercent = action.payload;
      });
  },
});

export const {
  setCommandPaletteOpen,
  setServerSettingsOpen,
  setWorkstationLocked,
  toggleSidebarCollapsed,
  setWideMode,
  setServerHeartbeat,
  openWorkspaceTab,
  closeWorkspaceTab,
  togglePinWorkspaceTab,
  setSplitPaneRoute,
} = desktopSlice.actions;
export default desktopSlice.reducer;

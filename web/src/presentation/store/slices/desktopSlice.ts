import { createAsyncThunk, createSlice, PayloadAction } from '@reduxjs/toolkit';
import api from '@/core/api';
import {
  getDesktopBridge,
  getRuntimeApiBaseUrl,
  setRuntimeApiBaseUrl,
  WorkstationConfig,
} from '@/core/desktop';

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
}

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
};

export const hydrateDesktopWorkstation = createAsyncThunk('desktop/hydrate', async () => {
  const bridge = getDesktopBridge();
  if (!bridge) {
    return {
      isDesktop: false,
      platform: 'web',
      appVersion: '1.0.0',
      config: null as WorkstationConfig | null,
      isEncryptionAvailable: false,
    };
  }

  const [config, isEncryptionAvailable] = await Promise.all([
    bridge.config.get(),
    bridge.secrets.isEncryptionAvailable().catch(() => false),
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
  },
  extraReducers: (builder) => {
    builder
      .addCase(hydrateDesktopWorkstation.fulfilled, (state, action) => {
        state.isDesktop = action.payload.isDesktop;
        state.platform = action.payload.platform;
        state.appVersion = action.payload.appVersion;
        state.isEncryptionAvailable = action.payload.isEncryptionAvailable;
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
      });
  },
});

export const { setCommandPaletteOpen, setServerSettingsOpen, setWorkstationLocked } = desktopSlice.actions;
export default desktopSlice.reducer;

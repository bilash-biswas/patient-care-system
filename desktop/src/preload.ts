import { contextBridge, ipcRenderer } from 'electron';
import type { WorkstationConfig } from './config-store';

export type DesktopShortcutEvent =
  | 'open-command-palette'
  | 'open-server-settings'
  | 'lock-workstation'
  | 'toggle-split-view'
  | 'toggle-sidebar';

export interface ServerProbeResult {
  reachable: boolean;
  statusCode?: number;
  latencyMs: number;
  healthUrl: string;
  error?: string;
}

export interface DesktopPrinterInfo {
  name: string;
  displayName: string;
  isDefault: boolean;
}

export interface WorkstationSystemInfo {
  hostname: string;
  platform: NodeJS.Platform;
  osRelease: string;
  arch: string;
  cpuModel: string;
  cpuCores: number;
  totalMemoryGb: number;
  freeMemoryGb: number;
  uptimeMinutes: number;
  electronVersion: string;
  chromeVersion: string;
  nodeVersion: string;
  openPopoutCount: number;
  rendererOrigin: string;
}

export interface PopoutWindowInfo {
  id: string;
  title: string;
  route: string;
}

export interface PatientCareDesktopApi {
  isDesktop: true;
  platform: NodeJS.Platform;
  appVersion: string;
  window: {
    minimize: () => Promise<void>;
    maximizeToggle: () => Promise<boolean>;
    close: () => Promise<void>;
    isMaximized: () => Promise<boolean>;
    onMaximizedChange: (cb: (maximized: boolean) => void) => () => void;
    getZoom: () => Promise<number>;
    setZoom: (percent: number) => Promise<number>;
    openModuleWindow: (route: string, title?: string) => Promise<PopoutWindowInfo>;
    listPopouts: () => Promise<PopoutWindowInfo[]>;
    closeAllPopouts: () => Promise<number>;
  };
  config: {
    get: () => Promise<WorkstationConfig>;
    update: (patch: Partial<WorkstationConfig>) => Promise<WorkstationConfig>;
    probeServer: (apiBaseUrl: string) => Promise<ServerProbeResult>;
  };
  secrets: {
    isEncryptionAvailable: () => Promise<boolean>;
    set: (key: string, value: string) => Promise<boolean>;
    get: (key: string) => Promise<string | null>;
    delete: (key: string) => Promise<boolean>;
  };
  printing: {
    getPrinters: () => Promise<DesktopPrinterInfo[]>;
    printCurrentPage: (opts?: { silent?: boolean; deviceName?: string }) => Promise<boolean>;
    savePdf: (fileName: string, base64Data: string) => Promise<{ saved: boolean; filePath?: string }>;
  };
  files: {
    saveTextFile: (options: {
      defaultName: string;
      content: string;
      extension: 'csv' | 'json' | 'txt';
    }) => Promise<{ saved: boolean; filePath?: string }>;
  };
  system: {
    getInfo: () => Promise<WorkstationSystemInfo>;
  };
  notifications: {
    show: (title: string, body: string) => Promise<boolean>;
  };
  events: {
    onShortcut: (cb: (event: DesktopShortcutEvent) => void) => () => void;
  };
}

const desktopApi: PatientCareDesktopApi = {
  isDesktop: true,
  platform: process.platform,
  appVersion: process.env.npm_package_version || '1.0.0',
  window: {
    minimize: () => ipcRenderer.invoke('desktop:window:minimize'),
    maximizeToggle: () => ipcRenderer.invoke('desktop:window:maximizeToggle'),
    close: () => ipcRenderer.invoke('desktop:window:close'),
    isMaximized: () => ipcRenderer.invoke('desktop:window:isMaximized'),
    onMaximizedChange: (cb) => {
      const listener = (_e: Electron.IpcRendererEvent, maximized: boolean) => cb(maximized);
      ipcRenderer.on('desktop:window:maximized-changed', listener);
      return () => ipcRenderer.removeListener('desktop:window:maximized-changed', listener);
    },
    getZoom: () => ipcRenderer.invoke('desktop:window:getZoom'),
    setZoom: (percent) => ipcRenderer.invoke('desktop:window:setZoom', percent),
    openModuleWindow: (route, title) => ipcRenderer.invoke('desktop:window:openModuleWindow', route, title),
    listPopouts: () => ipcRenderer.invoke('desktop:window:listPopouts'),
    closeAllPopouts: () => ipcRenderer.invoke('desktop:window:closeAllPopouts'),
  },
  config: {
    get: () => ipcRenderer.invoke('desktop:config:get'),
    update: (patch) => ipcRenderer.invoke('desktop:config:update', patch),
    probeServer: (apiBaseUrl) => ipcRenderer.invoke('desktop:config:probeServer', apiBaseUrl),
  },
  secrets: {
    isEncryptionAvailable: () => ipcRenderer.invoke('desktop:secrets:isEncryptionAvailable'),
    set: (key, value) => ipcRenderer.invoke('desktop:secrets:set', key, value),
    get: (key) => ipcRenderer.invoke('desktop:secrets:get', key),
    delete: (key) => ipcRenderer.invoke('desktop:secrets:delete', key),
  },
  printing: {
    getPrinters: () => ipcRenderer.invoke('desktop:printing:getPrinters'),
    printCurrentPage: (opts) => ipcRenderer.invoke('desktop:printing:printCurrentPage', opts),
    savePdf: (fileName, base64Data) => ipcRenderer.invoke('desktop:printing:savePdf', fileName, base64Data),
  },
  files: {
    saveTextFile: (options) => ipcRenderer.invoke('desktop:files:saveTextFile', options),
  },
  system: {
    getInfo: () => ipcRenderer.invoke('desktop:system:getInfo'),
  },
  notifications: {
    show: (title, body) => ipcRenderer.invoke('desktop:notifications:show', title, body),
  },
  events: {
    onShortcut: (cb) => {
      const listener = (_e: Electron.IpcRendererEvent, evt: DesktopShortcutEvent) => cb(evt);
      ipcRenderer.on('desktop:shortcut', listener);
      return () => ipcRenderer.removeListener('desktop:shortcut', listener);
    },
  },
};

contextBridge.exposeInMainWorld('patientCareDesktop', desktopApi);

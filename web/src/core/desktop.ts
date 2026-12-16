export interface WorkstationConfig {
  apiBaseUrl: string;
  idleLockMinutes: number;
  minimizeToTray: boolean;
  silentPrint: boolean;
  defaultPrinter: string | null;
}

export type DesktopShortcutEvent =
  | 'open-command-palette'
  | 'open-server-settings'
  | 'lock-workstation';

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

export interface PatientCareDesktopApi {
  isDesktop: true;
  platform: string;
  appVersion: string;
  window: {
    minimize: () => Promise<void>;
    maximizeToggle: () => Promise<boolean>;
    close: () => Promise<void>;
    isMaximized: () => Promise<boolean>;
    onMaximizedChange: (cb: (maximized: boolean) => void) => () => void;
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
  notifications: {
    show: (title: string, body: string) => Promise<boolean>;
  };
  events: {
    onShortcut: (cb: (event: DesktopShortcutEvent) => void) => () => void;
  };
}

declare global {
  interface Window {
    patientCareDesktop?: PatientCareDesktopApi;
  }
}

export const DESKTOP_API_URL_STORAGE_KEY = 'patientcare.desktop.apiBaseUrl';
const DEFAULT_API_BASE = process.env.NEXT_PUBLIC_API_URL || 'http://localhost:5278/api';

export function getDesktopBridge(): PatientCareDesktopApi | null {
  if (typeof window === 'undefined') return null;
  return window.patientCareDesktop?.isDesktop ? window.patientCareDesktop : null;
}

export function isDesktopApp(): boolean {
  return getDesktopBridge() !== null;
}

export function getRuntimeApiBaseUrl(): string {
  if (typeof window !== 'undefined') {
    const saved = localStorage.getItem(DESKTOP_API_URL_STORAGE_KEY);
    if (saved && saved.trim()) {
      return saved.trim();
    }
  }
  return DEFAULT_API_BASE;
}

export function setRuntimeApiBaseUrl(url: string): string {
  const clean = url.trim().replace(/\/+$/, '');
  const normalized = clean.endsWith('/api') ? clean : `${clean}/api`;
  if (typeof window !== 'undefined') {
    localStorage.setItem(DESKTOP_API_URL_STORAGE_KEY, normalized);
  }
  return normalized;
}

export function getRuntimeApiOrigin(): string {
  return getRuntimeApiBaseUrl().replace(/\/api\/?$/i, '');
}

export async function blobToBase64(blob: Blob): Promise<string> {
  const arrayBuffer = await blob.arrayBuffer();
  const bytes = new Uint8Array(arrayBuffer);
  let binary = '';
  for (let i = 0; i < bytes.byteLength; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary);
}

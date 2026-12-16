import fs from 'node:fs';
import os from 'node:os';
import { BrowserWindow, Notification, dialog, ipcMain } from 'electron';
import { DesktopConfigStore, WorkstationConfig, deriveHealthUrl } from './config-store';
import type {
  DesktopPrinterInfo,
  PopoutWindowInfo,
  ServerProbeResult,
  WorkstationSystemInfo,
} from './preload';

export interface PopoutController {
  openModuleWindow: (route: string, title?: string) => Promise<PopoutWindowInfo>;
  listPopouts: () => PopoutWindowInfo[];
  closeAllPopouts: () => number;
  getRendererOrigin: () => string;
}

export function clampZoomPercent(percent: number): number {
  if (!Number.isFinite(percent)) return 100;
  return Math.max(80, Math.min(130, Math.round(percent)));
}

export function collectWorkstationSystemInfo(
  openPopoutCount: number,
  rendererOrigin: string
): WorkstationSystemInfo {
  const cpus = os.cpus();
  const gb = 1024 * 1024 * 1024;
  return {
    hostname: os.hostname(),
    platform: process.platform,
    osRelease: os.release(),
    arch: process.arch,
    cpuModel: cpus[0]?.model?.trim() || 'Unknown CPU',
    cpuCores: cpus.length || 1,
    totalMemoryGb: Number((os.totalmem() / gb).toFixed(1)),
    freeMemoryGb: Number((os.freemem() / gb).toFixed(1)),
    uptimeMinutes: Math.round(os.uptime() / 60),
    electronVersion: process.versions.electron || 'n/a',
    chromeVersion: process.versions.chrome || 'n/a',
    nodeVersion: process.versions.node || 'n/a',
    openPopoutCount,
    rendererOrigin,
  };
}

export function registerDesktopIpcHandlers(
  getMainWindow: () => BrowserWindow | null,
  configStore: DesktopConfigStore,
  popouts: PopoutController
): void {
  // Window controls
  ipcMain.handle('desktop:window:minimize', () => {
    getMainWindow()?.minimize();
  });

  ipcMain.handle('desktop:window:maximizeToggle', () => {
    const win = getMainWindow();
    if (!win) return false;
    if (win.isMaximized()) {
      win.unmaximize();
      return false;
    }
    win.maximize();
    return true;
  });

  ipcMain.handle('desktop:window:close', () => {
    getMainWindow()?.close();
  });

  ipcMain.handle('desktop:window:isMaximized', () => {
    return getMainWindow()?.isMaximized() ?? false;
  });

  // Zoom controls (80% - 130%)
  ipcMain.handle('desktop:window:getZoom', () => {
    const win = getMainWindow();
    if (!win) return 100;
    return clampZoomPercent(win.webContents.getZoomFactor() * 100);
  });

  ipcMain.handle('desktop:window:setZoom', (_evt, percent: number) => {
    const clamped = clampZoomPercent(percent);
    const win = getMainWindow();
    if (win) {
      win.webContents.setZoomFactor(clamped / 100);
    }
    return clamped;
  });

  // Multi-monitor pop-out windows
  ipcMain.handle('desktop:window:openModuleWindow', (_evt, route: string, title?: string) => {
    return popouts.openModuleWindow(route, title);
  });

  ipcMain.handle('desktop:window:listPopouts', () => {
    return popouts.listPopouts();
  });

  ipcMain.handle('desktop:window:closeAllPopouts', () => {
    return popouts.closeAllPopouts();
  });

  // Workstation config & server health probe
  ipcMain.handle('desktop:config:get', () => {
    return configStore.getConfig();
  });

  ipcMain.handle('desktop:config:update', (_evt, patch: Partial<WorkstationConfig>) => {
    return configStore.updateConfig(patch);
  });

  ipcMain.handle('desktop:config:probeServer', async (_evt, apiBaseUrl: string): Promise<ServerProbeResult> => {
    const started = Date.now();
    let healthUrl: string;
    try {
      healthUrl = deriveHealthUrl(apiBaseUrl);
    } catch (err) {
      return {
        reachable: false,
        latencyMs: 0,
        healthUrl: apiBaseUrl,
        error: err instanceof Error ? err.message : 'Invalid URL',
      };
    }

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 5000);
    try {
      const res = await fetch(healthUrl, { signal: controller.signal });
      return {
        reachable: res.ok,
        statusCode: res.status,
        latencyMs: Date.now() - started,
        healthUrl,
        error: res.ok ? undefined : `Server returned HTTP ${res.status}`,
      };
    } catch (err) {
      return {
        reachable: false,
        latencyMs: Date.now() - started,
        healthUrl,
        error: err instanceof Error ? err.message : 'Connection failed',
      };
    } finally {
      clearTimeout(timeout);
    }
  });

  // OS-encrypted safeStorage secrets
  ipcMain.handle('desktop:secrets:isEncryptionAvailable', () => {
    return configStore.isEncryptionAvailable();
  });

  ipcMain.handle('desktop:secrets:set', (_evt, key: string, value: string) => {
    return configStore.setSecret(key, value);
  });

  ipcMain.handle('desktop:secrets:get', (_evt, key: string) => {
    return configStore.getSecret(key);
  });

  ipcMain.handle('desktop:secrets:delete', (_evt, key: string) => {
    return configStore.deleteSecret(key);
  });

  // Direct clinical / receipt printing & native PDF save
  ipcMain.handle('desktop:printing:getPrinters', async (): Promise<DesktopPrinterInfo[]> => {
    const win = getMainWindow();
    if (!win) return [];
    const printers = await win.webContents.getPrintersAsync();
    return printers.map((p) => ({
      name: p.name,
      displayName: p.displayName || p.name,
      isDefault: Boolean(p.isDefault),
    }));
  });

  ipcMain.handle(
    'desktop:printing:printCurrentPage',
    async (_evt, opts?: { silent?: boolean; deviceName?: string }): Promise<boolean> => {
      const win = getMainWindow();
      if (!win) return false;
      const cfg = configStore.getConfig();
      return new Promise((resolve) => {
        win.webContents.print(
          {
            silent: opts?.silent ?? cfg.silentPrint,
            printBackground: true,
            deviceName: opts?.deviceName || cfg.defaultPrinter || undefined,
          },
          (success) => resolve(success)
        );
      });
    }
  );

  ipcMain.handle(
    'desktop:printing:savePdf',
    async (_evt, fileName: string, base64Data: string): Promise<{ saved: boolean; filePath?: string }> => {
      const win = getMainWindow();
      const result = await dialog.showSaveDialog(win ?? undefined!, {
        title: 'Save Hospital ERP Document',
        defaultPath: fileName.endsWith('.pdf') ? fileName : `${fileName}.pdf`,
        filters: [{ name: 'PDF Document', extensions: ['pdf'] }],
      });

      if (result.canceled || !result.filePath) {
        return { saved: false };
      }

      fs.writeFileSync(result.filePath, Buffer.from(base64Data, 'base64'));
      return { saved: true, filePath: result.filePath };
    }
  );

  // Native CSV / JSON / TXT export for audit logs, RBAC matrix, and reports
  ipcMain.handle(
    'desktop:files:saveTextFile',
    async (
      _evt,
      options: { defaultName: string; content: string; extension: 'csv' | 'json' | 'txt' }
    ): Promise<{ saved: boolean; filePath?: string }> => {
      const win = getMainWindow();
      const ext = options.extension || 'txt';
      const defaultPath = options.defaultName.endsWith(`.${ext}`)
        ? options.defaultName
        : `${options.defaultName}.${ext}`;

      const result = await dialog.showSaveDialog(win ?? undefined!, {
        title: 'Export Hospital ERP Data',
        defaultPath,
        filters: [{ name: ext.toUpperCase(), extensions: [ext] }],
      });

      if (result.canceled || !result.filePath) {
        return { saved: false };
      }

      fs.writeFileSync(result.filePath, options.content, 'utf-8');
      return { saved: true, filePath: result.filePath };
    }
  );

  // Workstation hardware & runtime telemetry
  ipcMain.handle('desktop:system:getInfo', (): WorkstationSystemInfo => {
    return collectWorkstationSystemInfo(popouts.listPopouts().length, popouts.getRendererOrigin());
  });

  // Native OS notifications
  ipcMain.handle('desktop:notifications:show', (_evt, title: string, body: string): boolean => {
    if (!Notification.isSupported()) return false;
    const notif = new Notification({ title, body });
    notif.on('click', () => {
      const win = getMainWindow();
      if (win) {
        if (win.isMinimized()) win.restore();
        win.show();
        win.focus();
      }
    });
    notif.show();
    return true;
  });
}

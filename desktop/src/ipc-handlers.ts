import fs from 'node:fs';
import { BrowserWindow, Notification, dialog, ipcMain } from 'electron';
import { DesktopConfigStore, WorkstationConfig, deriveHealthUrl } from './config-store';
import type { DesktopPrinterInfo, ServerProbeResult } from './preload';

export function registerDesktopIpcHandlers(
  getMainWindow: () => BrowserWindow | null,
  configStore: DesktopConfigStore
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

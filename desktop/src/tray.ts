import fs from 'node:fs';
import path from 'node:path';
import { BrowserWindow, Menu, Tray, app, nativeImage } from 'electron';
import type { DesktopShortcutEvent } from './preload';

export function createHospitalTray(options: {
  desktopRoot: string;
  resourcesPath: string;
  isPackaged: boolean;
  getMainWindow: () => BrowserWindow | null;
  onQuitRequested: () => void;
}): Tray {
  const iconPath = options.isPackaged
    ? path.join(options.resourcesPath, 'icon.png')
    : path.join(options.desktopRoot, 'assets', 'icon.png');

  const icon = fs.existsSync(iconPath)
    ? nativeImage.createFromPath(iconPath).resize({ width: 18, height: 18 })
    : nativeImage.createEmpty();

  const tray = new Tray(icon);
  tray.setToolTip('PatientCare Hospital ERP Workstation');

  const showWindow = () => {
    const win = options.getMainWindow();
    if (!win) return;
    if (win.isMinimized()) win.restore();
    win.show();
    win.focus();
  };

  const emitShortcut = (shortcut: DesktopShortcutEvent) => {
    showWindow();
    options.getMainWindow()?.webContents.send('desktop:shortcut', shortcut);
  };

  const contextMenu = Menu.buildFromTemplate([
    { label: 'Open PatientCare ERP', click: showWindow },
    { type: 'separator' },
    { label: 'Quick Command Palette (Ctrl+K)', click: () => emitShortcut('open-command-palette') },
    { label: 'Hospital Server Settings...', click: () => emitShortcut('open-server-settings') },
    { label: 'Lock Workstation Now', click: () => emitShortcut('lock-workstation') },
    { type: 'separator' },
    {
      label: `Quit ${app.getName()}`,
      click: () => {
        options.onQuitRequested();
        app.quit();
      },
    },
  ]);

  tray.setContextMenu(contextMenu);
  tray.on('double-click', showWindow);
  return tray;
}

import fs from 'node:fs';
import path from 'node:path';
import { BrowserWindow, Tray, app, nativeImage, safeStorage, shell } from 'electron';
import { DesktopConfigStore } from './config-store';
import { PopoutController, registerDesktopIpcHandlers } from './ipc-handlers';
import { NextStandaloneServer } from './next-server';
import type { PopoutWindowInfo } from './preload';
import { createHospitalTray } from './tray';

const isDev = process.argv.includes('--dev') || process.env.NODE_ENV === 'development';
const devServerUrl = process.env.DESKTOP_DEV_URL || 'http://localhost:3000';
const desktopRoot = path.resolve(__dirname, '..');

let mainWindow: BrowserWindow | null = null;
let tray: Tray | null = null;
let isQuitting = false;
let activeRendererOrigin = devServerUrl;
const nextServer = new NextStandaloneServer();
const popoutWindows = new Map<string, { win: BrowserWindow; info: PopoutWindowInfo }>();

const gotSingleInstanceLock = app.requestSingleInstanceLock();
if (!gotSingleInstanceLock) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (mainWindow) {
      if (mainWindow.isMinimized()) mainWindow.restore();
      mainWindow.show();
      mainWindow.focus();
    }
  });
}

function getIconImage(): Electron.NativeImage | undefined {
  const iconPath = app.isPackaged
    ? path.join(process.resourcesPath, 'icon.png')
    : path.join(desktopRoot, 'assets', 'icon.png');
  return fs.existsSync(iconPath) ? nativeImage.createFromPath(iconPath) : undefined;
}

const popoutController: PopoutController = {
  async openModuleWindow(route: string, title?: string): Promise<PopoutWindowInfo> {
    const cleanRoute = route.startsWith('/') ? route : `/${route}`;
    const id = `popout-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`;
    const windowTitle = title ? `${title} — PatientCare ERP` : `PatientCare Hospital ERP (${cleanRoute})`;
    const targetUrl = `${activeRendererOrigin.replace(/\/+$/, '')}${cleanRoute}`;

    const child = new BrowserWindow({
      width: 1280,
      height: 820,
      minWidth: 900,
      minHeight: 600,
      title: windowTitle,
      backgroundColor: '#020617',
      icon: getIconImage(),
      webPreferences: {
        preload: path.join(__dirname, 'preload.js'),
        contextIsolation: true,
        nodeIntegration: false,
        sandbox: true,
        spellcheck: true,
      },
    });

    const info: PopoutWindowInfo = { id, title: windowTitle, route: cleanRoute };
    popoutWindows.set(id, { win: child, info });

    child.on('closed', () => {
      popoutWindows.delete(id);
    });

    child.webContents.setWindowOpenHandler(({ url }) => {
      if (url.startsWith('http://') || url.startsWith('https://')) {
        void shell.openExternal(url);
      }
      return { action: 'deny' };
    });

    await child.loadURL(targetUrl);
    return info;
  },

  listPopouts(): PopoutWindowInfo[] {
    return Array.from(popoutWindows.values()).map((entry) => entry.info);
  },

  closeAllPopouts(): number {
    let closed = 0;
    for (const entry of Array.from(popoutWindows.values())) {
      if (!entry.win.isDestroyed()) {
        entry.win.close();
        closed++;
      }
    }
    popoutWindows.clear();
    return closed;
  },

  getRendererOrigin(): string {
    return activeRendererOrigin;
  },
};

async function createMainWindow(configStore: DesktopConfigStore, startUrl: string): Promise<BrowserWindow> {
  const win = new BrowserWindow({
    width: 1520,
    height: 940,
    minWidth: 1080,
    minHeight: 700,
    frame: false,
    titleBarStyle: process.platform === 'darwin' ? 'hiddenInset' : 'hidden',
    backgroundColor: '#020617',
    show: false,
    icon: getIconImage(),
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      spellcheck: true,
    },
  });

  win.once('ready-to-show', () => {
    win.show();
  });

  win.on('maximize', () => {
    win.webContents.send('desktop:window:maximized-changed', true);
  });

  win.on('unmaximize', () => {
    win.webContents.send('desktop:window:maximized-changed', false);
  });

  win.on('close', (event) => {
    const cfg = configStore.getConfig();
    if (!isQuitting && cfg.minimizeToTray) {
      event.preventDefault();
      win.hide();
    }
  });

  win.on('closed', () => {
    mainWindow = null;
  });

  win.webContents.setWindowOpenHandler(({ url }) => {
    if (url.startsWith('http://') || url.startsWith('https://')) {
      void shell.openExternal(url);
    }
    return { action: 'deny' };
  });

  await win.loadURL(startUrl);
  return win;
}

app.whenReady().then(async () => {
  const configStore = new DesktopConfigStore(app.getPath('userData'), safeStorage);
  registerDesktopIpcHandlers(() => mainWindow, configStore, popoutController);

  let targetUrl = devServerUrl;
  if (!isDev) {
    const cfg = configStore.getConfig();
    targetUrl = await nextServer.start({
      isPackaged: app.isPackaged,
      resourcesPath: process.resourcesPath,
      desktopRoot,
      apiBaseUrl: cfg.apiBaseUrl,
    });
  }
  activeRendererOrigin = targetUrl;

  mainWindow = await createMainWindow(configStore, targetUrl);
  tray = createHospitalTray({
    desktopRoot,
    resourcesPath: process.resourcesPath,
    isPackaged: app.isPackaged,
    getMainWindow: () => mainWindow,
    onQuitRequested: () => {
      isQuitting = true;
    },
  });

  app.on('activate', () => {
    if (mainWindow) {
      mainWindow.show();
      mainWindow.focus();
    }
  });
});

app.on('before-quit', () => {
  isQuitting = true;
  popoutController.closeAllPopouts();
  nextServer.stop();
  tray?.destroy();
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin' && isQuitting) {
    app.quit();
  }
});

import fs from 'node:fs';
import path from 'node:path';

export interface WorkstationConfig {
  apiBaseUrl: string;
  idleLockMinutes: number;
  minimizeToTray: boolean;
  silentPrint: boolean;
  defaultPrinter: string | null;
}

export interface SecretCipher {
  isEncryptionAvailable(): boolean;
  encryptString(plainText: string): Buffer;
  decryptString(encrypted: Buffer): string;
}

export const DEFAULT_WORKSTATION_CONFIG: WorkstationConfig = {
  apiBaseUrl: 'http://localhost:5278/api',
  idleLockMinutes: 15,
  minimizeToTray: true,
  silentPrint: false,
  defaultPrinter: null,
};

export function normalizeApiBaseUrl(rawUrl: string): string {
  const trimmed = rawUrl.trim();
  if (!trimmed) {
    throw new Error('Server API URL cannot be empty.');
  }
  let parsed: URL;
  try {
    parsed = new URL(trimmed);
  } catch {
    throw new Error('Server API URL must be a valid http:// or https:// URL.');
  }
  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    throw new Error('Server API URL must use http:// or https:// protocol.');
  }
  const cleanPath = parsed.pathname.replace(/\/+$/, '');
  const normalizedPath = cleanPath.endsWith('/api') ? cleanPath : `${cleanPath}/api`;
  return `${parsed.origin}${normalizedPath}`;
}

export function deriveHealthUrl(apiBaseUrl: string): string {
  const normalized = normalizeApiBaseUrl(apiBaseUrl);
  const origin = normalized.replace(/\/api$/i, '');
  return `${origin}/health`;
}

export class DesktopConfigStore {
  private readonly configPath: string;
  private readonly secretsPath: string;
  private readonly cipher?: SecretCipher;

  constructor(userDataDir: string, cipher?: SecretCipher) {
    fs.mkdirSync(userDataDir, { recursive: true });
    this.configPath = path.join(userDataDir, 'workstation-config.json');
    this.secretsPath = path.join(userDataDir, 'workstation-secrets.json');
    this.cipher = cipher;
  }

  getConfig(): WorkstationConfig {
    if (!fs.existsSync(this.configPath)) {
      return { ...DEFAULT_WORKSTATION_CONFIG };
    }
    try {
      const parsed = JSON.parse(fs.readFileSync(this.configPath, 'utf-8')) as Partial<WorkstationConfig>;
      return {
        apiBaseUrl:
          typeof parsed.apiBaseUrl === 'string' && parsed.apiBaseUrl.trim()
            ? normalizeApiBaseUrl(parsed.apiBaseUrl)
            : DEFAULT_WORKSTATION_CONFIG.apiBaseUrl,
        idleLockMinutes:
          typeof parsed.idleLockMinutes === 'number' && Number.isFinite(parsed.idleLockMinutes)
            ? Math.max(0, Math.min(120, Math.round(parsed.idleLockMinutes)))
            : DEFAULT_WORKSTATION_CONFIG.idleLockMinutes,
        minimizeToTray:
          typeof parsed.minimizeToTray === 'boolean'
            ? parsed.minimizeToTray
            : DEFAULT_WORKSTATION_CONFIG.minimizeToTray,
        silentPrint:
          typeof parsed.silentPrint === 'boolean'
            ? parsed.silentPrint
            : DEFAULT_WORKSTATION_CONFIG.silentPrint,
        defaultPrinter:
          typeof parsed.defaultPrinter === 'string' && parsed.defaultPrinter.trim()
            ? parsed.defaultPrinter.trim()
            : null,
      };
    } catch {
      return { ...DEFAULT_WORKSTATION_CONFIG };
    }
  }

  updateConfig(patch: Partial<WorkstationConfig>): WorkstationConfig {
    const current = this.getConfig();
    const next: WorkstationConfig = {
      apiBaseUrl:
        patch.apiBaseUrl !== undefined ? normalizeApiBaseUrl(patch.apiBaseUrl) : current.apiBaseUrl,
      idleLockMinutes:
        patch.idleLockMinutes !== undefined
          ? Math.max(0, Math.min(120, Math.round(patch.idleLockMinutes)))
          : current.idleLockMinutes,
      minimizeToTray:
        patch.minimizeToTray !== undefined ? Boolean(patch.minimizeToTray) : current.minimizeToTray,
      silentPrint:
        patch.silentPrint !== undefined ? Boolean(patch.silentPrint) : current.silentPrint,
      defaultPrinter:
        patch.defaultPrinter !== undefined
          ? patch.defaultPrinter && patch.defaultPrinter.trim()
            ? patch.defaultPrinter.trim()
            : null
          : current.defaultPrinter,
    };
    fs.writeFileSync(this.configPath, JSON.stringify(next, null, 2), 'utf-8');
    return next;
  }

  isEncryptionAvailable(): boolean {
    return Boolean(this.cipher?.isEncryptionAvailable());
  }

  setSecret(key: string, value: string): boolean {
    if (!key.trim()) return false;
    const store = this.readSecretMap();
    if (this.cipher?.isEncryptionAvailable()) {
      store[key] = `enc:${this.cipher.encryptString(value).toString('base64')}`;
    } else {
      store[key] = `b64:${Buffer.from(value, 'utf-8').toString('base64')}`;
    }
    fs.writeFileSync(this.secretsPath, JSON.stringify(store, null, 2), { encoding: 'utf-8', mode: 0o600 });
    return true;
  }

  getSecret(key: string): string | null {
    const store = this.readSecretMap();
    const raw = store[key];
    if (!raw) return null;
    try {
      if (raw.startsWith('enc:') && this.cipher?.isEncryptionAvailable()) {
        return this.cipher.decryptString(Buffer.from(raw.slice(4), 'base64'));
      }
      if (raw.startsWith('b64:')) {
        return Buffer.from(raw.slice(4), 'base64').toString('utf-8');
      }
      return null;
    } catch {
      return null;
    }
  }

  deleteSecret(key: string): boolean {
    const store = this.readSecretMap();
    if (!(key in store)) return false;
    delete store[key];
    fs.writeFileSync(this.secretsPath, JSON.stringify(store, null, 2), { encoding: 'utf-8', mode: 0o600 });
    return true;
  }

  private readSecretMap(): Record<string, string> {
    if (!fs.existsSync(this.secretsPath)) return {};
    try {
      const data = JSON.parse(fs.readFileSync(this.secretsPath, 'utf-8')) as unknown;
      return data && typeof data === 'object' ? (data as Record<string, string>) : {};
    } catch {
      return {};
    }
  }
}

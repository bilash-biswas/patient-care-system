import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import {
  DEFAULT_WORKSTATION_CONFIG,
  DesktopConfigStore,
  SecretCipher,
  deriveHealthUrl,
  normalizeApiBaseUrl,
} from '../config-store';

const tempDirs: string[] = [];

function createTempDir(): string {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'patientcare-desktop-test-'));
  tempDirs.push(dir);
  return dir;
}

afterEach(() => {
  while (tempDirs.length > 0) {
    const dir = tempDirs.pop()!;
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

describe('normalizeApiBaseUrl & deriveHealthUrl', () => {
  it('appends /api and trims trailing slashes', () => {
    expect(normalizeApiBaseUrl('http://192.168.10.5:5278/')).toBe('http://192.168.10.5:5278/api');
    expect(normalizeApiBaseUrl('https://erp.hospital.org/api/')).toBe('https://erp.hospital.org/api');
    expect(deriveHealthUrl('https://erp.hospital.org/api')).toBe('https://erp.hospital.org/health');
  });

  it('rejects empty or non-HTTP protocols', () => {
    expect(() => normalizeApiBaseUrl('')).toThrow();
    expect(() => normalizeApiBaseUrl('ftp://hospital.local')).toThrow();
    expect(() => normalizeApiBaseUrl('not-a-url')).toThrow();
  });
});

describe('DesktopConfigStore', () => {
  it('returns defaults initially, persists updates, and clamps idle timeout', () => {
    const dir = createTempDir();
    const store = new DesktopConfigStore(dir);

    expect(store.getConfig()).toEqual(DEFAULT_WORKSTATION_CONFIG);

    const updated = store.updateConfig({
      apiBaseUrl: 'https://lan.hospital.local:5278',
      idleLockMinutes: 999,
      minimizeToTray: false,
      silentPrint: true,
      defaultPrinter: 'Zebra-Label-01',
    });

    expect(updated.apiBaseUrl).toBe('https://lan.hospital.local:5278/api');
    expect(updated.idleLockMinutes).toBe(120);
    expect(updated.minimizeToTray).toBe(false);
    expect(updated.silentPrint).toBe(true);
    expect(updated.defaultPrinter).toBe('Zebra-Label-01');

    // Re-read from disk with a new store instance
    const reloaded = new DesktopConfigStore(dir);
    expect(reloaded.getConfig()).toEqual(updated);
  });

  it('encrypts, decrypts, and deletes workstation secrets via OS cipher', () => {
    const dir = createTempDir();
    const fakeCipher: SecretCipher = {
      isEncryptionAvailable: () => true,
      encryptString: (text) => Buffer.from(`sealed::${text}`, 'utf-8'),
      decryptString: (buf) => buf.toString('utf-8').replace(/^sealed::/, ''),
    };

    const store = new DesktopConfigStore(dir, fakeCipher);
    expect(store.isEncryptionAvailable()).toBe(true);
    expect(store.setSecret('refreshToken', 'super-secret-refresh-token')).toBe(true);

    // Ensure plaintext is never stored raw on disk
    const rawFile = fs.readFileSync(path.join(dir, 'workstation-secrets.json'), 'utf-8');
    expect(rawFile).not.toContain('super-secret-refresh-token');

    expect(store.getSecret('refreshToken')).toBe('super-secret-refresh-token');
    expect(store.deleteSecret('refreshToken')).toBe(true);
    expect(store.getSecret('refreshToken')).toBeNull();
  });
});

import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { findAvailablePort, resolveStandaloneServerEntry } from '../next-server';

const tempDirs: string[] = [];

function createTempDir(): string {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'patientcare-nextsrv-test-'));
  tempDirs.push(dir);
  return dir;
}

afterEach(() => {
  while (tempDirs.length > 0) {
    const dir = tempDirs.pop()!;
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

describe('NextStandaloneServer helpers', () => {
  it('allocates a valid ephemeral TCP port on localhost', async () => {
    const port = await findAvailablePort('127.0.0.1');
    expect(port).toBeGreaterThan(1024);
    expect(port).toBeLessThanOrEqual(65535);
  });

  it('resolves packaged renderer/server.js and dev staged-renderer/server.js', () => {
    const root = createTempDir();
    const resDir = path.join(root, 'resources');
    const pkgServer = path.join(resDir, 'renderer', 'server.js');
    fs.mkdirSync(path.dirname(pkgServer), { recursive: true });
    fs.writeFileSync(pkgServer, '// mock server');

    const resolvedPkg = resolveStandaloneServerEntry({
      isPackaged: true,
      resourcesPath: resDir,
      desktopRoot: root,
    });
    expect(resolvedPkg.serverJsPath).toBe(pkgServer);

    const stagedServer = path.join(root, 'staged-renderer', 'server.js');
    fs.mkdirSync(path.dirname(stagedServer), { recursive: true });
    fs.writeFileSync(stagedServer, '// mock staged server');

    const resolvedDev = resolveStandaloneServerEntry({
      isPackaged: false,
      resourcesPath: resDir,
      desktopRoot: root,
    });
    expect(resolvedDev.serverJsPath).toBe(stagedServer);
  });
});

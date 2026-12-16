import fs from 'node:fs';
import net from 'node:net';
import path from 'node:path';
import { ChildProcess, spawn } from 'node:child_process';

export async function findAvailablePort(host = '127.0.0.1'): Promise<number> {
  return new Promise((resolve, reject) => {
    const srv = net.createServer();
    srv.unref();
    srv.on('error', reject);
    srv.listen(0, host, () => {
      const addr = srv.address();
      if (!addr || typeof addr === 'string') {
        srv.close();
        reject(new Error('Failed to allocate a free TCP port.'));
        return;
      }
      const { port } = addr;
      srv.close(() => resolve(port));
    });
  });
}

export function resolveStandaloneServerEntry(options: {
  isPackaged: boolean;
  resourcesPath: string;
  desktopRoot: string;
}): { serverJsPath: string; cwd: string } {
  const candidates = options.isPackaged
    ? [path.join(options.resourcesPath, 'renderer', 'server.js')]
    : [
        path.join(options.desktopRoot, 'staged-renderer', 'server.js'),
        path.resolve(options.desktopRoot, '..', 'web', '.next', 'standalone', 'server.js'),
      ];

  for (const candidate of candidates) {
    if (fs.existsSync(candidate)) {
      return { serverJsPath: candidate, cwd: path.dirname(candidate) };
    }
  }

  throw new Error(
    `Next.js standalone server.js not found. Checked: ${candidates.join(', ')}. Run "npm run prepare:renderer" first.`
  );
}

export async function waitForHttpReady(
  url: string,
  timeoutMs = 20000,
  checkAborted?: () => string | null
): Promise<void> {
  const startedAt = Date.now();
  let lastErr: unknown = null;

  while (Date.now() - startedAt < timeoutMs) {
    const abortReason = checkAborted?.();
    if (abortReason) {
      throw new Error(abortReason);
    }
    try {
      const res = await fetch(url, { redirect: 'manual' });
      if (res.status >= 200 && res.status < 500) {
        return;
      }
    } catch (err) {
      lastErr = err;
    }
    await new Promise((r) => setTimeout(r, 200));
  }

  throw new Error(`Timed out waiting for renderer at ${url}: ${String(lastErr ?? 'no response')}`);
}

export class NextStandaloneServer {
  private child: ChildProcess | null = null;
  private url: string | null = null;

  async start(options: {
    isPackaged: boolean;
    resourcesPath: string;
    desktopRoot: string;
    apiBaseUrl: string;
  }): Promise<string> {
    const { serverJsPath, cwd } = resolveStandaloneServerEntry(options);
    const port = await findAvailablePort('127.0.0.1');
    const url = `http://127.0.0.1:${port}`;

    let earlyExitError: string | null = null;
    const stderrChunks: string[] = [];

    this.child = spawn(process.execPath, [serverJsPath], {
      cwd,
      env: {
        ...process.env,
        ELECTRON_RUN_AS_NODE: '1',
        NODE_ENV: 'production',
        HOSTNAME: '127.0.0.1',
        PORT: String(port),
        NEXT_PUBLIC_API_URL: options.apiBaseUrl,
      },
      stdio: ['ignore', 'pipe', 'pipe'],
      windowsHide: true,
    });

    this.child.stderr?.on('data', (chunk: Buffer) => {
      const text = chunk.toString('utf-8').trim();
      if (text) {
        stderrChunks.push(text);
        console.error('[next-standalone]', text);
      }
    });

    this.child.on('error', (err) => {
      earlyExitError = `Failed to spawn embedded renderer process: ${err.message}`;
    });

    this.child.on('exit', (code, signal) => {
      if (!this.url) {
        const detail = stderrChunks.join('\n') || `exit code ${code ?? 'null'} (signal ${signal ?? 'none'})`;
        earlyExitError = `Embedded Next.js renderer exited unexpectedly:\n${detail}`;
      }
    });

    await waitForHttpReady(url, 25000, () => earlyExitError);
    this.url = url;
    return url;
  }

  getUrl(): string | null {
    return this.url;
  }

  stop(): void {
    if (this.child && !this.child.killed) {
      this.child.kill();
    }
    this.child = null;
    this.url = null;
  }
}

import fs from 'node:fs';
import path from 'node:path';
import { execSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const desktopRoot = path.resolve(__dirname, '..');
const webRoot = path.resolve(desktopRoot, '..', 'web');
const standaloneSrc = path.join(webRoot, '.next', 'standalone');
const staticSrc = path.join(webRoot, '.next', 'static');
const publicSrc = path.join(webRoot, 'public');
const stagedDir = path.join(desktopRoot, 'staged-renderer');

if (!fs.existsSync(standaloneSrc) || !process.argv.includes('--skip-build')) {
  console.log('[prepare-standalone] Building Next.js standalone renderer in ../web ...');
  execSync('npm run build', { cwd: webRoot, stdio: 'inherit' });
}

if (!fs.existsSync(standaloneSrc)) {
  throw new Error(`Expected Next.js standalone output at ${standaloneSrc}. Ensure next.config.ts sets output: 'standalone'.`);
}

fs.rmSync(stagedDir, { recursive: true, force: true });
fs.mkdirSync(stagedDir, { recursive: true });

console.log('[prepare-standalone] Copying Next.js standalone server...');
fs.cpSync(standaloneSrc, stagedDir, { recursive: true });

if (fs.existsSync(staticSrc)) {
  const staticDest = path.join(stagedDir, '.next', 'static');
  fs.mkdirSync(path.dirname(staticDest), { recursive: true });
  fs.cpSync(staticSrc, staticDest, { recursive: true });
}

if (fs.existsSync(publicSrc)) {
  const publicDest = path.join(stagedDir, 'public');
  fs.cpSync(publicSrc, publicDest, { recursive: true });
}

console.log(`[prepare-standalone] Renderer staged cleanly at ${stagedDir}`);

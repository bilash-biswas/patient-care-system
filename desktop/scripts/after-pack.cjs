const fs = require('node:fs');
const path = require('node:path');

/**
 * electron-builder strips `node_modules` from `extraResources` by default.
 * Next.js standalone (`server.js`) requires its pruned `node_modules` (next, react, styled-jsx, etc.)
 * directly beside `server.js`. This hook copies `staged-renderer/node_modules` into the packaged
 * `resources/renderer/node_modules` directory and verifies `next` is resolvable before NSIS/DMG packaging.
 */
exports.default = async function afterPack(context) {
  const desktopRoot = path.resolve(__dirname, '..');
  const srcNodeModules = path.join(desktopRoot, 'staged-renderer', 'node_modules');

  if (!fs.existsSync(srcNodeModules)) {
    throw new Error(`[afterPack] Missing staged Next.js node_modules at ${srcNodeModules}`);
  }

  let resourcesDir;
  if (context.electronPlatformName === 'darwin') {
    const appName = `${context.packager.appInfo.productFilename}.app`;
    resourcesDir = path.join(context.appOutDir, appName, 'Contents', 'Resources');
  } else {
    resourcesDir = path.join(context.appOutDir, 'resources');
  }

  const destRendererDir = path.join(resourcesDir, 'renderer');
  const destNodeModules = path.join(destRendererDir, 'node_modules');

  console.log(`[afterPack] Copying Next.js standalone node_modules -> ${destNodeModules}`);
  fs.mkdirSync(destRendererDir, { recursive: true });
  fs.rmSync(destNodeModules, { recursive: true, force: true });
  fs.cpSync(srcNodeModules, destNodeModules, { recursive: true, dereference: true });

  const serverJs = path.join(destRendererDir, 'server.js');
  const nextPkg = path.join(destNodeModules, 'next', 'package.json');
  if (!fs.existsSync(serverJs) || !fs.existsSync(nextPkg)) {
    throw new Error(
      `[afterPack] Verification failed! server.js=${fs.existsSync(serverJs)}, next/package.json=${fs.existsSync(nextPkg)}`
    );
  }

  console.log('[afterPack] Verified bundled Next.js standalone server & node_modules.');
};

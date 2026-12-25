const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');
const esbuild = require('esbuild');

const rootDir = path.join(__dirname, '..');
const outDir = path.join(rootDir, 'dist', 'test');
fs.rmSync(outDir, { recursive: true, force: true });
fs.mkdirSync(outDir, { recursive: true });

esbuild.buildSync({
  entryPoints: [path.join(rootDir, 'tests', 'core.test.ts')],
  bundle: true,
  outfile: path.join(outDir, 'core.test.cjs'),
  format: 'cjs',
  platform: 'node',
  target: 'node18',
  define: { __SHIJIAN_BROWSER__: JSON.stringify('chrome') },
});

const result = spawnSync(process.execPath, ['--test', path.join(outDir, 'core.test.cjs')], {
  stdio: 'inherit',
});

process.exit(result.status ?? 1);

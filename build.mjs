import { build } from 'esbuild';

// 1. 注入到 app 畫面裡的程式,打包成一個 IIFE 字串
const payload = await build({
  entryPoints: ['src/runtime/index.ts'],
  bundle: true,
  format: 'iife',
  target: 'es2022',
  write: false,
  minify: false,
});
const payloadCode = payload.outputFiles[0].text;

// 2. 啟動器,把上面的字串內嵌進去
await build({
  entryPoints: ['src/launcher/main.ts'],
  bundle: true,
  platform: 'node',
  format: 'esm',
  target: 'node22',
  outfile: 'dist/launcher.js',
  define: { __PAYLOAD__: JSON.stringify(payloadCode) },
});
console.log(`build ok (payload ${(payloadCode.length / 1024).toFixed(1)} KB)`);

import { build } from 'esbuild'
await build({ entryPoints: ['src/app.js'], bundle: true, minify: true, format: 'esm', target: ['safari16', 'chrome110'], outfile: 'dist/app.js', logLevel: 'info' })

import { defineConfig } from 'vite';
import { viteSingleFile } from 'vite-plugin-singlefile';

// Single-file build: dist/index.html runs from a double-click (file://), no server needed.
export default defineConfig({
  base: './',
  plugins: [viteSingleFile()],
  build: { target: 'es2022', chunkSizeWarningLimit: 2000 },
  server: { port: 5173, open: false, watch: { ignored: ['**/unity/**'] } }, // Unity's Library folder is huge
});

import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { resolve } from 'path';
import dts from 'vite-plugin-dts';

export default defineConfig({
  plugins: [react(), dts()],
  build: {
    lib: {
      entry: resolve(__dirname, 'src/index.ts'),
      name: 'SyncroUi',
      formats: ['es', 'cjs'],
      fileName: (format) => (format === 'es' ? 'index.js' : 'index.cjs'),
    },
    rollupOptions: {
      external: [
        'react',
        'react-dom',
        'react/jsx-runtime',
        '@syncro/client',
        '@syncro/react',
        'react-i18next',
        'i18next',
        'lucide-react',
        'class-variance-authority',
        'clsx',
        'tailwind-merge',
        /^@radix-ui\//,
      ],
    },
  },
});

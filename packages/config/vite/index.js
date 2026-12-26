import babel from '@rolldown/plugin-babel';
import tailwindcss from '@tailwindcss/vite';
import { tanstackRouter } from '@tanstack/router-plugin/vite';
import react, { reactCompilerPreset } from '@vitejs/plugin-react';
import { defineConfig } from 'vite';
import { readBaseDomain } from './base-domain.js';

export function defineAppConfig({ port, base = '/' }) {
  const baseDomain = readBaseDomain();

  return defineConfig({
    base,
    plugins: [
      tanstackRouter({ target: 'react', autoCodeSplitting: true }),
      react(),
      babel({ presets: [reactCompilerPreset()] }),
      tailwindcss(),
    ],
    server: {
      // IPv4 loopback: Caddy reaches it through host.docker.internal, and it stays off the network.
      host: '127.0.0.1',
      port,
      strictPort: true,
      allowedHosts: [baseDomain, `.${baseDomain}`],
      // Pages load through Caddy on 443; Vite falls back to its own port when opened directly.
      hmr: { clientPort: 443 },
    },
    preview: { port, strictPort: true },
    test: {
      environment: 'jsdom',
      setupFiles: ['./src/test-setup.ts'],
      // A test's first render loads its route's code, which is slow on a busy machine.
      testTimeout: 20_000,
      // Vitest leaves BASE_URL at '/' whatever `base` is; the router's basepath reads it.
      env: { BASE_URL: base },
    },
  });
}

import tailwindcss from '@tailwindcss/vite';
import { tanstackRouter } from '@tanstack/router-plugin/vite';
import react from '@vitejs/plugin-react';
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite-plus';

// The API runs on http://localhost:5080 (or API_URL, e.g. the Docker setup on http://localhost:8080).
// In development the Vite server forwards these paths to it, so the browser sees ONE origin:
// cookies just work and no CORS setup is needed.
const api = process.env.API_URL ?? 'http://localhost:5080';

export default defineConfig({
  plugins: [
    // Must come before react(): turns the files in src/routes into the route tree.
    tanstackRouter({ target: 'react', autoCodeSplitting: true }),
    react(),
    tailwindcss(),
  ],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: {
    port: 5173,
    // Opens the app in the browser when the dev server starts (also from Rider's "API + Web").
    open: true,
    proxy: {
      '/api': api,
      '/files': api,
      '/hubs': { target: api, ws: true },
      '/scalar': api,
      '/openapi': api,
    },
  },
  build: {
    rolldownOptions: {
      output: {
        // Libraries change far less often than our code: in their own files they stay in the
        // browser cache (Caddy marks /assets as immutable) when only the app is redeployed.
        codeSplitting: {
          groups: [
            { name: 'react', test: /node_modules[\\/](react|react-dom|scheduler)[\\/]/ },
            { name: 'tanstack', test: /node_modules[\\/]@tanstack[\\/]/ },
            { name: 'i18n', test: /node_modules[\\/](i18next|react-i18next)[\\/]/ },
            { name: 'signalr', test: /node_modules[\\/]@microsoft[\\/]signalr[\\/]/ },
          ],
        },
      },
    },
  },
  test: {
    include: ['src/**/*.test.ts', 'src/**/*.test.tsx'],
  },
  lint: {
    ignorePatterns: ['dist/**', 'src/api/generated/**', 'src/routeTree.gen.ts'],
  },
  fmt: {
    singleQuote: true,
    ignorePatterns: ['src/api/generated/**', 'src/routeTree.gen.ts', 'openapi.json'],
  },
});

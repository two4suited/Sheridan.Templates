import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      // Aspire sets these from the frontend's reference to the API in the AppHost.
      '/api': {
        target: process.env.APISERVICE_HTTPS || process.env.APISERVICE_HTTP,
        changeOrigin: true,
      },
    },
  },
});

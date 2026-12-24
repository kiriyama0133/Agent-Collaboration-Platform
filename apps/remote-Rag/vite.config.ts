import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'

const envDir = '../host-app'

export default defineConfig(({ mode }) => {
  const env =
    mode === 'desktop'
      ? { ...loadEnv('production', envDir), ...loadEnv('desktop', envDir) }
      : loadEnv(mode, envDir)
  const remoteRagOrigin = env.VITE_REMOTE_RAG_URL || 'http://localhost:3005'

  const isPortable = mode === 'desktop' || mode === 'remote-pack'
  return {
    envDir,
    base: isPortable ? './' : '/',
    plugins: [
      vue(),
      tailwindcss(),
      federation({
        name: 'remote_rag',
        filename: 'remoteEntry.js',
        dts: false,
        exposes: {
          './RagApp': './src/components/RagApp.vue',
          './RagSettings': './src/components/RagSettings.vue',
          './RagDbDock': './src/components/RagDbDock.vue',
          './RagOllamaDock': './src/components/RagOllamaDock.vue',
          './App': './src/App.vue',
        },
        shared: {
          vue: { singleton: true },
          pinia: { singleton: true },
          'vue-i18n': { singleton: true },
          '@agent/locales': { singleton: true },
          '@agent/app-state': { singleton: true },
          '@agent/design-system': { singleton: true },
          '@kiriyama-agent/remote-sdk': { singleton: true },
        },
      }),
    ],
    optimizeDeps: {
      exclude: [
        'vite',
        '@vitejs/plugin-vue',
        '@tailwindcss/vite',
        '@tailwindcss/oxide',
        '@module-federation/vite',
      ],
      esbuildOptions: {
        target: 'esnext',
      },
    },
    server: {
      port: Number(new URL(remoteRagOrigin).port) || 3005,
      strictPort: true,
      origin: remoteRagOrigin,
      cors: true,
    },
    preview: {
      port: Number(new URL(remoteRagOrigin).port) || 3005,
      strictPort: true,
      cors: true,
    },
    build: {
      target: 'esnext',
    },
  }
})

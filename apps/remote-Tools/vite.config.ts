import { resolve } from 'node:path'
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
  const remoteToolsOrigin = env.VITE_REMOTE_TOOLS_URL || 'http://localhost:3003'

  return {
    envDir,
    base: mode === 'desktop' ? '/remotes/tools/' : '/',
    resolve: {
      alias: {
        '@kiriyama-agent/plugin-tool/ui': resolve(__dirname, '../packages/plugin-tool/src/ui.ts'),
        '@kiriyama-agent/plugin-tool': resolve(__dirname, '../packages/plugin-tool/src/index.ts'),
      },
    },
    plugins: [
      vue(),
      tailwindcss(),
      federation({
        name: 'remote_tools',
        filename: 'remoteEntry.js',
        dts: false,
        exposes: {
          './ToolsApp': './src/components/ToolsApp.vue',
          './App': './src/App.vue',
        },
        shared: {
          vue: {
            singleton: true,
          },
          pinia: {
            singleton: true,
          },
          'vue-i18n': {
            singleton: true,
          },
          '@agent/locales': {
            singleton: true,
          },
          '@agent/app-state': {
            singleton: true,
          },
          '@agent/design-system': {
            singleton: true,
          },
          '@agent/tools': {
            singleton: true,
          },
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
      port: Number(new URL(remoteToolsOrigin).port) || 3003,
      strictPort: true,
      origin: remoteToolsOrigin,
      cors: true,
    },
    preview: {
      port: Number(new URL(remoteToolsOrigin).port) || 3003,
      strictPort: true,
      cors: true,
    },
    build: {
      target: 'chrome89',
    },
  }
})

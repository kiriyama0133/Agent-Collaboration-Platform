import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'

// 所有前端环境变量集中在 host-app，各应用通过 envDir 读同一份（相对项目根）
const envDir = '../host-app'

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, envDir)
  const hostAppOrigin = env.VITE_HOST_APP_URL || 'http://localhost:3000'
  const remoteChatOrigin = env.VITE_REMOTE_CHAT_URL || 'http://localhost:3001'

  return {
    envDir,
    plugins: [
      vue(),
      tailwindcss(),
      federation({
        name: 'remote_chat',
        filename: 'remoteEntry.js',
        exposes: {
          './ChatApp': './src/components/ChatApp.vue',
          './ChatSidebar': './src/components/ChatSidebar.vue',
          './App': './src/App.vue',
        },
        remotes: {
          host_app: {
            type: 'module',
            name: 'host_app',
            entry: `${hostAppOrigin}/remoteEntry.js`,
            entryGlobalName: 'host_app',
            shareScope: 'default',
          },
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
    },
    server: {
      port: Number(new URL(remoteChatOrigin).port) || 3001,
      strictPort: true,
      origin: remoteChatOrigin,
      cors: true,
    },
    preview: {
      port: Number(new URL(remoteChatOrigin).port) || 3001,
      strictPort: true,
      cors: true,
    },
    build: {
      target: 'chrome89',
    },
  }
})

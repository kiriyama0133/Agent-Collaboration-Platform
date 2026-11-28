import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'

// 所有前端环境变量集中在 host-app，各应用通过 envDir 读同一份（相对项目根）
const envDir = '.'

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
        name: 'host_app',
        filename: 'remoteEntry.js',
        exposes: {
          './globalStore': './src/stores/globalStore.ts',
        },
        remotes: {
          remote_chat: {
            type: 'module',
            name: 'remote_chat',
            entry: `${remoteChatOrigin}/remoteEntry.js`,
            entryGlobalName: 'remote_chat',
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
      port: Number(new URL(hostAppOrigin).port) || 3000,
      strictPort: true,
      origin: hostAppOrigin,
      cors: true,
    },
    preview: {
      port: Number(new URL(hostAppOrigin).port) || 3000,
      strictPort: true,
      cors: true,
    },
    build: {
      target: 'chrome89',
    },
  }
})

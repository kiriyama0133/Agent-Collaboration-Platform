import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'

// 所有前端环境变量集中在 host-app，各应用通过 envDir 读同一份（相对项目根）
const envDir = '../host-app'

export default defineConfig(({ mode }) => {
  // desktop 打包：与生产环境变量合并，产物挂到 /remotes/chat/ 下同源提供
  const env =
    mode === 'desktop'
      ? { ...loadEnv('production', envDir), ...loadEnv('desktop', envDir) }
      : loadEnv(mode, envDir)
  const remoteChatOrigin = env.VITE_REMOTE_CHAT_URL || 'http://localhost:3001'

  const isPortable = mode === 'desktop' || mode === 'remote-pack'
  return {
    envDir,
    base: isPortable ? './' : '/',
    plugins: [
      vue(),
      tailwindcss(),
      federation({
        name: 'remote_chat',
        filename: 'remoteEntry.js',
        dts: false,
        exposes: {
          './ChatApp': './src/components/ChatApp.vue',
          './ChatSidebar': './src/components/ChatSidebar.vue',
          './ChatTopDock': './src/components/ChatTopDock.vue',
          './ChatSettings': './src/components/ChatSettings.vue',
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
          '@kiriyama-agent/remote-sdk': {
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

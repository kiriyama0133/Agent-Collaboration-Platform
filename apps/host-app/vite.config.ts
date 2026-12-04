import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'

// 所有前端环境变量集中在 host-app，各应用通过 envDir 读同一份（相对项目根）
const envDir = '.'

export default defineConfig(({ mode }) => {
  // desktop 打包用的是「生产配置 + 同源 remoteEntry」：三个应用由桌面端本地服务一起提供
  const env =
    mode === 'desktop'
      ? { ...loadEnv('production', envDir), ...loadEnv('desktop', envDir) }
      : loadEnv(mode, envDir)

  const hostAppOrigin = env.VITE_HOST_APP_URL || 'http://localhost:3000'
  const remoteChatOrigin = env.VITE_REMOTE_CHAT_URL || 'http://localhost:3001'
  const remoteAgentOrigin = env.VITE_REMOTE_AGENT_URL || 'http://localhost:3002'
  const remoteToolsOrigin = env.VITE_REMOTE_TOOLS_URL || 'http://localhost:3003'
  const remoteDesignOrigin = env.VITE_REMOTE_DESIGN_URL || 'http://localhost:3004'

  const remoteChatEntry = env.VITE_REMOTE_CHAT_ENTRY || `${remoteChatOrigin}/remoteEntry.js`
  const remoteAgentEntry = env.VITE_REMOTE_AGENT_ENTRY || `${remoteAgentOrigin}/remoteEntry.js`
  const remoteToolsEntry = env.VITE_REMOTE_TOOLS_ENTRY || `${remoteToolsOrigin}/remoteEntry.js`
  const remoteDesignEntry = env.VITE_REMOTE_DESIGN_ENTRY || `${remoteDesignOrigin}/remoteEntry.js`

  return {
    envDir,
    plugins: [
      vue(),
      tailwindcss(),
      federation({
        name: 'host_app',
        filename: 'remoteEntry.js',
        remotes: {
          remote_chat: {
            type: 'module',
            name: 'remote_chat',
            entry: remoteChatEntry,
            entryGlobalName: 'remote_chat',
            shareScope: 'default',
          },
          remote_agent: {
            type: 'module',
            name: 'remote_agent',
            entry: remoteAgentEntry,
            entryGlobalName: 'remote_agent',
            shareScope: 'default',
          },
          remote_tools: {
            type: 'module',
            name: 'remote_tools',
            entry: remoteToolsEntry,
            entryGlobalName: 'remote_tools',
            shareScope: 'default',
          },
          remote_design: {
            type: 'module',
            name: 'remote_design',
            entry: remoteDesignEntry,
            entryGlobalName: 'remote_design',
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
          '@agent/app-state': {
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
      // 默认 target 是 chrome87，降级不了 agent 那一栈依赖里的顶层 await（mafs-core），
      // esbuild 会直接判语法错误、整次依赖预构建失败。dev 不对依赖做降级
      esbuildOptions: {
        target: 'esnext',
      },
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

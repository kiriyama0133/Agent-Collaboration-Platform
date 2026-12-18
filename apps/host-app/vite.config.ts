import { resolve } from 'node:path'
import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'
import { webMcpDevPlugin } from './vitePluginWebMcp'

// 所有前端环境变量集中在 host-app，各应用通过 envDir 读同一份（相对项目根）
const envDir = '.'

export default defineConfig(({ mode }) => {
  // desktop 打包用的是「生产配置 + 同源 remoteEntry」：三个应用由桌面端本地服务一起提供
  const env =
    mode === 'desktop'
      ? { ...loadEnv('production', envDir), ...loadEnv('desktop', envDir) }
      : loadEnv(mode, envDir)

  const hostAppOrigin = env.VITE_HOST_APP_URL || 'http://localhost:3000'
  const remoteToolsOrigin = env.VITE_REMOTE_TOOLS_URL || 'http://localhost:3003'
  const remoteToolsEntry = env.VITE_REMOTE_TOOLS_ENTRY || `${remoteToolsOrigin}/remoteEntry.js`

  return {
    envDir,
    resolve: {
      alias: {
        // 允许根目录 tools/* 外部插件源码解析工作区内的 @kiriyama-agent/plugin-tool
        '@kiriyama-agent/plugin-tool/ui': resolve(__dirname, '../packages/plugin-tool/src/ui.ts'),
        '@kiriyama-agent/plugin-tool': resolve(__dirname, '../packages/plugin-tool/src/index.ts'),
      },
    },
    plugins: [
      vue(),
      tailwindcss(),
      webMcpDevPlugin(),
      federation({
        name: 'host_app',
        filename: 'remoteEntry.js',
        remotes: {
          // 基座仅内置工具与微应用市场；其余业务微应用（Chat / Agent / Design 等）全部动态安装与 OTA 更新
          remote_tools: {
            type: 'module',
            name: 'remote_tools',
            entry: remoteToolsEntry,
            entryGlobalName: 'remote_tools',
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

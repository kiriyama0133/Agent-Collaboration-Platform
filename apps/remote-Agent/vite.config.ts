import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'

// 所有前端环境变量集中在 host-app，各应用通过 envDir 读同一份（相对项目根）
const envDir = '../host-app'

export default defineConfig(({ mode }) => {
  // desktop 打包：与生产环境变量合并，产物挂到 /remotes/agent/ 下同源提供
  const env =
    mode === 'desktop'
      ? { ...loadEnv('production', envDir), ...loadEnv('desktop', envDir) }
      : loadEnv(mode, envDir)
  const remoteAgentOrigin = env.VITE_REMOTE_AGENT_URL || 'http://localhost:3002'

  const isPortable = mode === 'desktop' || mode === 'remote-pack'
  return {
    envDir,
    base: isPortable ? './' : '/',
    plugins: [
      vue(),
      tailwindcss(),
      federation({
        name: 'remote_agent',
        filename: 'remoteEntry.js',
        dts: false,
        exposes: {
          './AgentApp': './src/components/AgentApp.vue',
          './AgentSidebar': './src/components/AgentSidebar.vue',
          './AgentTopDock': './src/components/AgentTopDock.vue',
          './AgentBreadcrumbDock': './src/components/AgentBreadcrumbDock.vue',
          './AgentFileSearchDock': './src/components/AgentFileSearchDock.vue',
          './AgentSettings': './src/components/AgentSettings.vue',
          './App': './src/App.vue',
        },
        // @agent/fs 故意没有列进来：它持有 OPFS 的 Workspace 单例，一旦宿主也开始用它，
        // 必须两端同时登记 singleton，否则会各建一个实例、看到两份目录缓存。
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
      // mafs-core 的 dist 顶层有 await（Node/OPFS 后端探测），esbuild 默认的 es2020 target
      // 无法降级 TLA 会直接报错；esnext 不做任何降级，dev 预构建才能过
      esbuildOptions: {
        target: 'esnext',
      },
    },
    server: {
      port: Number(new URL(remoteAgentOrigin).port) || 3002,
      strictPort: true,
      origin: remoteAgentOrigin,
      cors: true,
    },
    preview: {
      port: Number(new URL(remoteAgentOrigin).port) || 3002,
      strictPort: true,
      cors: true,
    },
    build: {
      // 与 optimizeDeps 保持一致：mafs-core 带顶层 await，chrome89 是 TLA 的下限，
      // 卡在这个边界上换成任何降级都会被判非法语法
      target: 'esnext',
      // monaco 自带的 worker 是独立入口，本地 split 一下避免那个 3MB 的单 chunk 直接怼到主包里
      chunkSizeWarningLimit: 4096,
    },
  }
})

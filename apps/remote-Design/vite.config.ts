import { createRequire } from 'node:module'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { federation } from '@module-federation/vite'
import { openPencil } from '@open-pencil/core/node/vite'

const currentDir = dirname(fileURLToPath(import.meta.url))
const require = createRequire(import.meta.url)
const coreRequire = createRequire(require.resolve('@open-pencil/core/package.json'))
const taffyEntry = coreRequire.resolve('@open-pencil/taffy')

const envDir = '../host-app'

export default defineConfig(({ mode }) => {
  const env =
    mode === 'desktop'
      ? { ...loadEnv('production', envDir), ...loadEnv('desktop', envDir) }
      : loadEnv(mode, envDir)
  const remoteDesignOrigin = env.VITE_REMOTE_DESIGN_URL || 'http://localhost:3004'

  const isPortable = mode === 'desktop' || mode === 'remote-pack'
  return {
    envDir,
    base: isPortable ? './' : '/',
    resolve: {
      dedupe: ['vue', 'pinia', '@open-pencil/vue', '@open-pencil/core'],
      alias: {
        unifont: resolve(currentDir, 'src/shims/unifont.ts'),
        // pnpm 严格隔离下 @open-pencil/taffy 是 @open-pencil/core 的间接依赖，
        // 排除预构建后显式指回其真实 dist 入口，保证 ./taffy.wasm 同目录命中
        '@open-pencil/taffy': taffyEntry,
        // 允许根目录 tools/openpencil-plugin 直接解析工作区内的 @kiriyama-agent/tool-sdk
        '@kiriyama-agent/tool-sdk': resolve(currentDir, '../packages/tool-sdk/src/index.ts'),
      },
    },
    plugins: [
      vue(),
      tailwindcss(),
      openPencil({ inject: false }),
      federation({
        name: 'remote_design',
        filename: 'remoteEntry.js',
        dts: false,
        exposes: {
          './DesignApp': './src/components/DesignApp.vue',
          './DesignSidebar': './src/components/DesignSidebar.vue',
          './DesignSettings': './src/components/DesignSettings.vue',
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
        // 仅排除直接携带 WASM 的包，确保 ./taffy.wasm 与 canvaskit.wasm 就地解析；
        // @open-pencil/core 与 @open-pencil/vue 保留预构建，让 Vite 自动将 @xmldom/xmldom 等 CJS 子依赖转为 ESM
        '@open-pencil/taffy',
        '@open-pencil/canvaskit',
      ],
      esbuildOptions: {
        target: 'esnext',
      },
    },
    server: {
      port: Number(new URL(remoteDesignOrigin).port) || 3004,
      strictPort: true,
      origin: remoteDesignOrigin,
      cors: true,
    },
    preview: {
      port: Number(new URL(remoteDesignOrigin).port) || 3004,
      strictPort: true,
      cors: true,
    },
    worker: {
      format: 'es',
    },
    build: {
      target: 'chrome89',
    },
  }
})

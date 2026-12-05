import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { federation } from '@module-federation/vite'
import tailwindcss from '@tailwindcss/vite'
import vue from '@vitejs/plugin-vue'
import { defineConfig, type PluginOption, type UserConfig, type UserConfigFn } from 'vite'
import type { RemoteAppManifest } from './manifest'

/**
 * 宿主与所有动态微应用必须保持单例共享的核心运行时依赖。
 */
export const DEFAULT_REMOTE_SHARED: Record<string, { singleton: boolean }> = {
  vue: { singleton: true },
  pinia: { singleton: true },
  'vue-i18n': { singleton: true },
  '@agent/locales': { singleton: true },
  '@agent/app-state': { singleton: true },
  '@agent/design-system': { singleton: true },
  '@agent/tools': { singleton: true },
  '@kiriyama-agent/remote-sdk': { singleton: true },
}

export interface DefineRemoteViteConfigOptions {
  /** 微应用清单（由 defineRemoteApp(...) 产出） */
  manifest: Pick<RemoteAppManifest, 'id' | 'federationName' | 'exposes' | 'entry'>
  /** 开发服务器端口（如 3010） */
  port?: number
  /** 开发服务器 origin（默认 http://localhost:<port>） */
  origin?: string
  /** 联邦 exposes 映射（默认从 manifest.exposes 推导） */
  exposes?: Record<string, string>
  /** 额外共享依赖声明（与 DEFAULT_REMOTE_SHARED 合并） */
  shared?: Record<string, { singleton?: boolean; requiredVersion?: string }>
  /** 额外 Vite 插件 */
  plugins?: PluginOption[]
  /** 可选 Vite envDir */
  envDir?: string
  /** 可选自定义 Vite 配置覆盖 */
  vite?: Omit<UserConfig, 'plugins'>
}

function buildDefaultExposes(
  manifest: Pick<RemoteAppManifest, 'exposes'>
): Record<string, string> {
  const exposes: Record<string, string> = {
    [manifest.exposes.app]: './src/App.vue',
  }
  if (manifest.exposes.sidebar) {
    exposes[manifest.exposes.sidebar] = './src/Sidebar.vue'
  }
  if (manifest.exposes.navActions) {
    exposes[manifest.exposes.navActions] = './src/NavActions.vue'
  }
  if (manifest.exposes.settings) {
    exposes[manifest.exposes.settings] = './src/Settings.vue'
  }
  return exposes
}

/**
 * 为基于 Vite + Vue 的动态微应用生成标准 Module Federation 配置：
 * - 自动挂载 vue + tailwindcss + @module-federation/vite；
 * - 统一声明核心运行时 singleton: true；
 * - `desktop` / `remote-pack` 模式下使用 `base: './'`，确保产物可挂载在任意 `/remotes/<id>/` 路径；
 * - 强制 `optimizeDeps.esbuildOptions.target = 'esnext'` 以兼容顶层 await 依赖。
 */
function resolveInstalledShared(
  candidates: Record<string, { singleton?: boolean; requiredVersion?: string }>
): Record<string, { singleton?: boolean; requiredVersion?: string }> {
  let declared = new Set<string>()
  try {
    const pkg = JSON.parse(readFileSync(join(process.cwd(), 'package.json'), 'utf-8')) as {
      dependencies?: Record<string, string>
      peerDependencies?: Record<string, string>
      devDependencies?: Record<string, string>
    }
    declared = new Set([
      ...Object.keys(pkg.dependencies ?? {}),
      ...Object.keys(pkg.peerDependencies ?? {}),
      ...Object.keys(pkg.devDependencies ?? {}),
    ])
  } catch {
    return candidates
  }

  const resolved: Record<string, { singleton?: boolean; requiredVersion?: string }> = {}
  for (const [pkgName, cfg] of Object.entries(candidates)) {
    if (declared.has(pkgName)) {
      resolved[pkgName] = cfg
    }
  }
  return resolved
}

export function defineRemoteViteConfig(options: DefineRemoteViteConfigOptions): UserConfigFn {
  const port = options.port ?? 3010
  const origin = options.origin ?? `http://localhost:${port}`
  const exposes = options.exposes ?? buildDefaultExposes(options.manifest)

  return defineConfig(({ mode }) => {
    const isPortableBuild = mode === 'desktop' || mode === 'remote-pack'
    const shared = {
      ...resolveInstalledShared(DEFAULT_REMOTE_SHARED),
      ...options.shared,
    }

    return {
      ...options.vite,
      envDir: options.envDir ?? options.vite?.envDir,
      base: options.vite?.base ?? (isPortableBuild ? './' : '/'),
      plugins: [
        vue(),
        tailwindcss(),
        federation({
          name: options.manifest.federationName,
          filename: options.manifest.entry || 'remoteEntry.js',
          exposes,
          shared,
        }),
        ...(options.plugins ?? []),
      ],
      optimizeDeps: {
        ...options.vite?.optimizeDeps,
        exclude: [
          'vite',
          '@vitejs/plugin-vue',
          '@tailwindcss/vite',
          '@tailwindcss/oxide',
          '@module-federation/vite',
          ...(options.vite?.optimizeDeps?.exclude ?? []),
        ],
        esbuildOptions: {
          ...options.vite?.optimizeDeps?.esbuildOptions,
          target: 'esnext',
        },
      },
      server: {
        port,
        strictPort: true,
        origin,
        cors: true,
        ...options.vite?.server,
      },
      preview: {
        port,
        strictPort: true,
        cors: true,
        ...options.vite?.preview,
      },
      build: {
        target: 'chrome89',
        cssCodeSplit: false,
        ...options.vite?.build,
      },
    }
  })
}

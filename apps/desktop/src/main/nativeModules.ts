import { createRequire } from 'node:module'
import path from 'node:path'
import { app, type WebContents } from 'electron'
import { MAF_MODULE_ID } from '@agent/platform'

/**
 * 进程内原生模块（N-API addon）的通用宿主。
 *
 * 这里只有「加载哪个包、把 JSON 转发进去、窗口关掉时说一声」三件事：
 * 模块自己开数据库、自己建表，宿主既不认识业务表，也不认识具体方法。
 */
const MODULES: Record<string, { package: string }> = {
  [MAF_MODULE_ID]: { package: '@agent/maf' },
}

const METHOD_PATTERN = /^[A-Za-z]\w*\.[A-Za-z]\w*$/

interface LoadedModule {
  Host?: {
    init(contextJson: string): string
    release(contextJson: string): string
  }
  [namespace: string]: unknown
}

export interface NativeModuleHost {
  /** `connectionId` 是窗口 id：工具声明与事件流都按它归属，渲染进程不能自报 */
  invoke(moduleId: string, method: string, payloadJson: string, connectionId: string): Promise<string>
  releaseSender(sender: WebContents): void
}

export function createNativeModuleHost(userData: string): NativeModuleHost {
  const modules = new Map<string, Promise<LoadedModule>>()

  function load(moduleId: string): Promise<LoadedModule> {
    const cached = modules.get(moduleId)
    if (cached) return cached

    // 失败的 promise 留在缓存里会让之后每次调用都立刻失败，清掉才能重试
    const loading = loadOnce(moduleId, userData).catch((error: unknown) => {
      modules.delete(moduleId)
      throw error
    })

    modules.set(moduleId, loading)
    return loading
  }

  return {
    async invoke(moduleId, method, payloadJson, connectionId) {
      if (!MODULES[moduleId]) throw new Error(`未注册的原生模块: ${moduleId}`)
      if (!METHOD_PATTERN.test(method)) throw new Error(`非法的方法名: ${method}`)

      const module = await load(moduleId)
      const [namespace, name] = method.split('.')
      const target = module[namespace] as Record<string, unknown> | undefined
      const call = target?.[name]

      if (typeof call !== 'function') throw new Error(`${moduleId} 没有导出 ${method}`)

      const context = { connectionId, dataDir: userData }
      const result: unknown = await (call as (json: string) => unknown).call(target, mergeContext(payloadJson, context))
      if (typeof result !== 'string') throw new Error(`${moduleId}.${method} 没有返回 JSON 字符串`)

      return result
    },

    releaseSender(sender) {
      const contextJson = JSON.stringify({
        __context: { connectionId: `wc:${sender.id}`, dataDir: userData },
      })

      for (const loading of modules.values()) {
        void loading
          .then((module) => module.Host?.release(contextJson))
          .catch(() => undefined)
      }
    },
  }
}

/**
 * 模块入口会 `require('node-api-dotnet')` 并按自身目录找 `Maf.dll`，
 * 所以必须从真实文件位置加载，不能被打包器内联。
 */
async function loadOnce(moduleId: string, userData: string): Promise<LoadedModule> {
  const requireModule = createRequire(path.join(app.getAppPath(), 'package.json'))
  const resolved = requireModule.resolve(MODULES[moduleId].package)
  // 打包后 JS 在 asar 里、原生库在 asar.unpacked 里：.NET 拿不到 Electron 的 asar 补丁
  const native = requireModule(resolved.replace(/app\.asar([\\/])/, 'app.asar.unpacked$1')) as LoadedModule

  if (!native.Host) return native

  const initialized = JSON.parse(native.Host.init(JSON.stringify({ __context: { dataDir: userData } }))) as {
    ok?: boolean
    error?: { message?: string }
  }

  if (initialized.ok !== true) throw new Error(initialized.error?.message ?? `${moduleId} 初始化失败`)

  return native
}

/** 宿主上下文合并进载荷：连接与数据目录由宿主决定，模块只负责读 */
function mergeContext(payloadJson: string, context: Record<string, string>): string {
  const payload = payloadJson ? (JSON.parse(payloadJson) as Record<string, unknown>) : {}
  return JSON.stringify({ ...payload, __context: context })
}

import { existsSync } from 'node:fs'
import { createRequire } from 'node:module'
import path from 'node:path'
import { app } from 'electron'

/** 开发态工作区回退路径：当微应用通过 Vite dev server 运行而尚未打包安装时加载本地编译产物 */
const DEV_FALLBACK_DLLS: Record<string, string> = {
  'remote-chat': '../remote-Chat/native/dist/Maf.Chat.dll',
  'remote-agent': '../remote-Agent/native/dist/Maf.Agent.dll',
  'remote-design': '../remote-Design/native/dist/Maf.Design.dll',
  'remote-rag': '../remote-Rag/native/dist/Maf.Rag.dll',
}

/** 仅允许渲染进程调用的业务命名空间，Host.* 生命周期方法仅供主进程调用 */
const ALLOWED_NAMESPACES = new Set([
  'Settings',
  'Conversations',
  'Chat',
  'Mcp',
  'Database',
  'Ollama',
  'Document',
  'Search',
  'Storage',
  'Diagnostics',
])
const METHOD_PATTERN = /^([A-Za-z]\w*)\.([A-Za-z]\w*)$/

interface ModuleFacade {
  init(contextJson: string): string
  release(contextJson: string): string
  invoke(method: string, payloadJson: string): Promise<string> | string
}

interface DotnetLoader {
  require(assemblyPath: string): Record<string, unknown>
}

export interface NativeModuleHost {
  invoke(appId: string, method: string, payloadJson: string, connectionId: string): Promise<string>
  releaseConnection(connectionId: string): void
}

function resolveModuleFacade(exportsObj: Record<string, unknown>, appId: string): ModuleFacade {
  for (const candidate of Object.values(exportsObj)) {
    if (
      candidate &&
      typeof candidate === 'object' &&
      typeof (candidate as ModuleFacade).init === 'function' &&
      typeof (candidate as ModuleFacade).release === 'function' &&
      typeof (candidate as ModuleFacade).invoke === 'function'
    ) {
      return candidate as ModuleFacade
    }
  }
  throw new Error(`${appId} 原生模块未导出标准 { init, release, invoke } 门面`)
}

export function createNativeModuleHost(
  userData: string,
  resolveInstalledDll: (appId: string) => string | null
): NativeModuleHost {
  const modules = new Map<string, Promise<ModuleFacade>>()
  let dotnetLoader: DotnetLoader | null = null

  function getDotnetLoader(): DotnetLoader {
    if (dotnetLoader) return dotnetLoader

    const requireFromApp = createRequire(path.join(app.getAppPath(), 'package.json'))
    const loaderEntry = requireFromApp.resolve('node-api-dotnet/net10.0')
    const unpackedEntry = loaderEntry.replace(/app\.asar([\\/])/, 'app.asar.unpacked$1')
    dotnetLoader = requireFromApp(unpackedEntry) as DotnetLoader
    return dotnetLoader
  }

  function resolveDllPath(appId: string): string {
    const installed = resolveInstalledDll(appId)
    if (installed && existsSync(installed)) return installed

    const devRelative = DEV_FALLBACK_DLLS[appId]
    if (devRelative) {
      const candidate = path.resolve(app.getAppPath(), devRelative)
      if (existsSync(candidate)) return candidate
    }

    throw new Error(`微应用 "${appId}" 未安装或未声明可用的原生模块`)
  }

  function load(appId: string): Promise<ModuleFacade> {
    const cached = modules.get(appId)
    if (cached) return cached

    const loading = loadOnce(appId).catch((error: unknown) => {
      modules.delete(appId)
      throw error
    })

    modules.set(appId, loading)
    return loading
  }

  async function loadOnce(appId: string): Promise<ModuleFacade> {
    const dllPath = resolveDllPath(appId)
    const rawExports = getDotnetLoader().require(dllPath)
    const facade = resolveModuleFacade(rawExports, appId)

    const raw = facade.init(JSON.stringify({ __context: { dataDir: userData } }))
    const initialized = JSON.parse(raw) as { ok?: boolean; error?: { message?: string } }
    if (initialized.ok !== true) {
      throw new Error(initialized.error?.message ?? `${appId} 原生模块初始化失败`)
    }

    return facade
  }

  return {
    async invoke(appId, method, payloadJson, connectionId) {
      const matched = METHOD_PATTERN.exec(method)
      if (!matched) throw new Error(`非法的方法名: ${method}`)

      const [, namespace] = matched
      if (!ALLOWED_NAMESPACES.has(namespace)) {
        throw new Error(`禁止渲染进程调用受保护命名空间: ${namespace}`)
      }

      const facade = await load(appId)
      const context = { connectionId, dataDir: userData }
      const finalPayload = mergeContext(payloadJson, context)

      const result: unknown = await facade.invoke(method, finalPayload)
      if (typeof result !== 'string') throw new Error(`${appId}.${method} 未返回 JSON 字符串`)

      return result
    },

    releaseConnection(connectionId) {
      const contextJson = JSON.stringify({
        __context: { connectionId, dataDir: userData },
      })

      for (const loading of modules.values()) {
        void loading
          .then((facade) => facade.release(contextJson))
          .catch(() => undefined)
      }
    },
  }
}

function mergeContext(payloadJson: string, context: Record<string, string>): string {
  const parsed: unknown = payloadJson ? JSON.parse(payloadJson) : {}
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    throw new Error('原生模块调用载荷必须是 JSON 对象')
  }
  return JSON.stringify({ ...(parsed as Record<string, unknown>), __context: context })
}

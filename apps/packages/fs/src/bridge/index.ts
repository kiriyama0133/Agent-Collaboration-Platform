import type { DesktopWindowControls, SettingsBridge, ShellTransport } from '@agent/platform'
import type { FileSystem } from '../contract'
import { FileSystemError } from '../errors'
import type { FileSystemBackend } from '../provider'
import {
  isFileSystemErrorCode,
  type FsRequest,
  type FsResult,
  type FsScope,
  type FsTransport,
  type ProjectTransport,
} from './protocol'

export type { FsFailure, FsRequest, FsResult, FsScope, FsTransport, ProjectRequest, ProjectResult } from './protocol'
export type { DesktopWindowControls }
/** preload 注入的桥。键名与 `@agent/platform` 的 `DESKTOP_BRIDGE_KEY` 必须一致 */
export interface AgentBridge {
  /** 主进程没接文件系统时可以为空，渲染侧据此给出明确的失败原因，而不是静默退回 OPFS */
  fs?: FsTransport
  /** 项目清单（sqlite）。为空时说明桌面壳版本过旧，前端会退回 projects.json */
  projects?: ProjectTransport
  /** 无边框窗口的窗口控制；没有它就不渲染自绘标题栏 */
  window?: DesktopWindowControls
  /** 本机命令执行（cmd/powershell/ssh）。没有它就不上报命令工具，模型看不到不存在的能力 */
  shell?: ShellTransport
  /** 命令执行的边界设置；也没有平台名判断——有没有这条通道，就决定了要不要显示高级选项 */
  settings?: SettingsBridge
}

declare global {
  interface Window {
    agentBridge?: AgentBridge
  }
}

/**
 * 把 IPC 传输层适配成 `FileSystem`。虚拟路径原样过桥，路径解析与沙箱全在主进程，
 * 渲染进程拿不到真实磁盘路径——这里不允许出现任何 `node:path` 的知识。
 */
function bridgeFileSystem(transport: FsTransport, scope: FsScope): FileSystem {
  async function call<T>(request: FsRequest): Promise<T> {
    const result: FsResult = await transport(request)

    if (!result.ok) {
      const { code, message } = result.error
      throw new FileSystemError(isFileSystemErrorCode(code) ? code : 'unknown', message)
    }

    return result.value as T
  }

  return {
    readdir: (path) => call({ scope, method: 'readdir', path }),
    readdirEntries: (path) => call({ scope, method: 'readdirEntries', path }),
    isDir: (path) => call({ scope, method: 'isDir', path }),
    exists: (path) => call({ scope, method: 'exists', path }),
    readText: (path) => call({ scope, method: 'readText', path }),
    writeText: (path, content) => call({ scope, method: 'writeText', path, content }),
    mkdir: (path) => call({ scope, method: 'mkdir', path }),
    rename: (from, to) => call({ scope, method: 'rename', from, to }),
    unlink: (path) => call({ scope, method: 'unlink', path }),
    rmdir: (path) => call({ scope, method: 'rmdir', path }),
  }
}

/** 桌面后端：应用根与项目根都走同一条桥，作用域由请求携带，主进程决定落到哪片目录 */
export function createBridgeBackend(transport: FsTransport): FileSystemBackend {
  return {
    app: async () => bridgeFileSystem(transport, { kind: 'app' }),
    project: async (id) => bridgeFileSystem(transport, { kind: 'project', id }),
  }
}

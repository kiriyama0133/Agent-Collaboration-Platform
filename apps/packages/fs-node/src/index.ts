/**
 * `@agent/fs-node` — 桌面端（Electron 主进程）的文件系统后端。
 *
 * 只跑在主进程：`node:fs` 不能在渲染进程里解析。渲染进程通过 preload 暴露的桥
 * 调用 `handleFsRequest`，用的是 `@agent/fs` 的 `FileSystem` 契约，业务代码感知不到平台。
 *
 * 主进程接线（不需要本包引入 electron）：
 *
 * ```ts
 * import { join } from 'node:path'
 * import { app, ipcMain } from 'electron'
 * import { createNodeBackend, handleFsRequest } from '@agent/fs-node'
 *
 * const backend = await createNodeBackend({
 *   appRoot: join(app.getPath('userData'), 'workspace'),
 *   // 项目 = 用户选的文件夹，路径从 sqlite 查
 *   resolveProject: (id) => projectRepository.findDirectory(id),
 * })
 * ipcMain.handle('agent:fs', (_event, request) => handleFsRequest(backend, request))
 * ```
 *
 * preload：
 *
 * ```ts
 * import { contextBridge, ipcRenderer } from 'electron'
 * contextBridge.exposeInMainWorld('agentBridge', {
 *   fs: (request) => ipcRenderer.invoke('agent:fs', request),
 * })
 * ```
 */
export { createNodeBackend, type NodeBackendOptions, type ProjectDirectoryResolver } from './backend'
export { createNodeFileSystem } from './file-system'
export { handleFsRequest } from './handler'
export { resolveInside, rootPath } from './paths'
export { errnoOf, isMissing, toNodeFileSystemError } from './errors'
export { handleShellRequest } from './shell/handler'
export { ShellError } from './shell/errors'
export { createShellRunner, type ShellRunner, type ShellRunnerOptions } from './shell/runner'
export type {
  AgentProject,
  FileEntry,
  FileSystem,
  FileSystemBackend,
  FsRequest,
  FsResult,
  ProjectRequest,
  ProjectResult,
} from './client'

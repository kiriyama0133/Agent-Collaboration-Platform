import type { FileSystem } from './contract'
import { FileSystemError } from './errors'

/**
 * 组合根：应用启动时（或 remote 被联邦加载时）注册一次具体实现。
 *
 * 之所以只在这里做一个可替换点，是为了让渲染进程里没有任何 `if (isElectron)`——
 * 平台差异在这一行收敛，业务代码永远只面对 `FileSystem`。
 *
 * 两个入口必须分开：`app()` 是项目清单所在的那一层（web 是 OPFS 应用根，
 * desktop 是应用数据目录），`project()` 才是用户真正在编辑的文件根。
 */
export interface FileSystemBackend {
  app(): Promise<FileSystem>
  project(projectId: string): Promise<FileSystem>
}

let createBackend: (() => Promise<FileSystemBackend>) | null = null
let backendPending: Promise<FileSystemBackend> | null = null
let appPending: Promise<FileSystem> | null = null
let activeProjectId: string | null = null
let projectPending: Promise<FileSystem> | null = null

export function registerFileSystem(create: () => Promise<FileSystemBackend>): void {
  createBackend = create
  backendPending = null
  appPending = null
  activeProjectId = null
  projectPending = null
}

/** 应用根：projects.json 与项目目录都挂在这一层，只在项目管理时用 */
export async function getAppFileSystem(): Promise<FileSystem> {
  const backend = await getBackend()
  appPending ??= backend.app()
  return appPending
}

/**
 * 切换当前项目。文件根按项目隔离，这是唯一能让 `getFileSystem()` 指向另一片存储的入口。
 * 切换后丢掉上一个项目的实例——同一时刻只可能有一个项目在用。
 */
export function activateProject(projectId: string): void {
  if (projectId === activeProjectId) return
  activeProjectId = projectId
  projectPending = null
}

export function activeProject(): string | null {
  return activeProjectId
}

/** 当前项目的文件根。工具、文件树、编辑器都只用这一个入口。 */
export async function getFileSystem(): Promise<FileSystem> {
  if (!activeProjectId) {
    throw new FileSystemError('no_active_project', '尚未打开任何项目：先调 activateProject()')
  }

  const backend = await getBackend()
  projectPending ??= backend.project(activeProjectId)
  return projectPending
}

async function getBackend(): Promise<FileSystemBackend> {
  if (!createBackend) throw notRegistered()

  // 失败的 promise 留在缓存里会让之后每次调用都立刻失败，清掉才能重试
  backendPending ??= createBackend().catch((error: unknown) => {
    backendPending = null
    throw error
  })

  return backendPending
}

function notRegistered(): FileSystemError {
  return new FileSystemError('storage_unavailable', '文件系统尚未注册：启动时需要先 registerFileSystem()')
}

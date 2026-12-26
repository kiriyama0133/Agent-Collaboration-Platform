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

interface FileSystemProviderState {
  createBackend: (() => Promise<FileSystemBackend>) | null
  backendPending: Promise<FileSystemBackend> | null
  appPending: Promise<FileSystem> | null
  activeProjectId: string | null
  projectPending: Promise<FileSystem> | null
}

const PROVIDER_STATE_KEY = Symbol.for('@agent/fs/provider-state')

function getState(): FileSystemProviderState {
  const host = globalThis as Record<PropertyKey, unknown>
  let state = host[PROVIDER_STATE_KEY] as FileSystemProviderState | undefined
  if (!state) {
    state = {
      createBackend: null,
      backendPending: null,
      appPending: null,
      activeProjectId: null,
      projectPending: null,
    }
    host[PROVIDER_STATE_KEY] = state
  }
  return state
}

export function registerFileSystem(create: () => Promise<FileSystemBackend>): void {
  const state = getState()
  state.createBackend = create
  state.backendPending = null
  state.appPending = null
  // 保留已激活的 activeProjectId（微前端多入口/热重载重复执行 bootstrap 时不丢失当前打开项目）
  state.projectPending = null
}

/** 应用根：projects.json 与项目目录都挂在这一层，只在项目管理时用 */
export async function getAppFileSystem(): Promise<FileSystem> {
  const state = getState()
  const backend = await getBackend()
  state.appPending ??= backend.app()
  return state.appPending
}

/**
 * 切换当前项目。文件根按项目隔离，这是唯一能让 `getFileSystem()` 指向另一片存储的入口。
 * 切换后丢掉上一个项目的实例——同一时刻只可能有一个项目在用。
 */
export function activateProject(projectId: string): void {
  const state = getState()
  if (projectId === state.activeProjectId) return
  state.activeProjectId = projectId
  state.projectPending = null
}

export function activeProject(): string | null {
  return getState().activeProjectId
}

/** 当前项目的文件根。工具、文件树、编辑器都只用这一个入口。 */
export async function getFileSystem(): Promise<FileSystem> {
  const state = getState()
  if (!state.activeProjectId) {
    throw new FileSystemError('no_active_project', '尚未打开任何项目：先调 activateProject()')
  }

  const backend = await getBackend()
  state.projectPending ??= backend.project(state.activeProjectId)
  return state.projectPending
}

async function getBackend(): Promise<FileSystemBackend> {
  const state = getState()
  if (!state.createBackend) throw notRegistered()

  // 失败的 promise 留在缓存里会让之后每次调用都立刻失败，清掉才能重试
  state.backendPending ??= state.createBackend().catch((error: unknown) => {
    state.backendPending = null
    throw error
  })

  return state.backendPending
}

function notRegistered(): FileSystemError {
  return new FileSystemError('storage_unavailable', '文件系统尚未注册：启动时需要先 registerFileSystem()')
}

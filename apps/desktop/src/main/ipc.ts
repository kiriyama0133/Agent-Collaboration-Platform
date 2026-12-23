import { BrowserWindow, ipcMain, type WebContents } from 'electron'
import type { FileSystemBackend } from '@agent/fs'
import type { FsRequest, ProjectRequest, ProjectResult } from '@agent/fs/bridge'
import { handleFsRequest, handleShellRequest, type ShellRunner } from '@agent/fs-node'
import {
  NATIVE_CHANNELS,
  STORE_CHANNELS,
  type AppSettings,
  type DatabaseConfig,
  type DesignCanvasManifest,
  type DesignStorageBridge,
  type ShellRequest,
  type StoreQueryRequest,
} from '@agent/platform'
import type { DatabaseHost } from './database'
import type { NativeModuleHost } from './nativeModules'
import type { PluginManager } from './plugins'
import type { RemoteAppManager } from './remoteApps'
import type { SettingsStore } from './settings'
import type { AppStoreHost } from './store'

/**
 * 渲染进程不能碰的库：`maf` 归进程内模块，`agent` 是宿主自己的 agent.db。
 * 微应用只能在自己的 `<appId>.db` 上执行 SQL。
 */
const RESERVED_STORE_IDS = new Set(['maf', 'agent', 'chat', 'agent_sessions'])

/**
 * IPC 面：文件系统、项目清单、命令执行、窗口控制、设置、插件管理、OpenPencil 画布存储、
 * 进程内原生模块、通用数据库九条通道。所有通道都由 preload 的 `agentBridge` 调用，
 * 渲染进程拿不到 ipcRenderer 本身。
 */
export function registerIpcHandlers(
  backend: FileSystemBackend,
  shell: ShellRunner,
  handleProject: (request: ProjectRequest) => Promise<ProjectResult>,
  settings: SettingsStore,
  plugins: PluginManager,
  design: DesignStorageBridge,
  remoteApps: RemoteAppManager,
  native: NativeModuleHost,
  store: AppStoreHost,
  database: DatabaseHost
): void {
  ipcMain.handle('agent:fs', (_event, request: FsRequest) => handleFsRequest(backend, request))
  ipcMain.handle('agent:shell', (_event, request: ShellRequest) => handleShellRequest(shell, request))
  ipcMain.handle('agent:projects', (_event, request: ProjectRequest) => handleProject(request))

  // 主进程里那份缓存就是权威，这里读到的永远是夹好范围的值
  ipcMain.handle('agent:settings:get', () => settings.current())
  ipcMain.handle('agent:settings:update', (_event, patch: Partial<AppSettings>) => settings.update(patch))

  // 外部数据库连接状态与连通性探测（支持 PostgreSQL + pgvector）
  ipcMain.handle('agent:database:status', () => database.getStatus())
  ipcMain.handle('agent:database:test', (_event, override?: Partial<DatabaseConfig>) =>
    database.test(override)
  )
  ipcMain.handle('agent:database:reconnect', () => database.reconnect())

  // 自有工具插件安装 / 卸载 / 启停 / 配置持久化（SQLite + Drizzle ORM）
  ipcMain.handle('agent:plugins:list', () => plugins.list())
  ipcMain.handle('agent:plugins:install', (_event, sourcePath: string) =>
    plugins.installFromPath(sourcePath)
  )
  ipcMain.handle('agent:plugins:uninstall', (_event, pluginId: string) =>
    plugins.uninstall(pluginId)
  )
  ipcMain.handle('agent:plugins:set-enabled', (_event, pluginId: string, enabled: boolean) =>
    plugins.setEnabled(pluginId, enabled)
  )
  ipcMain.handle(
    'agent:plugins:update-config',
    (_event, pluginId: string, config: Record<string, string | number | boolean>) =>
      plugins.updateConfig(pluginId, config)
  )
  ipcMain.handle('agent:plugins:read-skill', (_event, pluginId: string, skillName: string) =>
    plugins.readSkill(pluginId, skillName)
  )
  ipcMain.handle(
    'agent:plugins:invoke-tool',
    (_event, pluginId: string, toolName: string, args: Record<string, unknown>, workspaceDir?: string) =>
      plugins.invokeTool(pluginId, toolName, args, workspaceDir)
  )
  ipcMain.handle('agent:plugins:read-script', (_event, pluginId: string, relativePath: string) =>
    plugins.readScript(pluginId, relativePath)
  )

  // OpenPencil 画布原生磁盘持久化（<userData>/openpencil-canvases/*.fig）
  ipcMain.handle('agent:design:load-manifest', () => design.loadManifest())
  ipcMain.handle('agent:design:save-manifest', (_event, manifest: DesignCanvasManifest) =>
    design.saveManifest(manifest)
  )

  // 动态扩展微应用安装 / OTA 升级 / 回滚 / README / 受控原生权限通道
  ipcMain.handle('agent:remote-apps:list', () => remoteApps.list())
  ipcMain.handle('agent:remote-apps:install', (_event, sourcePath: string) =>
    remoteApps.installFromPath(sourcePath)
  )
  ipcMain.handle(
    'agent:remote-apps:install-url',
    (_event, downloadUrl: string, expectedSha256?: string) =>
      remoteApps.installFromUrl(downloadUrl, expectedSha256)
  )
  ipcMain.handle('agent:remote-apps:rollback', (_event, appId: string) =>
    remoteApps.rollback(appId)
  )
  ipcMain.handle('agent:remote-apps:set-enabled', (_event, appId: string, enabled: boolean) =>
    remoteApps.setEnabled(appId, enabled)
  )
  ipcMain.handle('agent:remote-apps:uninstall', (_event, appId: string) =>
    remoteApps.uninstall(appId)
  )
  ipcMain.handle('agent:remote-apps:read-readme', (_event, appId: string) =>
    remoteApps.readReadme(appId)
  )
  ipcMain.handle('agent:remote-apps:check-updates', (_event, registryUrl: string) =>
    remoteApps.checkUpdates(registryUrl)
  )
  ipcMain.handle(
    'agent:remote-apps:read-private',
    (_event, appId: string, relativePath: string) =>
      remoteApps.readPrivateFile(appId, relativePath)
  )
  ipcMain.handle(
    'agent:remote-apps:write-private',
    (_event, appId: string, relativePath: string, content: string) =>
      remoteApps.writePrivateFile(appId, relativePath, content)
  )
  ipcMain.handle(
    'agent:remote-apps:pick-path',
    (
      _event,
      appId: string,
      options?: {
        kind?: 'file' | 'directory'
        title?: string
        filters?: Array<{ name: string; extensions: string[] }>
      }
    ) => remoteApps.pickPath(appId, options)
  )
  ipcMain.handle('agent:remote-apps:open-external', (_event, appId: string, url: string) =>
    remoteApps.openExternal(appId, url)
  )
  ipcMain.handle('agent:design:read-fig', (_event, canvasId: string) => design.readFig(canvasId))
  ipcMain.handle('agent:design:write-fig', (_event, canvasId: string, bytes: Uint8Array) =>
    design.writeFig(canvasId, bytes)
  )
  ipcMain.handle('agent:design:delete-fig', (_event, canvasId: string) => design.deleteFig(canvasId))

  // 进程内原生模块：模块 id + 方法名 + JSON 载荷。宿主只转发，
  // 连接 id 与数据目录由这里补上——渲染进程自报的话，工具声明和流就能被别的应用认领
  ipcMain.handle(
    NATIVE_CHANNELS.invoke,
    (event, moduleId: string, method: string, payloadJson: string) =>
      native.invoke(moduleId, method, payloadJson, connectionIdOf(event.sender))
  )

  ipcMain.handle(STORE_CHANNELS.query, (_event, appId: string, request: StoreQueryRequest) =>
    claimStore(appId, store).query(appId, request)
  )
  ipcMain.handle(STORE_CHANNELS.batch, (_event, appId: string, items: StoreQueryRequest[]) =>
    claimStore(appId, store).batch(appId, items)
  )
  ipcMain.handle(STORE_CHANNELS.migrate, (_event, appId: string, statements: string[]) =>
    claimStore(appId, store).migrate(appId, statements)
  )

  ipcMain.on('agent:window:minimize', (event) => windowOf(event.sender.id)?.minimize())
  ipcMain.on('agent:window:toggle-maximize', (event) => {
    const window = windowOf(event.sender.id)
    if (!window) return

    if (window.isMaximized()) window.unmaximize()
    else window.maximize()
  })
  ipcMain.on('agent:window:close', (event) => windowOf(event.sender.id)?.close())

  ipcMain.handle('agent:window:state', (event) => ({ maximized: windowOf(event.sender.id)?.isMaximized() ?? false }))
}

/** 一个窗口一个连接：工具声明与事件流都挂在这上面 */
function connectionIdOf(sender: WebContents): string {
  return `wc:${sender.id}`
}

function windowOf(webContentsId: number): BrowserWindow | null {
  return BrowserWindow.getAllWindows().find((window) => window.webContents.id === webContentsId) ?? null
}

/**
 * 保留库只给主进程内部用。拒绝时返回一个拒绝一切的门面，而不是抛异常——
 * 渲染进程拿到的是正常的 `StoreResult` 信封，错误路径统一。
 */
function claimStore(appId: string, store: AppStoreHost): AppStoreHost {
  if (!RESERVED_STORE_IDS.has(appId)) return store

  const denied = async () => ({
    ok: false as const,
    error: { code: 'store_forbidden', message: `库 "${appId}" 不开放给渲染进程` },
  })

  return { query: denied, batch: denied, migrate: denied, closeAll: () => undefined }
}

/** 最大化状态只有主进程知道，变了就推给渲染进程，标题栏的图标才能跟着换 */
export function trackWindowState(window: BrowserWindow): void {
  const notify = (maximized: boolean) => window.webContents.send('agent:window:state-changed', { maximized })

  window.on('maximize', () => notify(true))
  window.on('unmaximize', () => notify(false))
}

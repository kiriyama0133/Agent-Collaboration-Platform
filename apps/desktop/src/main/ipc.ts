import { BrowserWindow, ipcMain } from 'electron'
import type { FileSystemBackend } from '@agent/fs'
import type { FsRequest, ProjectRequest, ProjectResult } from '@agent/fs/bridge'
import { handleFsRequest, handleShellRequest, type ShellRunner } from '@agent/fs-node'
import type {
  AppSettings,
  DesignCanvasManifest,
  DesignStorageBridge,
  ShellRequest,
} from '@agent/platform'
import type { PluginManager } from './plugins'
import type { RemoteAppManager } from './remoteApps'
import type { SettingsStore } from './settings'

/**
 * IPC 面：文件系统、项目清单、命令执行、窗口控制、设置、插件管理、OpenPencil 画布存储七条通道。
 * 所有通道都由 preload 的 `agentBridge` 调用，渲染进程拿不到 ipcRenderer 本身。
 */
export function registerIpcHandlers(
  backend: FileSystemBackend,
  shell: ShellRunner,
  handleProject: (request: ProjectRequest) => Promise<ProjectResult>,
  settings: SettingsStore,
  plugins: PluginManager,
  design: DesignStorageBridge,
  remoteApps: RemoteAppManager
): void {
  ipcMain.handle('agent:fs', (_event, request: FsRequest) => handleFsRequest(backend, request))
  ipcMain.handle('agent:shell', (_event, request: ShellRequest) => handleShellRequest(shell, request))
  ipcMain.handle('agent:projects', (_event, request: ProjectRequest) => handleProject(request))

  // 主进程里那份缓存就是权威，这里读到的永远是夹好范围的值
  ipcMain.handle('agent:settings:get', () => settings.current())
  ipcMain.handle('agent:settings:update', (_event, patch: Partial<AppSettings>) => settings.update(patch))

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

function windowOf(webContentsId: number): BrowserWindow | null {
  return BrowserWindow.getAllWindows().find((window) => window.webContents.id === webContentsId) ?? null
}

/** 最大化状态只有主进程知道，变了就推给渲染进程，标题栏的图标才能跟着换 */
export function trackWindowState(window: BrowserWindow): void {
  const notify = (maximized: boolean) => window.webContents.send('agent:window:state-changed', { maximized })

  window.on('maximize', () => notify(true))
  window.on('unmaximize', () => notify(false))
}

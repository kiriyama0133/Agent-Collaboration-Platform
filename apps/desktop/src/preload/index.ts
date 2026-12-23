import { contextBridge, ipcRenderer, webUtils, type IpcRendererEvent } from 'electron'
import {
  DESKTOP_BRIDGE_KEY,
  HOST_CLAIM_BRIDGE_KEY,
  NATIVE_CHANNELS,
  STORE_CHANNELS,
  type AppSettings,
  type DatabaseBridge,
  type DatabaseConfig,
  type DatabaseConnectionStatus,
  type DesignCanvasManifest,
  type DesignStorageBridge,
  type DesktopPlatform,
  type HostPrivilegedBridge,
  type InstalledToolPluginDto,
  type PluginInstallResult,
  type PluginToolInvokeResult,
  type PluginsBridge,
  type RemoteAppsBridge,
  type ShellOutputEvent,
  type ShellRequest,
  type ShellTransport,
  type StoreQueryRequest,
} from '@agent/platform'
import type { FsRequest, ProjectRequest } from '@agent/fs/bridge'

const shell: ShellTransport = (request: ShellRequest) => ipcRenderer.invoke('agent:shell', request)

shell.onOutput = (listener: (event: ShellOutputEvent) => void) => {
  const handler = (_event: IpcRendererEvent, payload: ShellOutputEvent) => listener(payload)
  ipcRenderer.on('agent:shell:output', handler)
  return () => {
    ipcRenderer.off('agent:shell:output', handler)
  }
}

const plugins: PluginsBridge = {
  list: (): Promise<InstalledToolPluginDto[]> => ipcRenderer.invoke('agent:plugins:list'),
  installFromPath: (sourcePath: string): Promise<PluginInstallResult> =>
    ipcRenderer.invoke('agent:plugins:install', sourcePath),
  uninstall: (pluginId: string): Promise<boolean> =>
    ipcRenderer.invoke('agent:plugins:uninstall', pluginId),
  setEnabled: (pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null> =>
    ipcRenderer.invoke('agent:plugins:set-enabled', pluginId, enabled),
  updateConfig: (
    pluginId: string,
    config: Record<string, string | number | boolean>
  ): Promise<InstalledToolPluginDto | null> =>
    ipcRenderer.invoke('agent:plugins:update-config', pluginId, config),
  readSkill: (pluginId: string, skillName: string): Promise<string | null> =>
    ipcRenderer.invoke('agent:plugins:read-skill', pluginId, skillName),
  readScript: (pluginId: string, relativePath: string): Promise<string | null> =>
    ipcRenderer.invoke('agent:plugins:read-script', pluginId, relativePath),
  getPathForFile: (file: File): string => webUtils.getPathForFile(file),
}

const design: DesignStorageBridge = {
  loadManifest: (): Promise<DesignCanvasManifest | null> =>
    ipcRenderer.invoke('agent:design:load-manifest'),
  saveManifest: (manifest: DesignCanvasManifest): Promise<void> =>
    ipcRenderer.invoke('agent:design:save-manifest', manifest),
  readFig: (canvasId: string): Promise<Uint8Array | null> =>
    ipcRenderer.invoke('agent:design:read-fig', canvasId),
  writeFig: (canvasId: string, bytes: Uint8Array): Promise<void> =>
    ipcRenderer.invoke('agent:design:write-fig', canvasId, bytes),
  deleteFig: (canvasId: string): Promise<void> =>
    ipcRenderer.invoke('agent:design:delete-fig', canvasId),
}

/** 仅包含目录管理，不含按 appId 归属的私有文件/弹窗/外链调用 */
const remoteApps: RemoteAppsBridge = {
  list: () => ipcRenderer.invoke('agent:remote-apps:list'),
  installFromPath: (sourcePath) => ipcRenderer.invoke('agent:remote-apps:install', sourcePath),
  installFromUrl: (downloadUrl, expectedSha256) =>
    ipcRenderer.invoke('agent:remote-apps:install-url', downloadUrl, expectedSha256),
  rollback: (appId) => ipcRenderer.invoke('agent:remote-apps:rollback', appId),
  setEnabled: (appId, enabled) =>
    ipcRenderer.invoke('agent:remote-apps:set-enabled', appId, enabled),
  uninstall: (appId) => ipcRenderer.invoke('agent:remote-apps:uninstall', appId),
  readReadme: (appId) => ipcRenderer.invoke('agent:remote-apps:read-readme', appId),
  checkUpdates: (registryUrl) => ipcRenderer.invoke('agent:remote-apps:check-updates', registryUrl),
  getPathForFile: (file: File) => webUtils.getPathForFile(file),
}

const database: DatabaseBridge = {
  getStatus: (): Promise<DatabaseConnectionStatus> => ipcRenderer.invoke('agent:database:status'),
  test: (override?: Partial<DatabaseConfig>): Promise<DatabaseConnectionStatus> =>
    ipcRenderer.invoke('agent:database:test', override),
  reconnect: (): Promise<DatabaseConnectionStatus> =>
    ipcRenderer.invoke('agent:database:reconnect'),
  onStatusChange: (listener: (status: DatabaseConnectionStatus) => void) => {
    const handler = (_event: IpcRendererEvent, status: DatabaseConnectionStatus) => listener(status)
    ipcRenderer.on('agent:database:status-changed', handler)
    return () => {
      ipcRenderer.off('agent:database:status-changed', handler)
    }
  },
}

const agentBridge = {
  fs: (request: FsRequest) => ipcRenderer.invoke('agent:fs', request),
  shell,
  projects: (request: ProjectRequest) => ipcRenderer.invoke('agent:projects', request),
  plugins,
  remoteApps,
  design,
  database,
  settings: {
    get: (): Promise<AppSettings> => ipcRenderer.invoke('agent:settings:get'),
    update: (patch: Partial<AppSettings>): Promise<AppSettings> =>
      ipcRenderer.invoke('agent:settings:update', patch),
  },
  window: {
    platform: process.platform as DesktopPlatform,
    minimize: () => ipcRenderer.send('agent:window:minimize'),
    toggleMaximize: () => ipcRenderer.send('agent:window:toggle-maximize'),
    close: () => ipcRenderer.send('agent:window:close'),
    getState: () => ipcRenderer.invoke('agent:window:state'),
    onStateChange: (listener: (state: { maximized: boolean }) => void) => {
      const handler = (_event: IpcRendererEvent, state: { maximized: boolean }) => listener(state)
      ipcRenderer.on('agent:window:state-changed', handler)
      return () => {
        ipcRenderer.off('agent:window:state-changed', handler)
      }
    },
  },
}

/** 跨应用敏感通道：仅允许 host-app 在同步启动期一次性认领，之后立即锁死 */
const privilegedBridge: HostPrivilegedBridge = {
  invokeNative: (appId: string, method: string, payloadJson: string): Promise<string> =>
    ipcRenderer.invoke(NATIVE_CHANNELS.invoke, appId, method, payloadJson),
  store: {
    query: (appId: string, request: StoreQueryRequest) =>
      ipcRenderer.invoke(STORE_CHANNELS.query, appId, request),
    batch: (appId: string, items: readonly StoreQueryRequest[]) =>
      ipcRenderer.invoke(STORE_CHANNELS.batch, appId, items),
    migrate: (appId: string, statements: readonly string[]) =>
      ipcRenderer.invoke(STORE_CHANNELS.migrate, appId, statements),
  },
  invokePluginTool: (
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult> =>
    ipcRenderer.invoke('agent:plugins:invoke-tool', pluginId, toolName, args, workspaceDir),
  remoteAppPrivate: {
    readPrivateFile: (appId, relativePath) =>
      ipcRenderer.invoke('agent:remote-apps:read-private', appId, relativePath),
    writePrivateFile: (appId, relativePath, content) =>
      ipcRenderer.invoke('agent:remote-apps:write-private', appId, relativePath, content),
    pickPath: (appId, options) => ipcRenderer.invoke('agent:remote-apps:pick-path', appId, options),
    openExternal: (appId, url) => ipcRenderer.invoke('agent:remote-apps:open-external', appId, url),
  },
}

let claimed = false
function claimOnce(): HostPrivilegedBridge {
  if (claimed) {
    throw new Error('HostPrivilegedBridge 已被宿主认领，禁止微应用二次获取')
  }
  claimed = true
  return privilegedBridge
}

if (process.contextIsolated) {
  contextBridge.exposeInMainWorld(DESKTOP_BRIDGE_KEY, agentBridge)
  contextBridge.exposeInMainWorld(HOST_CLAIM_BRIDGE_KEY, claimOnce)
} else {
  const win = window as unknown as Record<string, unknown>
  win[DESKTOP_BRIDGE_KEY] = agentBridge
  win[HOST_CLAIM_BRIDGE_KEY] = claimOnce
}

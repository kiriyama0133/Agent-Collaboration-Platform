import { contextBridge, ipcRenderer, webUtils, type IpcRendererEvent } from 'electron'
import { electronAPI } from '@electron-toolkit/preload'
import type {
  AppSettings,
  DesignCanvasManifest,
  DesignStorageBridge,
  DesktopPlatform,
  InstalledToolPluginDto,
  PluginInstallResult,
  PluginToolInvokeResult,
  PluginsBridge,
  RemoteAppsBridge,
  ShellOutputEvent,
  ShellRequest,
  ShellTransport,
} from '@agent/platform'
import type { FsRequest, ProjectRequest } from '@agent/fs/bridge'

/**
 * 渲染进程唯一的能力入口。五条通道各自对应主进程的一条 IPC，
 * 这里不暴露 ipcRenderer 本身——那等于把整台机器的调用权交给页面。
 */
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
  invokeTool: (
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult> =>
    ipcRenderer.invoke('agent:plugins:invoke-tool', pluginId, toolName, args, workspaceDir),
  readScript: (pluginId: string, relativePath: string): Promise<string | null> =>
    ipcRenderer.invoke('agent:plugins:read-script', pluginId, relativePath),
  resolveLocalPath: async (file: File): Promise<string | null> => {
    const path = webUtils.getPathForFile(file)
    return path ? path : null
  },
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

const remoteApps: RemoteAppsBridge = {
  list: () => ipcRenderer.invoke('agent:remote-apps:list'),
  installFromPath: (sourcePath) => ipcRenderer.invoke('agent:remote-apps:install', sourcePath),
  installFromUrl: (downloadUrl, expectedSha256) =>
    ipcRenderer.invoke('agent:remote-apps:install-url', downloadUrl, expectedSha256),
  rollback: (appId) => ipcRenderer.invoke('agent:remote-apps:rollback', appId),
  setEnabled: (appId, enabled) => ipcRenderer.invoke('agent:remote-apps:set-enabled', appId, enabled),
  uninstall: (appId) => ipcRenderer.invoke('agent:remote-apps:uninstall', appId),
  readReadme: (appId) => ipcRenderer.invoke('agent:remote-apps:read-readme', appId),
  checkUpdates: (registryUrl) => ipcRenderer.invoke('agent:remote-apps:check-updates', registryUrl),
  readPrivateFile: (appId, relativePath) =>
    ipcRenderer.invoke('agent:remote-apps:read-private', appId, relativePath),
  writePrivateFile: (appId, relativePath, content) =>
    ipcRenderer.invoke('agent:remote-apps:write-private', appId, relativePath, content),
  pickPath: (appId, options) => ipcRenderer.invoke('agent:remote-apps:pick-path', appId, options),
  openExternal: (appId, url) => ipcRenderer.invoke('agent:remote-apps:open-external', appId, url),
  resolveLocalPath: async (file: File): Promise<string | null> => {
    const path = webUtils.getPathForFile(file)
    return path ? path : null
  },
}

const agentBridge = {
  fs: (request: FsRequest) => ipcRenderer.invoke('agent:fs', request),
  shell,
  projects: (request: ProjectRequest) => ipcRenderer.invoke('agent:projects', request),
  plugins,
  remoteApps,
  design,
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
    }
  }
}

if (process.contextIsolated) {
  try {
    contextBridge.exposeInMainWorld('agentBridge', agentBridge)
    contextBridge.exposeInMainWorld('electron', electronAPI)
  } catch (error) {
    console.error(error)
  }
} else {
  // @ts-ignore (define in dts)
  window.agentBridge = agentBridge
  // @ts-ignore (define in dts)
  window.electron = electronAPI
}

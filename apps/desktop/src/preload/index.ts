import { contextBridge, ipcRenderer, type IpcRendererEvent } from 'electron'
import { electronAPI } from '@electron-toolkit/preload'
import type {
  AppSettings,
  DesktopPlatform,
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

const agentBridge = {
  fs: (request: FsRequest) => ipcRenderer.invoke('agent:fs', request),
  shell,
  projects: (request: ProjectRequest) => ipcRenderer.invoke('agent:projects', request),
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

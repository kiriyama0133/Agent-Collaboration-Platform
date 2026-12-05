import { app, BrowserWindow } from 'electron'
import { electronApp, optimizer } from '@electron-toolkit/utils'
import { openDatabase } from './db'
import { createDesignStorage } from './design'
import { createFileSystemBackend, createShellBackend } from './file-system'
import { registerIpcHandlers, trackWindowState } from './ipc'
import { createPluginManager } from './plugins'
import { createProjectHandler } from './projects'
import { createRemoteAppManager } from './remoteApps'
import { openSettings } from './settings'
import {
  closeStaticServer,
  createMainWindow,
  ensureStaticServer,
  getStaticServerOrigin,
} from './window'

let mainWindow: BrowserWindow | null = null

async function openMainWindow(): Promise<void> {
  mainWindow = await createMainWindow()
  mainWindow.on('closed', () => {
    mainWindow = null
  })
}

async function bootstrap(): Promise<void> {
  electronApp.setAppUserModelId('com.agent.desktop')

  const db = openDatabase()

  // 必须在 runner 起来之前读库：内存里的初值是默认值，晚读一步会让第一条命令用错边界
  const settings = await openSettings(db)

  const backend = await createFileSystemBackend(db)
  const shell = createShellBackend(db, settings, (event) => {
    // 命令跑在别的窗口上也照推：渲染进程按 sessionId 自己筛
    mainWindow?.webContents.send('agent:shell:output', event)
  })

  const plugins = createPluginManager(db)
  const design = createDesignStorage()
  const remoteApps = createRemoteAppManager(db, getStaticServerOrigin, () => mainWindow)

  // dev 与生产均启动本地回环静态服务，支持 Overlay 提供 <userData>/apps/ 中的动态微应用
  await ensureStaticServer({ resolveRemoteDir: remoteApps.resolveRemoteDir })

  registerIpcHandlers(
    backend,
    shell,
    createProjectHandler(db, () => mainWindow),
    settings,
    plugins,
    design,
    remoteApps
  )

  app.on('browser-window-created', (_, window) => {
    optimizer.watchWindowShortcuts(window)
    trackWindowState(window)
  })

  await openMainWindow()

  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) void openMainWindow()
  })
}

app.whenReady().then(bootstrap, (error: unknown) => {
  console.error('Failed to start the desktop shell', error)
})

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit()
})

app.on('will-quit', () => {
  void closeStaticServer()
})

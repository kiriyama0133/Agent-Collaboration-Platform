import { app, BrowserWindow } from 'electron'
import { electronApp, optimizer } from '@electron-toolkit/utils'
import { openDatabase } from './db'
import { createDatabaseHost, type DatabaseHost } from './database'
import { createDesignStorage } from './design'
import { createFileSystemBackend, createShellBackend } from './file-system'
import { registerIpcHandlers, trackWindowState } from './ipc'
import { createPluginManager, type PluginManager } from './plugins'
import { createProjectHandler } from './projects'
import { createRemoteAppManager } from './remoteApps'
import { openSettings } from './settings'
import { createAppStoreHost } from './store'
import { createNativeModuleHost } from './nativeModules'
import {
  closeStaticServer,
  createMainWindow,
  ensureStaticServer,
  getStaticServerOrigin,
} from './window'

let mainWindow: BrowserWindow | null = null
let storeHost: ReturnType<typeof createAppStoreHost> | null = null
let pluginManager: PluginManager | null = null
let databaseHost: DatabaseHost | null = null

async function openMainWindow(): Promise<void> {
  mainWindow = await createMainWindow()
  mainWindow.on('closed', () => {
    mainWindow = null
  })
}

async function bootstrap(): Promise<void> {
  electronApp.setAppUserModelId('com.agent.desktop')

  const db = openDatabase()
  const settings = await openSettings(db)
  const backend = await createFileSystemBackend(db)
  const shell = createShellBackend(db, settings, (event) => {
    mainWindow?.webContents.send('agent:shell:output', event)
  })

  const plugins = createPluginManager(db)
  pluginManager = plugins

  const design = createDesignStorage()
  const remoteApps = createRemoteAppManager(db, getStaticServerOrigin, () => mainWindow)

  const userData = app.getPath('userData')
  const store = createAppStoreHost(userData)
  storeHost = store

  const native = createNativeModuleHost(userData, remoteApps.resolveNativeModule)
  const database = createDatabaseHost(settings, (status) => {
    mainWindow?.webContents.send('agent:database:status-changed', status)
  })
  databaseHost = database

  await ensureStaticServer({ resolveRemoteDir: remoteApps.resolveRemoteDir })

  registerIpcHandlers(
    backend,
    shell,
    createProjectHandler(db, () => mainWindow),
    settings,
    plugins,
    design,
    remoteApps,
    native,
    store,
    database
  )

  app.on('browser-window-created', (_, window) => {
    optimizer.watchWindowShortcuts(window)
    trackWindowState(window)
  })

  app.on('web-contents-created', (_, contents) => {
    const connectionId = `wc:${contents.id}`
    contents.once('destroyed', () => native.releaseConnection(connectionId))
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
  databaseHost?.dispose()
  pluginManager?.disposeAll()
  storeHost?.closeAll()
  void closeStaticServer()
})

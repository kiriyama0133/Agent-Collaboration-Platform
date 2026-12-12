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
import { createAppStoreHost } from './store'
import { createNativeModuleHost } from './nativeModules'
import {
  closeStaticServer,
  createMainWindow,
  ensureStaticServer,
  getStaticServerOrigin,
} from './window'

let mainWindow: BrowserWindow | null = null
/** 退出钩子注册在 bootstrap 之外，句柄得挂在模块层 */
let storeHost: ReturnType<typeof createAppStoreHost> | null = null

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

  // 每个使用方一个库文件（`<userData>/stores/<appId>.db`）。宿主只执行 SQL：
  // maf 自己的 DDL 与微应用的 drizzle schema 都不经过这里定义
  const store = createAppStoreHost(app.getPath('userData'))
  storeHost = store

  // 进程内原生模块：按包名懒加载，第一次调用才会拉 .NET；库由模块自己在 userData 下开
  const native = createNativeModuleHost(app.getPath('userData'))

  // dev 与生产均启动本地回环静态服务，支持 Overlay 提供 <userData>/apps/ 中的动态微应用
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
    store
  )

  app.on('browser-window-created', (_, window) => {
    optimizer.watchWindowShortcuts(window)
    trackWindowState(window)
  })

  // 窗口没了就告诉模块：还在跑的回合没人接事件了，工具声明也失效了
  app.on('web-contents-created', (_, contents) => {
    contents.once('destroyed', () => native.releaseSender(contents))
  })

  // 窗口没了就告诉模块：还在跑的回合没人接事件了，工具声明也失效了
  app.on('web-contents-created', (_, contents) => {
    contents.once('destroyed', () => native.releaseSender(contents))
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
  storeHost?.closeAll()
  void closeStaticServer()
})

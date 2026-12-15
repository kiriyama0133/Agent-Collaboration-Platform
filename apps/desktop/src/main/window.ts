import { join } from 'node:path'
import { connect } from 'node:net'
import { BrowserWindow, shell } from 'electron'
import { is } from '@electron-toolkit/utils'
import appIcon from '../../resources/icon.png?asset'
import { startWebServer, type WebServer, type WebServerOptions } from './web-server'

/** 前端 dev server（host-app）；可用 AGENT_WEB_URL 覆盖，方便指向别的实例 */
const DEV_HOST_URL = 'http://localhost:3000'

/**
 * 基座 dev 端口：仅等待 host-app (3000) 与 remote-Tools (3003)，其余业务微应用均为动态安装。
 */
const DEV_PORTS = [3000, 3003]

const DEV_LOAD_ATTEMPTS = 40
const DEV_LOAD_DELAY_MS = 300
const DEV_PROBE_TIMEOUT_MS = 1_000

let staticServer: WebServer | null = null

export async function ensureStaticServer(options: WebServerOptions = {}): Promise<WebServer> {
  staticServer ??= await startWebServer(join(process.resourcesPath, 'web'), options)
  return staticServer
}

export function getStaticServerOrigin(): string {
  return staticServer?.origin ?? ''
}

/**
 * 窗口该加载哪个地址：dev 用 host 的 dev server，生产用本地静态服务提供打包产物
 * （resources/web 由 electron-builder 从基座应用的 dist 拼出来）。
 */
async function appUrl(): Promise<string> {
  const override = process.env['AGENT_WEB_URL']
  if (override) return override
  if (is.dev) return DEV_HOST_URL

  const server = await ensureStaticServer()
  return server.origin
}

/** 只在 dev 用：host 没起来就等一会儿再来，别让一个空白窗口变成启动失败 */
async function loadWithRetry(window: BrowserWindow, url: string, attempt = 1): Promise<void> {
  try {
    await window.loadURL(url)
  } catch (error) {
    if (attempt >= DEV_LOAD_ATTEMPTS) throw error

    await new Promise((resolve) => setTimeout(resolve, DEV_LOAD_DELAY_MS))
    await loadWithRetry(window, url, attempt + 1)
  }
}

/** 端口上有没有人在听——只探 TCP，不关心它返什么状态码 */
function listening(port: number): Promise<boolean> {
  return new Promise((resolve) => {
    const socket = connect({ host: '127.0.0.1', port })
    const settle = (up: boolean): void => {
      socket.destroy()
      resolve(up)
    }

    socket.setTimeout(DEV_PROBE_TIMEOUT_MS, () => settle(false))
    socket.once('connect', () => settle(true))
    socket.once('error', () => settle(false))
  })
}

/** 等端口可用；等不到就返回 false，让调用方自己决定是致命还是可以硬着头皮上 */
async function waitForPort(port: number, attempt = 1): Promise<boolean> {
  if (await listening(port)) return true
  if (attempt >= DEV_LOAD_ATTEMPTS) return false

  await new Promise((resolve) => setTimeout(resolve, DEV_LOAD_DELAY_MS))
  return waitForPort(port, attempt + 1)
}

export async function createMainWindow(): Promise<BrowserWindow> {
  const window = new BrowserWindow({
    width: 1280,
    height: 820,
    minWidth: 960,
    minHeight: 640,
    icon: appIcon,
    show: false,
    // 无边框：标题栏与窗口按钮由前端自绘（design-system 的 TitleBar）
    frame: false,
    // macOS 保留系统 traffic lights，其他平台完全自绘
    titleBarStyle: 'hidden',
    trafficLightPosition: { x: 14, y: 12 },
    backgroundColor: '#fef7ff',
    webPreferences: {
      preload: join(__dirname, '../preload/index.js'),
      contextIsolation: true,
      sandbox: true,
    },
  })

  window.once('ready-to-show', () => window.show())

  window.webContents.setWindowOpenHandler(({ url }) => {
    void shell.openExternal(url)
    return { action: 'deny' }
  })

  const url = await appUrl()
  if (is.dev) {
    // 等不到不算致命：host 自己没起来由 loadURL 报错，remote 没起来由宿主的错误面板说明
    if (!process.env['AGENT_WEB_URL']) await Promise.all(DEV_PORTS.map((port) => waitForPort(port)))
    await loadWithRetry(window, url)
  } else {
    await window.loadURL(url)
  }

  return window
}

export async function closeStaticServer(): Promise<void> {
  await staticServer?.close()
  staticServer = null
}

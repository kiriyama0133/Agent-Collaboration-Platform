import { createReadStream } from 'node:fs'
import { stat } from 'node:fs/promises'
import { createServer } from 'node:http'
import type { IncomingMessage, ServerResponse } from 'node:http'
import { extname, join, sep } from 'node:path'

const CONTENT_TYPES: Record<string, string> = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.map': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.webp': 'image/webp',
  '.ico': 'image/x-icon',
  '.woff': 'font/woff',
  '.woff2': 'font/woff2',
  '.ttf': 'font/ttf',
  '.wasm': 'application/wasm',
  '.md': 'text/markdown; charset=utf-8',
}

export interface WebServer {
  readonly origin: string
  close(): Promise<void>
}

export interface WebServerOptions {
  /**
   * Overlay 路由钩子：支持 `/remotes/<appId>/@<releaseDir>/<subpath>` 与 `/remotes/<appId>/<subpath>`，
   * 返回 null 时回退到只读基座目录（`extraResources/web`）。
   */
  resolveRemoteDir?: (appId: string, releaseDir?: string) => string | null
}

/**
 * 本地回环静态服务：
 * - 生产包提供 host-app 与内置 remotes；
 * - 无论 dev 还是生产，均支持 Overlay 路由提供 `<userData>/apps/` 中动态安装与 OTA 升级的微应用。
 */
export async function startWebServer(
  root: string,
  options: WebServerOptions = {}
): Promise<WebServer> {
  const server = createServer((request, response) => {
    void serve(root, options, request, response)
  })

  await new Promise<void>((resolve, reject) => {
    server.once('error', reject)
    server.listen(0, '127.0.0.1', resolve)
  })

  const address = server.address()
  if (address === null || typeof address === 'string') {
    throw new Error('本地资源服务没有拿到监听端口')
  }

  return {
    origin: `http://127.0.0.1:${address.port}`,
    close: () => new Promise((resolve) => server.close(() => resolve())),
  }
}

async function serve(
  root: string,
  options: WebServerOptions,
  request: IncomingMessage,
  response: ServerResponse
): Promise<void> {
  if (request.method === 'OPTIONS') {
    response.writeHead(204, {
      'Access-Control-Allow-Origin': '*',
      'Access-Control-Allow-Methods': 'GET, HEAD, OPTIONS',
      'Access-Control-Allow-Headers': '*',
    })
    response.end()
    return
  }

  const rawUrl = request.url ?? '/'
  const resolved = resolveOverlayOrBase(root, options, rawUrl)
  const info = resolved ? await stat(resolved.file).catch(() => null) : null

  if (!resolved || !info?.isFile()) {
    response.writeHead(404, { 'Access-Control-Allow-Origin': '*' })
    response.end('Not found')
    return
  }

  const headers: Record<string, string | number> = {
    'Content-Type': CONTENT_TYPES[extname(resolved.file)] ?? 'application/octet-stream',
    'Content-Length': info.size,
    'Access-Control-Allow-Origin': '*',
  }
  if (resolved.isOverlay) {
    // 动态安装与 OTA 切换版本后立即生效，避免旧缓存残留
    headers['Cache-Control'] = 'no-cache'
  }

  response.writeHead(200, headers)
  createReadStream(resolved.file).pipe(response)
}

function resolveOverlayOrBase(
  baseRoot: string,
  options: WebServerOptions,
  rawUrl: string
): { file: string; isOverlay: boolean } | null {
  const pathname = decodeURIComponent(rawUrl.split('?')[0] ?? '/')

  if (options.resolveRemoteDir && pathname.startsWith('/remotes/')) {
    const rest = pathname.slice('/remotes/'.length)
    const slashIdx = rest.indexOf('/')
    if (slashIdx > 0) {
      const appId = rest.slice(0, slashIdx)
      let subPath = rest.slice(slashIdx + 1)
      let releaseDir: string | undefined
      if (subPath.startsWith('@')) {
        const releaseSlash = subPath.indexOf('/')
        if (releaseSlash > 1) {
          releaseDir = subPath.slice(1, releaseSlash)
          subPath = subPath.slice(releaseSlash + 1)
        }
      }
      const overlayRoot = options.resolveRemoteDir(appId, releaseDir)
      if (overlayRoot && subPath) {
        const candidate = resolveInsideRoot(overlayRoot, `/${subPath}`)
        if (candidate) return { file: candidate, isOverlay: true }
      }
    }
  }

  const fallback = resolveInsideRoot(baseRoot, pathname)
  return fallback ? { file: fallback, isOverlay: false } : null
}

function resolveInsideRoot(root: string, pathname: string): string | null {
  const target = pathname === '/' ? '/index.html' : pathname
  const full = join(root, target)
  const prefix = root.endsWith(sep) ? root : `${root}${sep}`
  if (!full.startsWith(prefix)) return null
  return full
}

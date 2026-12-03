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
}

export interface WebServer {
  readonly origin: string
  close(): Promise<void>
}

/**
 * 生产包里的前端产物走本地 http 而不是 `file://`：ESM 模块和联邦 remoteEntry
 * 在 file 协议下会被当作跨源请求直接拒掉。只监听回环地址，端口交给系统分配。
 */
export async function startWebServer(root: string): Promise<WebServer> {
  const server = createServer((request, response) => {
    void serve(root, request, response)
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

async function serve(root: string, request: IncomingMessage, response: ServerResponse): Promise<void> {
  const file = resolveFile(root, request.url ?? '/')
  const info = file ? await stat(file).catch(() => null) : null

  if (!file || !info?.isFile()) {
    response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' }).end('Not Found')
    return
  }

  response.writeHead(200, {
    'Content-Type': CONTENT_TYPES[extname(file).toLowerCase()] ?? 'application/octet-stream',
    'Content-Length': info.size,
  })
  createReadStream(file).pipe(response)
}

/** 目录请求落到 index.html；越出根的路径直接判不存在 */
function resolveFile(root: string, url: string): string | null {
  const pathname = new URL(url, 'http://127.0.0.1').pathname
  const relative = decodeURIComponent(pathname).replace(/^\/+/, '')
  const target = join(root, relative)

  const prefix = root.endsWith(sep) ? root : `${root}${sep}`
  if (target !== root && !target.startsWith(prefix)) return null

  return relative === '' || relative.endsWith('/') ? join(target, 'index.html') : target
}

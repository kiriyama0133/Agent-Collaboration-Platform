import type { FileSystem, FileSystemBackend } from '@agent/fs'
import type { FsRequest, FsResult, FsScope } from '@agent/fs/bridge'
import { toNodeFileSystemError } from './errors'

/**
 * 主进程侧的唯一请求入口。接到 `ipcMain.handle('agent:fs', (_event, request) => handleFsRequest(backend, request))` 即可。
 *
 * 所有异常都在这里折成 `{ ok: false }`：IPC 抛出去的是 `Error` 对象，序列化后
 * code/message 会丢失结构，渲染侧就只能靠字符串猜错误类型。
 */
export async function handleFsRequest(backend: FileSystemBackend, request: FsRequest): Promise<FsResult> {
  try {
    const fs = await resolveScope(backend, request.scope)
    return { ok: true, value: await dispatch(fs, request) }
  } catch (error) {
    const failure = toNodeFileSystemError(error)
    return { ok: false, error: { code: failure.code, message: failure.message } }
  }
}

function resolveScope(backend: FileSystemBackend, scope: FsScope): Promise<FileSystem> {
  return scope.kind === 'app' ? backend.app() : backend.project(scope.id)
}

function dispatch(fs: FileSystem, request: FsRequest): Promise<unknown> {
  switch (request.method) {
    case 'readdir':
      return fs.readdir(request.path)
    case 'readdirEntries':
      return fs.readdirEntries(request.path)
    case 'isDir':
      return fs.isDir(request.path)
    case 'exists':
      return fs.exists(request.path)
    case 'readText':
      return fs.readText(request.path)
    case 'writeText':
      return fs.writeText(request.path, request.content)
    case 'mkdir':
      return fs.mkdir(request.path)
    case 'rename':
      return fs.rename(request.from, request.to)
    case 'unlink':
      return fs.unlink(request.path)
    case 'rmdir':
      return fs.rmdir(request.path)
  }
}

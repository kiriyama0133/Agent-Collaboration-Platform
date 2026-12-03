import type { FileSystemErrorCode } from '../errors'
import type { AgentProject } from '../projects/contract'

/**
 * 跨进程文件系统协议。渲染进程与主进程共用这一份——两边各写一套方法名，
 * 迟早会出现"客户端调 rmdir、主进程只认 removeDir"这种只在运行时炸的错配。
 *
 * 作用域必须显式：`app` 是项目清单所在的那一层，`project` 是用户真正编辑的文件根，
 * 与 <see cref="FileSystemBackend"/> 的两个入口一一对应。
 */
export type FsScope = { kind: 'app' } | { kind: 'project'; id: string }

export type FsRequest =
  | { scope: FsScope; method: 'readdir'; path: string }
  | { scope: FsScope; method: 'readdirEntries'; path: string }
  | { scope: FsScope; method: 'isDir'; path: string }
  | { scope: FsScope; method: 'exists'; path: string }
  | { scope: FsScope; method: 'readText'; path: string }
  | { scope: FsScope; method: 'writeText'; path: string; content: string }
  | { scope: FsScope; method: 'mkdir'; path: string }
  | { scope: FsScope; method: 'rename'; from: string; to: string }
  | { scope: FsScope; method: 'unlink'; path: string }
  | { scope: FsScope; method: 'rmdir'; path: string }

/** 错误跨进程序列化后只剩普通对象，`code` 必须原样带回，渲染侧的 FileSystemError 靠它分支 */
export interface FsFailure {
  code: FileSystemErrorCode
  message: string
}

export type FsResult<T = unknown> = { ok: true; value: T } | { ok: false; error: FsFailure }

/** 传输层：桌面端是 ipcRenderer.invoke，测试里可以直接接一个内存实现 */
export type FsTransport = (request: FsRequest) => Promise<FsResult>

/**
 * 项目清单协议。desktop 的新建必须由主进程弹目录选择框——渲染进程没有 dialog，
 * 也不该知道选中目录的真实路径。
 */
export type ProjectRequest =
  | { method: 'list' }
  | { method: 'create'; name: string }
  | { method: 'rename'; id: string; name: string }
  | { method: 'remove'; id: string }

export type ProjectResult =
  | { ok: true; value: AgentProject[] | AgentProject | null }
  | { ok: false; error: FsFailure }

export type ProjectTransport = (request: ProjectRequest) => Promise<ProjectResult>

const CODES: readonly FileSystemErrorCode[] = [
  'invalid_path',
  'not_found',
  'already_exists',
  'not_a_directory',
  'not_a_file',
  'not_empty',
  'permission_denied',
  'quota_exceeded',
  'storage_unavailable',
  'no_active_project',
  'unknown',
]

/** 对端可能来自旧版本主进程，认不出的 code 一律降级成 unknown，不让它污染类型 */
export function isFileSystemErrorCode(value: string): value is FileSystemErrorCode {
  return (CODES as readonly string[]).includes(value)
}

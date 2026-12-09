/**
 * 把「用户拖进窗口的东西」变成一个安装源。
 *
 * 为什么需要这一层：WebView 里的 `File` 只是内容句柄，**不带路径**。
 * - WebKitGTK 没有 Electron `webUtils.getPathForFile` 的等价物；
 * - 原生 `Drop` 事件也指望不上：WebView 是独立的原生子窗口，GTK 把拖放落点
 *   给了它自己，Avalonia 的窗口收不到任何 `DragOver`/`Drop`。
 *
 * 所以路径只有两条能拿到：拖拽数据里的 `text/uri-list`（GTK/Chromium 都会填），
 * 以及看运气——宿主可能在原生层先缓存过。两条都不成立时，只剩最后一条路：
 * 把内容读出来交给宿主落盘（`installFromUpload`）。
 *
 * 三个阶段刻意分开：
 * 1. `captureDrop` **同步**执行，把 `DataTransfer` 里一切能取的东西先抠出来
 *    （`DataTransfer` 在 drop 回调返回后即失效，`webkitGetAsEntry` 之后再调会拿到 null）；
 * 2. `readDroppedPackage` 异步：要么解析出路径，要么递归读目录、按 base64 打包；
 * 3. 调用方拿 `PackageSource` 去调 `installFromPath` / `installFromUpload`。
 */

/** 上传单个条目：包内相对路径 + base64 内容。 */
export interface PackageUploadEntry {
  path: string
  base64: string
}

/** 桥的 `installFromUpload` 入参。 */
export interface PackageUploadPayload {
  name: string
  entries: PackageUploadEntry[]
}

/**
 * 安装源。`path` 是宿主可直接读的真实路径；`upload` 是内容副本。
 */
export type PackageSource =
  | { kind: 'path'; path: string }
  | { kind: 'upload'; upload: PackageUploadPayload }

/** 内容上传的体积上限，与宿主 `PackageUpload.MaxTotalBytes` 保持同一量级。 */
export const PACKAGE_UPLOAD_MAX_BYTES = 64 * 1024 * 1024

/** 条目数上限，防止把一个巨型目录拖进来直接卡死渲染进程。 */
export const PACKAGE_UPLOAD_MAX_ENTRIES = 8192

/** 同步阶段抓到的原始材料。 */
export interface CapturedDrop {
  /** 拖入的根名（文件夹名或文件名），只用于提示文案 */
  name: string
  /** `text/uri-list` 解析出的第一个 `file://` 路径 */
  uriPath: string | null
  /** `webkitGetAsEntry` 的结果；浏览器不支持时为空数组 */
  entries: FileSystemEntry[]
  /** 退化用：`DataTransfer.files` */
  files: File[]
}

export interface DroppedPackageFailure {
  ok: false
  error: string
}

export type DroppedPackageResult = { ok: true; source: PackageSource } | DroppedPackageFailure

/**
 * 同步抓取拖拽内容。**必须在 drop 事件回调里直接调用**，中间不能 await。
 */
export function captureDrop(dataTransfer: DataTransfer | null): CapturedDrop | null {
  if (!dataTransfer) return null

  const files = Array.from(dataTransfer.files ?? [])
  const entries: FileSystemEntry[] = []

  for (let index = 0; index < (dataTransfer.items?.length ?? 0); index += 1) {
    const item = dataTransfer.items[index]
    if (!item || item.kind !== 'file') continue

    // WebKit 扩展（Chromium 也支持）：递归读目录内容唯一的入口
    const entry = typeof item.webkitGetAsEntry === 'function' ? item.webkitGetAsEntry() : null
    if (entry) entries.push(entry)
  }

  const uriPath = readUriList(dataTransfer)

  // 三种材料有其一就够：File 列表、目录项、或带绝对路径的 uri-list。
  // 只认前两者会漏掉「WebKit 只给了 uri-list 文本」的那种拖拽——那正是最好的一种。
  if (files.length === 0 && entries.length === 0 && !uriPath) return null

  const name = entries[0]?.name || files[0]?.name || baseName(uriPath) || '安装包'

  return { name, uriPath, entries, files }
}

/** 路径的最后一段，用于提示文案。 */
function baseName(path: string | null): string | null {
  if (!path) return null

  const segments = path.split(/[\\/]/).filter(Boolean)
  return segments.length > 0 ? segments[segments.length - 1] : null
}

/**
 * 拖拽数据里的 `text/uri-list`。
 *
 * 文件管理器发起的拖拽通常同时带 `Files` 和 `text/uri-list`，后者是唯一带绝对路径的
 * 载荷。读不到就返回 null，交给后面的上传兜底——不要在这里猜路径。
 */
function readUriList(dataTransfer: DataTransfer): string | null {
  let raw = ''

  try {
    raw = dataTransfer.getData('text/uri-list') || ''
  } catch {
    // 某些实现会对未知类型抛错；这不是错误路径，直接放弃这一条
    return null
  }

  for (const line of raw.split(/\r?\n/)) {
    const trimmed = line.trim()
    if (!trimmed || trimmed.startsWith('#')) continue

    const path = fileUriToPath(trimmed)
    if (path) return path
  }

  return null
}

/** `file:///home/a/b` → `/home/a/b`；`file:///C:/a` → `C:/a`。非 file 协议返回 null。 */
export function fileUriToPath(uri: string): string | null {
  if (!uri.startsWith('file://')) return null

  try {
    const url = new URL(uri)

    // UNC（file://server/share）在三个平台上语义不同，这里不猜
    if (url.hostname && url.hostname !== 'localhost') return null

    const decoded = decodeURIComponent(url.pathname)
    if (!decoded) return null

    // Windows 的 file URI 是 /C:/..., 去掉前导斜杠才是真实路径
    return /^\/[A-Za-z]:/.test(decoded) ? decoded.slice(1) : decoded
  } catch {
    return null
  }
}

/**
 * 把抓到的材料变成安装源。
 *
 * 顺序即优先级：真实路径（零拷贝、支持任意大小）优先，内容上传兜底。
 */
export async function readDroppedPackage(captured: CapturedDrop): Promise<DroppedPackageResult> {
  if (captured.uriPath) {
    return { ok: true, source: { kind: 'path', path: captured.uriPath } }
  }

  // 宿主原生 drop 缓存（Electron 的 webUtils、或将来原生层真的收到了 drop）
  const cached = await resolveLocalPath(captured)
  if (cached) {
    return { ok: true, source: { kind: 'path', path: cached } }
  }

  return buildUpload(captured)
}

/**
 * 宿主是否提供「自己选一个安装包文件夹」的入口。
 *
 * 拖放是主路径，但它是**尽力而为**的：WebView 里读不到路径时只能走内容上传，
 * 而内容上传有体积上限。给用户一个能直接指目录的按钮，比让他把
 * 几百兆的包压成 zip 再拖进来要合理。
 */
export function canPickDirectory(): boolean {
  if (typeof window === 'undefined') return false

  const bridge = (window as { agentBridge?: { host?: { pickDirectory?: unknown } } }).agentBridge
  return typeof bridge?.host?.pickDirectory === 'function'
}

/** 页面日志转发到宿主（WebView 没有可打开的控制台）。 */
export function logToHost(
  level: 'info' | 'warn' | 'error',
  message: string,
  detail?: string
): void {
  if (typeof window === 'undefined') return

  const bridge = (window as {
    agentBridge?: { host?: { log?: (level: string, message: string, detail?: string) => void } }
  }).agentBridge

  try {
    bridge?.host?.log?.(level, message, detail)
  } catch {
    // 日志通道本身不能成为新的错误来源
  }
}

/**
 * 把这次拖放看到的原始信息打给宿主。
 *
 * 拖放失败时最多只能问出「为什么没装上」，问不出「WebView 到底给了什么」。
 * 这行日志是唯一能分辨 `text/uri-list` 有没有、目录有没有被识别成空文件的依据。
 */
export function describeDrop(captured: CapturedDrop): string {
  const kind = captured.entries[0]?.isDirectory
    ? 'directory'
    : captured.entries[0]?.isFile || captured.files.length > 0
      ? 'file'
      : captured.uriPath
        ? 'path'
        : 'unknown'

  return [
    `kind=${kind}`,
    `uri=${captured.uriPath ?? '-'}`,
    `entries=${captured.entries.length}`,
    `files=${captured.files.length}`,
    `size=${captured.files.reduce((sum, file) => sum + file.size, 0)}`,
  ].join(' ')
}

/** 打开宿主的目录选择框，返回真实路径；用户取消或宿主未实现时返回 null。 */
export async function pickDirectory(title?: string): Promise<string | null> {
  if (!canPickDirectory()) return null

  const bridge = (window as {
    agentBridge?: { host?: { pickDirectory?: (title?: string) => Promise<string | null> } }
  }).agentBridge

  try {
    const path = await bridge?.host?.pickDirectory?.(title)
    return typeof path === 'string' && path !== '' ? path : null
  } catch {
    return null
  }
}


async function resolveLocalPath(captured: CapturedDrop): Promise<string | null> {  const file = captured.files[0]
  if (!file) return null

  const bridge = (window as { agentBridge?: { plugins?: { resolveLocalPath?: unknown } } }).agentBridge
  const resolve = bridge?.plugins?.resolveLocalPath

  if (typeof resolve !== 'function') return null

  try {
    const path = await (resolve as (file: File) => Promise<string | null>)(file)
    return typeof path === 'string' && path !== '' ? path : null
  } catch {
    return null
  }
}

async function buildUpload(captured: CapturedDrop): Promise<DroppedPackageResult> {
  if (captured.entries.length > 1 || captured.files.length > 1) {
    return { ok: false, error: '一次只能拖入一个安装包：请把文件夹（或 .zip）单独拖进来。' }
  }

  const root = captured.entries[0]

  if (root?.isDirectory) {
    const collected: File[] = []
    const parents: string[] = []
    await walkDirectory(root as FileSystemDirectoryEntry, '', collected, parents)

    return encodeUpload(captured.name, parents, collected)
  }

  if (root?.isFile) {
    const file = await readEntryFile(root as FileSystemFileEntry)
    return encodeUpload(captured.name, [file.name], [file])
  }

  // 没有 webkitGetAsEntry：只能按「单个文件」处理（zip 可用，文件夹不可用）
  const file = captured.files[0]

  if (!file) {
    return { ok: false, error: '没有读到拖入的内容。请把安装包文件夹或 .zip 直接拖到窗口里。' }
  }

  if (file.size === 0) {
    return {
      ok: false,
      error: `「${file.name}」是空文件或文件夹：当前 WebView 读不到目录内容，请改为拖入 .zip，或把文件夹压成 zip 再拖。`,
    }
  }

  return encodeUpload(captured.name, [file.name], [file])
}

async function encodeUpload(
  name: string,
  paths: string[],
  files: File[]
): Promise<DroppedPackageResult> {
  if (files.length === 0) {
    return { ok: false, error: '拖入的文件夹里没有文件。' }
  }

  if (files.length > PACKAGE_UPLOAD_MAX_ENTRIES) {
    return {
      ok: false,
      error: `包内文件过多（${files.length} 个），上限 ${PACKAGE_UPLOAD_MAX_ENTRIES} 个。`,
    }
  }

  const total = files.reduce((sum, file) => sum + file.size, 0)

  if (total > PACKAGE_UPLOAD_MAX_BYTES) {
    return {
      ok: false,
      error: `包体积 ${(total / 1024 / 1024).toFixed(1)} MB 超过 ${PACKAGE_UPLOAD_MAX_BYTES / 1024 / 1024} MB 上限：请改为从磁盘选择文件夹安装。`,
    }
  }

  const entries: PackageUploadEntry[] = []

  // 串行读：一个几百文件的包里并发 arrayBuffer 会同时占住整包几倍的内存
  /* eslint-disable no-await-in-loop */
  for (let index = 0; index < files.length; index += 1) {
    entries.push({ path: paths[index], base64: await fileToBase64(files[index]) })
  }

  return { ok: true, source: { kind: 'upload', upload: { name, entries } } }
}

/** 递归读目录。`readEntries` 每次最多给 100 条，必须读到空批次为止。 */
async function walkDirectory(
  directory: FileSystemDirectoryEntry,
  prefix: string,
  files: File[],
  paths: string[]
): Promise<void> {
  const reader = directory.createReader()

  // 串行递归：readEntries 本身要按批次轮询，并发只会让内存峰值不可控
  /* eslint-disable no-await-in-loop */
  for (;;) {
    const batch = await readBatch(reader)
    if (batch.length === 0) return

    for (const entry of batch) {
      if (entry.isDirectory) {
        await walkDirectory(entry as FileSystemDirectoryEntry, `${prefix}${entry.name}/`, files, paths)
      } else if (entry.isFile) {
        const file = await readEntryFile(entry as FileSystemFileEntry)
        files.push(file)
        paths.push(`${prefix}${file.name}`)
      }
    }
  }
}

function readBatch(reader: FileSystemDirectoryReader): Promise<FileSystemEntry[]> {
  return new Promise((resolve, reject) => {
    reader.readEntries(
      (entries) => resolve(entries),
      (error) => reject(error instanceof Error ? error : new Error(String(error)))
    )
  })
}

function readEntryFile(entry: FileSystemFileEntry): Promise<File> {
  return new Promise((resolve, reject) => {
    entry.file(
      (file) => resolve(file),
      (error) => reject(error instanceof Error ? error : new Error(String(error)))
    )
  })
}

/**
 * `File` → base64。
 *
 * 分块转换：`String.fromCharCode(...bytes)` 一次性展开几十万个参数会爆栈。
 */
async function fileToBase64(file: File): Promise<string> {
  const buffer = await file.arrayBuffer()
  const bytes = new Uint8Array(buffer)
  const chunk = 0x8000
  let binary = ''

  for (let offset = 0; offset < bytes.length; offset += chunk) {
    binary += String.fromCharCode(...bytes.subarray(offset, offset + chunk))
  }

  return btoa(binary)
}

import { execFile } from 'node:child_process'
import { createHash } from 'node:crypto'
import { cp, mkdir, mkdtemp, readdir, readFile, rm, stat, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { dirname, extname, isAbsolute, join, relative, resolve } from 'node:path'
import { promisify } from 'node:util'
import { app, dialog, net, shell, type BrowserWindow } from 'electron'
import { asc, eq } from 'drizzle-orm'
import {
  HOST_API_VERSION,
  isHostApiCompatible,
  parseRemoteAppManifest,
  type RemoteAppManifest,
  type RemoteAppPermission,
} from '@kiriyama-agent/remote-sdk/manifest'
import type {
  InstalledRemoteAppDto,
  RemoteAppInstallResult,
  RemoteAppManifestDto,
  RemoteAppRegistryItemDto,
} from '@agent/platform'
import type { AppDatabase } from './db'
import { remoteApps, type RemoteAppRow } from './db/schema'

const execFileAsync = promisify(execFile)

const ICON_MIME_BY_EXT: Record<string, string> = {
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.webp': 'image/webp',
  '.gif': 'image/gif',
  '.ico': 'image/x-icon',
}

const IGNORED_ARCHIVE_ENTRIES = new Set(['__MACOSX', '.DS_Store', 'Thumbs.db'])

export interface RemoteAppManager {
  list(): Promise<InstalledRemoteAppDto[]>
  installFromPath(sourcePath: string): Promise<RemoteAppInstallResult>
  installFromUrl(downloadUrl: string, expectedSha256?: string): Promise<RemoteAppInstallResult>
  rollback(appId: string): Promise<RemoteAppInstallResult>
  setEnabled(appId: string, enabled: boolean): Promise<InstalledRemoteAppDto | null>
  uninstall(appId: string): Promise<boolean>
  readReadme(appId: string): Promise<string | null>
  checkUpdates(registryUrl: string): Promise<RemoteAppRegistryItemDto[]>
  resolveRemoteDir(appId: string, releaseDir?: string): string | null
  resolveNativeModule(appId: string): string | null
  readPrivateFile(appId: string, relativePath: string): Promise<string | null>
  writePrivateFile(appId: string, relativePath: string, content: string): Promise<void>
  pickPath(
    appId: string,
    options?: {
      kind?: 'file' | 'directory'
      title?: string
      filters?: Array<{ name: string; extensions: string[] }>
    }
  ): Promise<string | null>
  openExternal(appId: string, url: string): Promise<void>
}

export function createRemoteAppManager(
  db: AppDatabase,
  getStaticOrigin: () => string,
  getMainWindow: () => BrowserWindow | null
): RemoteAppManager {
  const appsRoot = join(app.getPath('userData'), 'apps')
  const privateDataRoot = join(app.getPath('userData'), 'app-data')

  function findRow(appId: string): RemoteAppRow | undefined {
    return db.select().from(remoteApps).where(eq(remoteApps.id, appId)).get()
  }

  // 启动时在加载任何原生 .dll 前清理上一轮升级或卸载遗留的孤立目录
  void pruneOrphanedAppDirs(appsRoot, () => db.select().from(remoteApps).all())

  function toDto(row: RemoteAppRow): InstalledRemoteAppDto {
    const manifest = JSON.parse(row.manifestJson) as RemoteAppManifestDto
    const entryFile = manifest.entry || 'remoteEntry.js'
    const origin = getStaticOrigin()
    const activeFolder = resolveActiveFolder(row)
    const basePath = `/remotes/${encodeURIComponent(row.id)}/@${encodeURIComponent(activeFolder)}/${entryFile}`
    const entryPath = origin ? `${origin}${basePath}` : basePath

    return {
      id: row.id,
      federationName: row.federationName,
      guid: row.guid,
      activeVersion: row.activeVersion,
      previousVersion: row.previousVersion ?? null,
      installRoot: row.installRoot,
      entryPath,
      manifest,
      enabled: row.enabled,
      installedAt: row.installedAt.getTime(),
      updatedAt: row.updatedAt.getTime(),
    }
  }

  function requirePermission(appId: string, permission: RemoteAppPermission): RemoteAppRow {
    const row = findRow(appId)
    if (!row || !row.enabled) {
      throw new Error(`微应用 "${appId}" 未安装或已禁用`)
    }
    const manifest = JSON.parse(row.manifestJson) as RemoteAppManifestDto
    if (!manifest.permissions?.includes(permission)) {
      throw new Error(`微应用 "${appId}" 未声明所需权限 "${permission}"，已拒绝调用`)
    }
    return row
  }

  async function installFromPath(sourcePath: string): Promise<RemoteAppInstallResult> {
    const trimmed = sourcePath.trim()
    if (!trimmed) {
      return { ok: false, error: '无效的文件路径：未获取到微应用包的本地路径。' }
    }

    let tempDir: string | null = null
    try {
      const info = await stat(trimmed).catch(() => null)
      if (!info) {
        return { ok: false, error: `路径不存在或无法访问：${trimmed}` }
      }

      let scanRoot: string
      if (info.isDirectory()) {
        scanRoot = trimmed
      } else if (info.isFile() && extname(trimmed).toLowerCase() === '.zip') {
        tempDir = await mkdtemp(join(tmpdir(), 'agent-remote-app-'))
        await extractZipArchive(trimmed, tempDir)
        scanRoot = tempDir
      } else {
        return {
          ok: false,
          error: '不支持的文件格式：请拖入 .zip 压缩包或包含 app.manifest.json 的微应用文件夹。',
        }
      }

      const sourceDir = await resolveRemoteSourceDir(scanRoot)
      if (!sourceDir) {
        return { ok: false, error: '微应用包格式无效：未找到 app.manifest.json。' }
      }

      const rawText = await readFile(join(sourceDir, 'app.manifest.json'), 'utf-8')
      let rawJson: unknown
      try {
        rawJson = JSON.parse(rawText)
      } catch {
        return { ok: false, error: 'app.manifest.json 不是合法的 JSON 格式。' }
      }

      const parsed = parseRemoteAppManifest(rawJson)
      if (!parsed.success) {
        const detail = parsed.error.issues
          .map((issue) => `${issue.path.join('.') || 'manifest'}: ${issue.message}`)
          .join('；')
        return { ok: false, error: `app.manifest.json 契约校验失败：${detail}` }
      }

      const manifest: RemoteAppManifest = parsed.data
      if (!manifest.platforms.includes('desktop')) {
        return { ok: false, error: `微应用 "${manifest.name}" 未声明支持 desktop 平台。` }
      }
      if (!isHostApiCompatible(manifest.hostApiVersion, HOST_API_VERSION)) {
        return {
          ok: false,
          error: `宿主 ABI 不兼容：微应用要求 hostApiVersion ${manifest.hostApiVersion}，当前宿主为 ${HOST_API_VERSION}。`,
        }
      }

      const entryFile = manifest.entry || 'remoteEntry.js'
      const entryInfo = await stat(join(sourceDir, entryFile)).catch(() => null)
      if (!entryInfo?.isFile()) {
        return { ok: false, error: `微应用包缺少联邦入口文件：${entryFile}` }
      }

      // 将相对路径图标内联为 data URL，冷启动即可展示无需加载微应用 JS
      const inlineIcon = await inlineIconIfLocal(sourceDir, manifest.nav.icon)
      const storedManifest: RemoteAppManifest = {
        ...manifest,
        nav: {
          ...manifest.nav,
          ...(inlineIcon ? { icon: inlineIcon } : {}),
        },
      }

      const now = new Date()
      const safeAppFolder = sanitizeSegment(manifest.id)
      const shortHash = sanitizeSegment((manifest.sha256 ?? '').slice(0, 8) || 'local')
      const releaseFolder = `${sanitizeSegment(manifest.version)}-${shortHash}-${now.getTime().toString(36)}`
      const installRoot = join(appsRoot, safeAppFolder)
      const versionDir = join(installRoot, releaseFolder)

      await mkdir(installRoot, { recursive: true })
      await cp(sourceDir, versionDir, { recursive: true })

      const existing = findRow(manifest.id)
      const prevFolderToRetire = existing ? resolvePreviousFolder(existing) : null
      const nextPreviousDir = existing ? resolveActiveFolder(existing) : null
      const previousVersion = existing ? existing.activeVersion : null

      if (existing) {
        db.update(remoteApps)
          .set({
            federationName: manifest.federationName,
            guid: manifest.guid,
            name: manifest.name,
            activeVersion: manifest.version,
            previousVersion,
            activeDir: releaseFolder,
            previousDir: nextPreviousDir,
            installRoot,
            manifestJson: JSON.stringify(storedManifest),
            enabled: true,
            updatedAt: now,
          })
          .where(eq(remoteApps.id, manifest.id))
          .run()

        // 仅尝试异步清理已被挤出回滚槽位的更早期目录（若含已加载 .dll 则留待下次重启清理）
        if (prevFolderToRetire && prevFolderToRetire !== nextPreviousDir && prevFolderToRetire !== releaseFolder) {
          void rm(join(installRoot, prevFolderToRetire), { recursive: true, force: true }).catch(() => undefined)
        }
      } else {
        db.insert(remoteApps)
          .values({
            id: manifest.id,
            federationName: manifest.federationName,
            guid: manifest.guid,
            name: manifest.name,
            activeVersion: manifest.version,
            previousVersion: null,
            activeDir: releaseFolder,
            previousDir: null,
            installRoot,
            manifestJson: JSON.stringify(storedManifest),
            enabled: true,
            installedAt: now,
            updatedAt: now,
          })
          .run()
      }

      const saved = findRow(manifest.id)
      if (!saved) {
        return { ok: false, error: '写入本地数据库失败。' }
      }
      return { ok: true, app: toDto(saved) }
    } catch (error) {
      return { ok: false, error: error instanceof Error ? error.message : String(error) }
    } finally {
      if (tempDir) {
        await rm(tempDir, { recursive: true, force: true }).catch(() => undefined)
      }
    }
  }

  return {
    async list(): Promise<InstalledRemoteAppDto[]> {
      const rows = db.select().from(remoteApps).orderBy(asc(remoteApps.installedAt)).all()
      return rows.map(toDto)
    },

    installFromPath,

    async installFromUrl(
      downloadUrl: string,
      expectedSha256?: string
    ): Promise<RemoteAppInstallResult> {
      let parsedUrl: URL
      try {
        parsedUrl = new URL(downloadUrl)
      } catch {
        return { ok: false, error: `无效的下载地址：${downloadUrl}` }
      }
      if (parsedUrl.protocol !== 'http:' && parsedUrl.protocol !== 'https:') {
        return { ok: false, error: '仅支持 http/https 协议下载微应用包。' }
      }

      const dlDir = await mkdtemp(join(tmpdir(), 'agent-remote-ota-'))
      try {
        const response = await net.fetch(downloadUrl, { signal: AbortSignal.timeout(60_000) })
        if (!response.ok) {
          return { ok: false, error: `下载失败（HTTP ${response.status}）` }
        }
        const buffer = Buffer.from(await response.arrayBuffer())
        if (expectedSha256) {
          const actual = createHash('sha256').update(buffer).digest('hex')
          if (actual.toLowerCase() !== expectedSha256.trim().toLowerCase()) {
            return {
              ok: false,
              error: `OTA 包 SHA-256 校验失败（期望 ${expectedSha256}，实际 ${actual}）`,
            }
          }
        }

        const zipPath = join(dlDir, 'remote-app.zip')
        await writeFile(zipPath, buffer)
        return await installFromPath(zipPath)
      } catch (error) {
        return { ok: false, error: error instanceof Error ? error.message : String(error) }
      } finally {
        await rm(dlDir, { recursive: true, force: true }).catch(() => undefined)
      }
    },

    async rollback(appId: string): Promise<RemoteAppInstallResult> {
      const existing = findRow(appId)
      if (!existing) {
        return { ok: false, error: `微应用 "${appId}" 未安装。` }
      }
      const prevFolder = resolvePreviousFolder(existing)
      if (!existing.previousVersion || !prevFolder) {
        return { ok: false, error: `微应用 "${existing.name}" 没有可回滚的历史版本。` }
      }

      const prevDir = join(existing.installRoot, prevFolder)
      const prevManifestPath = join(prevDir, 'app.manifest.json')
      const prevInfo = await stat(prevManifestPath).catch(() => null)
      if (!prevInfo?.isFile()) {
        return {
          ok: false,
          error: `历史版本 ${existing.previousVersion} 文件已缺失，无法回滚。`,
        }
      }

      const rawText = await readFile(prevManifestPath, 'utf-8')
      const parsed = parseRemoteAppManifest(JSON.parse(rawText))
      if (!parsed.success) {
        return { ok: false, error: '历史版本 manifest 损坏，无法回滚。' }
      }

      const inlineIcon = await inlineIconIfLocal(prevDir, parsed.data.nav.icon)
      const storedManifest: RemoteAppManifest = {
        ...parsed.data,
        nav: {
          ...parsed.data.nav,
          ...(inlineIcon ? { icon: inlineIcon } : {}),
        },
      }

      const currentFolder = resolveActiveFolder(existing)
      db.update(remoteApps)
        .set({
          activeVersion: existing.previousVersion,
          previousVersion: existing.activeVersion,
          activeDir: prevFolder,
          previousDir: currentFolder,
          guid: parsed.data.guid,
          name: parsed.data.name,
          manifestJson: JSON.stringify(storedManifest),
          updatedAt: new Date(),
        })
        .where(eq(remoteApps.id, appId))
        .run()

      const updated = findRow(appId)
      return updated
        ? { ok: true, app: toDto(updated) }
        : { ok: false, error: '回滚后读取记录失败。' }
    },

    async setEnabled(appId: string, enabled: boolean): Promise<InstalledRemoteAppDto | null> {
      const existing = findRow(appId)
      if (!existing) return null

      db.update(remoteApps)
        .set({ enabled, updatedAt: new Date() })
        .where(eq(remoteApps.id, appId))
        .run()

      const updated = findRow(appId)
      return updated ? toDto(updated) : null
    },

    async uninstall(appId: string): Promise<boolean> {
      const existing = findRow(appId)
      if (!existing) return false

      db.delete(remoteApps).where(eq(remoteApps.id, appId)).run()
      await rm(existing.installRoot, { recursive: true, force: true }).catch(() => undefined)
      return true
    },

    async readReadme(appId: string): Promise<string | null> {
      const existing = findRow(appId)
      if (!existing) return null

      const manifest = JSON.parse(existing.manifestJson) as RemoteAppManifestDto
      const readmeRel = manifest.readme || 'README.md'
      const versionDir = join(existing.installRoot, resolveActiveFolder(existing))
      const resolvedFile = resolve(versionDir, readmeRel)
      if (!isPathInside(versionDir, resolvedFile)) return null

      try {
        return await readFile(resolvedFile, 'utf-8')
      } catch {
        return null
      }
    },

    async checkUpdates(registryUrl: string): Promise<RemoteAppRegistryItemDto[]> {
      const response = await net.fetch(registryUrl, { signal: AbortSignal.timeout(15_000) })
      if (!response.ok) {
        throw new Error(`拉取远程微应用清单失败（HTTP ${response.status}）`)
      }
      const data = (await response.json()) as unknown
      const items = Array.isArray(data)
        ? data
        : data && typeof data === 'object' && 'apps' in data && Array.isArray((data as { apps: unknown }).apps)
          ? (data as { apps: unknown[] }).apps
          : []

      return items.filter(
        (item): item is RemoteAppRegistryItemDto =>
          Boolean(
            item &&
              typeof item === 'object' &&
              typeof (item as RemoteAppRegistryItemDto).id === 'string' &&
              typeof (item as RemoteAppRegistryItemDto).version === 'string' &&
              typeof (item as RemoteAppRegistryItemDto).downloadUrl === 'string'
          )
      )
    },

    resolveRemoteDir(appId: string, releaseDir?: string): string | null {
      const row = findRow(appId)
      if (!row || !row.enabled) return null
      const activeFolder = resolveActiveFolder(row)
      if (!releaseDir) {
        return join(row.installRoot, activeFolder)
      }
      const clean = sanitizeSegment(releaseDir)
      const prevFolder = resolvePreviousFolder(row)
      if (clean !== activeFolder && clean !== prevFolder) {
        return null
      }
      return join(row.installRoot, clean)
    },

    resolveNativeModule(appId: string): string | null {
      const row = findRow(appId)
      if (!row || !row.enabled) return null
      const manifest = JSON.parse(row.manifestJson) as RemoteAppManifestDto
      if (!manifest.permissions?.includes('native:invoke') || !manifest.nativeModule?.entry) {
        return null
      }
      const versionDir = join(row.installRoot, resolveActiveFolder(row))
      const target = resolve(versionDir, manifest.nativeModule.entry)
      return isPathInside(versionDir, target) ? target : null
    },

    async readPrivateFile(appId: string, relativePath: string): Promise<string | null> {
      requirePermission(appId, 'storage:private')
      const sandbox = join(privateDataRoot, sanitizeSegment(appId))
      const target = resolve(sandbox, relativePath)
      if (!isPathInside(sandbox, target)) {
        throw new Error(`私有存储路径越界：${relativePath}`)
      }
      try {
        return await readFile(target, 'utf-8')
      } catch {
        return null
      }
    },

    async writePrivateFile(appId: string, relativePath: string, content: string): Promise<void> {
      requirePermission(appId, 'storage:private')
      const sandbox = join(privateDataRoot, sanitizeSegment(appId))
      const target = resolve(sandbox, relativePath)
      if (!isPathInside(sandbox, target)) {
        throw new Error(`私有存储路径越界：${relativePath}`)
      }
      await mkdir(dirname(target), { recursive: true })
      await writeFile(target, content, 'utf-8')
    },

    async pickPath(appId, options = {}): Promise<string | null> {
      requirePermission(appId, 'dialog:open')
      const win = getMainWindow()
      const properties: Array<'openFile' | 'openDirectory'> =
        options.kind === 'directory' ? ['openDirectory'] : ['openFile']
      const result = win
        ? await dialog.showOpenDialog(win, {
            title: options.title,
            properties,
            filters: options.filters,
          })
        : await dialog.showOpenDialog({
            title: options.title,
            properties,
            filters: options.filters,
          })
      return result.canceled ? null : (result.filePaths[0] ?? null)
    },

    async openExternal(appId: string, url: string): Promise<void> {
      requirePermission(appId, 'shell:open-external')
      const parsed = new URL(url)
      if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
        throw new Error('仅允许打开 http/https 外链')
      }
      await shell.openExternal(url)
    },
  }
}

function sanitizeSegment(raw: string): string {
  return raw.replace(/[^a-zA-Z0-9._-]+/g, '-')
}

function resolveActiveFolder(row: RemoteAppRow): string {
  return row.activeDir ? sanitizeSegment(row.activeDir) : sanitizeSegment(row.activeVersion)
}

function resolvePreviousFolder(row: RemoteAppRow): string | null {
  if (row.previousDir) return sanitizeSegment(row.previousDir)
  return row.previousVersion ? sanitizeSegment(row.previousVersion) : null
}

function isPathInside(rootDir: string, targetPath: string): boolean {
  const rel = relative(rootDir, targetPath)
  return Boolean(rel) && !rel.startsWith('..') && !isAbsolute(rel)
}

async function resolveRemoteSourceDir(scanRoot: string): Promise<string | null> {
  if (await stat(join(scanRoot, 'app.manifest.json')).catch(() => null)) {
    return scanRoot
  }
  const entries = (await readdir(scanRoot, { withFileTypes: true })).filter(
    (entry) => !IGNORED_ARCHIVE_ENTRIES.has(entry.name)
  )
  if (entries.length === 1 && entries[0].isDirectory()) {
    const nested = join(scanRoot, entries[0].name)
    if (await stat(join(nested, 'app.manifest.json')).catch(() => null)) {
      return nested
    }
  }
  return null
}

async function inlineIconIfLocal(
  sourceDir: string,
  icon: string | undefined
): Promise<string | undefined> {
  if (
    !icon ||
    icon.startsWith('data:') ||
    icon.startsWith('lucide:') ||
    icon.startsWith('http://') ||
    icon.startsWith('https://')
  ) {
    return undefined
  }
  const target = resolve(sourceDir, icon)
  if (!isPathInside(sourceDir, target)) return undefined
  const mime = ICON_MIME_BY_EXT[extname(target).toLowerCase()]
  if (!mime) return undefined
  try {
    const bytes = await readFile(target)
    return `data:${mime};base64,${bytes.toString('base64')}`
  } catch {
    return undefined
  }
}

async function pruneOrphanedAppDirs(
  appsRoot: string,
  listRows: () => RemoteAppRow[]
): Promise<void> {
  const rootEntries = await readdir(appsRoot, { withFileTypes: true }).catch(() => [])
  if (rootEntries.length === 0) return

  const rows = listRows()
  const retainedByFolder = new Map<string, Set<string>>()
  for (const row of rows) {
    const appFolder = sanitizeSegment(row.id)
    const keep = new Set<string>([resolveActiveFolder(row)])
    const prev = resolvePreviousFolder(row)
    if (prev) keep.add(prev)
    retainedByFolder.set(appFolder, keep)
  }

  await Promise.all(
    rootEntries
      .filter((appEntry) => appEntry.isDirectory())
      .map(async (appEntry) => {
        const appDir = join(appsRoot, appEntry.name)
        const keep = retainedByFolder.get(appEntry.name)
        if (!keep) {
          await rm(appDir, { recursive: true, force: true }).catch(() => undefined)
          return
        }
        const subEntries = await readdir(appDir, { withFileTypes: true }).catch(() => [])
        await Promise.all(
          subEntries
            .filter((sub) => !keep.has(sub.name))
            .map((sub) => rm(join(appDir, sub.name), { recursive: true, force: true }).catch(() => undefined))
        )
      })
  )
}

async function extractZipArchive(zipPath: string, destDir: string): Promise<void> {
  if (process.platform === 'win32') {
    try {
      await execFileAsync('tar.exe', ['-xf', zipPath, '-C', destDir])
      return
    } catch {
      const escapedSrc = zipPath.replaceAll("'", "''")
      const escapedDest = destDir.replaceAll("'", "''")
      await execFileAsync('powershell.exe', [
        '-NoProfile',
        '-NonInteractive',
        '-Command',
        `$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.IO.Compression.FileSystem; [System.IO.Compression.ZipFile]::ExtractToDirectory('${escapedSrc}', '${escapedDest}')`,
      ])
      return
    }
  }
  await execFileAsync('unzip', ['-o', '-q', zipPath, '-d', destDir])
}

import { execFile } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { cp, mkdir, mkdtemp, readdir, readFile, rm, stat } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { extname, isAbsolute, join, relative, resolve as resolvePath } from 'node:path'
import { promisify } from 'node:util'
import { app, utilityProcess, type UtilityProcess } from 'electron'
import { asc, eq } from 'drizzle-orm'
import { parsePluginManifest, type PluginManifest } from '@kiriyama-agent/plugin-tool'
import type {
  InstalledToolPluginDto,
  PluginInstallResult,
  PluginToolInvokeResult,
} from '@agent/platform'
import type { AppDatabase } from './db'
import { toolPlugins, type ToolPluginRow } from './db/schema'
import type { PluginWorkerRequest, PluginWorkerResponse } from './pluginWorker'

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

export interface PluginManager {
  list(): Promise<InstalledToolPluginDto[]>
  installFromPath(sourcePath: string): Promise<PluginInstallResult>
  uninstall(pluginId: string): Promise<boolean>
  setEnabled(pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null>
  updateConfig(
    pluginId: string,
    config: Record<string, string | number | boolean>
  ): Promise<InstalledToolPluginDto | null>
  readSkill(pluginId: string, skillName: string): Promise<string | null>
  invokeTool(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult>
  readScript(pluginId: string, relativePath: string): Promise<string | null>
  disposeAll(): void
}

function toDto(row: ToolPluginRow): InstalledToolPluginDto {
  const rawManifest = JSON.parse(row.manifestJson) as InstalledToolPluginDto['manifest']
  const manifest: InstalledToolPluginDto['manifest'] = {
    ...rawManifest,
    tools: rawManifest.tools ?? [],
    skills: rawManifest.skills ?? [],
    uiExtensions: rawManifest.uiExtensions ?? [],
  }
  const config = JSON.parse(row.configJson) as Record<string, string | number | boolean>

  return {
    id: row.id,
    manifest,
    installDir: row.installDir,
    enabled: row.enabled,
    config,
    installedAt: row.installedAt.getTime(),
    updatedAt: row.updatedAt.getTime(),
  }
}

const TOOL_TIMEOUT_MS = 60_000
const WORKER_IDLE_TTL_MS = 3 * 60_000
const SAFE_ENV_KEYS = [
  'PATH',
  'Path',
  'PATHEXT',
  'SystemRoot',
  'COMSPEC',
  'TEMP',
  'TMP',
  'HOME',
  'USERPROFILE',
  'LANG',
  'LC_ALL',
]

interface PendingInvocation {
  resolve: (result: PluginToolInvokeResult) => void
  reject: (error: Error) => void
  timer: ReturnType<typeof setTimeout>
}

interface WorkerSlot {
  proc: UtilityProcess
  pending: Map<string, PendingInvocation>
  idleTimer: ReturnType<typeof setTimeout> | null
}

function buildSanitizedEnv(): Record<string, string> {
  const env: Record<string, string> = { NODE_ENV: process.env.NODE_ENV ?? 'production' }
  for (const key of SAFE_ENV_KEYS) {
    const val = process.env[key]
    if (typeof val === 'string') env[key] = val
  }
  return env
}

export function createPluginManager(db: AppDatabase): PluginManager {
  const pluginsRoot = join(app.getPath('userData'), 'plugins')
  const workers = new Map<string, WorkerSlot>()

  function killWorker(pluginId: string, reason = '插件工作进程已终止'): void {
    const slot = workers.get(pluginId)
    if (!slot) return
    workers.delete(pluginId)

    if (slot.idleTimer) clearTimeout(slot.idleTimer)
    for (const item of slot.pending.values()) {
      clearTimeout(item.timer)
      item.reject(new Error(reason))
    }
    slot.pending.clear()

    try {
      slot.proc.kill()
    } catch {
      // 子进程已退出
    }
  }

  function refreshIdleTimer(pluginId: string, slot: WorkerSlot): void {
    if (slot.idleTimer) {
      clearTimeout(slot.idleTimer)
      slot.idleTimer = null
    }
    if (slot.pending.size === 0) {
      slot.idleTimer = setTimeout(() => killWorker(pluginId, '空闲回收'), WORKER_IDLE_TTL_MS)
    }
  }

  function ensureWorker(pluginId: string, cwd: string): WorkerSlot {
    const existing = workers.get(pluginId)
    if (existing) return existing

    const workerScript = join(__dirname, 'pluginWorker.js')
    const proc = utilityProcess.fork(workerScript, [], {
      serviceName: `kiriyama-plugin:${pluginId}`,
      cwd,
      env: buildSanitizedEnv(),
      stdio: 'pipe',
    })

    proc.stderr?.on('data', (chunk: Buffer) => {
      process.stderr.write(chunk)
    })

    const slot: WorkerSlot = {
      proc,
      pending: new Map(),
      idleTimer: null,
    }

    proc.on('message', (raw: unknown) => {
      const msg = raw as PluginWorkerResponse
      if (!msg || typeof msg.requestId !== 'string') return

      const pending = slot.pending.get(msg.requestId)
      if (!pending) return

      slot.pending.delete(msg.requestId)
      clearTimeout(pending.timer)
      refreshIdleTimer(pluginId, slot)

      if (msg.ok) pending.resolve(msg.result)
      else pending.reject(new Error(msg.error))
    })

    proc.once('exit', (code) => {
      if (workers.get(pluginId) === slot) {
        killWorker(pluginId, `插件工作进程异常退出 (exit=${code})`)
      }
    })

    workers.set(pluginId, slot)
    refreshIdleTimer(pluginId, slot)
    return slot
  }

  function findRow(pluginId: string): ToolPluginRow | undefined {
    return db.select().from(toolPlugins).where(eq(toolPlugins.id, pluginId)).get()
  }

  return {
    async list(): Promise<InstalledToolPluginDto[]> {
      const rows = db.select().from(toolPlugins).orderBy(asc(toolPlugins.installedAt)).all()
      return rows.map(toDto)
    },

    async installFromPath(sourcePath: string): Promise<PluginInstallResult> {
      const trimmed = sourcePath.trim()
      if (!trimmed) {
        return { ok: false, error: '无效的文件路径：未获取到拖入文件的本地路径。' }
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
          tempDir = await mkdtemp(join(tmpdir(), 'agent-plugin-'))
          await extractZipArchive(trimmed, tempDir)
          scanRoot = tempDir
        } else {
          return {
            ok: false,
            error: '不支持的文件格式：请拖入 .zip 压缩包或包含 manifest.json 的插件文件夹。',
          }
        }

        const pluginSourceDir = await resolvePluginSourceDir(scanRoot)
        if (!pluginSourceDir) {
          return {
            ok: false,
            error: '未找到 manifest.json：请确认压缩包或文件夹根目录包含有效的 manifest.json。',
          }
        }

        const manifestPath = join(pluginSourceDir, 'manifest.json')
        let rawManifest: unknown
        try {
          const text = await readFile(manifestPath, 'utf-8')
          rawManifest = JSON.parse(text) as unknown
        } catch (error) {
          const detail = error instanceof Error ? error.message : String(error)
          return { ok: false, error: `manifest.json JSON 解析失败：${detail}` }
        }

        const parsed = parsePluginManifest(rawManifest)
        if (!parsed.success) {
          const issues = parsed.error.issues
            .map((issue) => `${issue.path.join('.') || 'root'}: ${issue.message}`)
            .join('; ')
          return { ok: false, error: `manifest.json 契约校验失败：${issues}` }
        }

        const manifest = parsed.data
        const fileCheckError =
          (await validateToolFiles(pluginSourceDir, manifest)) ??
          (await validateSkillFiles(pluginSourceDir, manifest)) ??
          (await validateUiExtensionFiles(pluginSourceDir, manifest))
        if (fileCheckError) {
          return { ok: false, error: fileCheckError }
        }

        const inlinedIcon = await inlinePluginIcon(pluginSourceDir, manifest.icon)
        const storedManifest: PluginManifest = {
          ...manifest,
          icon: inlinedIcon,
        }

        await mkdir(pluginsRoot, { recursive: true })
        const installDir = join(pluginsRoot, sanitizePluginDirName(manifest.id))
        const existing = findRow(manifest.id)
        const upgraded = Boolean(existing)

        // 若拖入的正是目标安装目录本身，避免原地 rm 误删
        if (resolvePath(pluginSourceDir) !== resolvePath(installDir)) {
          await rm(installDir, { recursive: true, force: true })
          await cp(pluginSourceDir, installDir, { recursive: true, force: true })
        }

        const existingConfig = existing
          ? (JSON.parse(existing.configJson) as Record<string, string | number | boolean>)
          : {}
        const mergedConfig = mergePluginConfig(storedManifest, existingConfig)
        const now = new Date()

        db.insert(toolPlugins)
          .values({
            id: storedManifest.id,
            name: storedManifest.name,
            version: storedManifest.version,
            runtime: storedManifest.runtime,
            installDir,
            manifestJson: JSON.stringify(storedManifest),
            configJson: JSON.stringify(mergedConfig),
            enabled: existing ? existing.enabled : true,
            installedAt: existing ? existing.installedAt : now,
            updatedAt: now,
          })
          .onConflictDoUpdate({
            target: toolPlugins.id,
            set: {
              name: storedManifest.name,
              version: storedManifest.version,
              runtime: storedManifest.runtime,
              installDir,
              manifestJson: JSON.stringify(storedManifest),
              configJson: JSON.stringify(mergedConfig),
              updatedAt: now,
            },
          })
          .run()

        if (upgraded) killWorker(storedManifest.id, '插件已升级，重启工作进程')
        const saved = findRow(storedManifest.id)
        if (!saved) {
          return { ok: false, error: '插件元数据写入 SQLite 数据库后未能读取，请重试。' }
        }

        return { ok: true, plugin: toDto(saved), upgraded }
      } catch (error) {
        const detail = error instanceof Error ? error.message : String(error)
        return { ok: false, error: `安装插件时发生异常：${detail}` }
      } finally {
        if (tempDir) {
          await rm(tempDir, { recursive: true, force: true }).catch(() => undefined)
        }
      }
    },

    async uninstall(pluginId: string): Promise<boolean> {
      const existing = findRow(pluginId)
      if (!existing) return false

      killWorker(pluginId, '插件已卸载')
      if (isPathInside(pluginsRoot, existing.installDir)) {
        await rm(existing.installDir, { recursive: true, force: true }).catch(() => undefined)
      }

      db.delete(toolPlugins).where(eq(toolPlugins.id, pluginId)).run()
      return true
    },

    async setEnabled(pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null> {
      const existing = findRow(pluginId)
      if (!existing) return null

      if (!enabled) killWorker(pluginId, '插件已禁用')
      db.update(toolPlugins)
        .set({ enabled, updatedAt: new Date() })
        .where(eq(toolPlugins.id, pluginId))
        .run()

      const updated = findRow(pluginId)
      return updated ? toDto(updated) : null
    },

    async updateConfig(
      pluginId: string,
      config: Record<string, string | number | boolean>
    ): Promise<InstalledToolPluginDto | null> {
      const existing = findRow(pluginId)
      if (!existing) return null

      killWorker(pluginId, '插件配置变更，重启工作进程')
      db.update(toolPlugins)
        .set({ configJson: JSON.stringify(config), updatedAt: new Date() })
        .where(eq(toolPlugins.id, pluginId))
        .run()

      const updated = findRow(pluginId)
      return updated ? toDto(updated) : null
    },

    async readSkill(pluginId: string, skillName: string): Promise<string | null> {
      const existing = findRow(pluginId)
      if (!existing) return null

      const dto = toDto(existing)
      const skill = dto.manifest.skills.find((item) => item.name === skillName)
      if (!skill) return null

      if (skill.content) return skill.content
      if (!skill.file) return null

      const resolvedFile = resolvePath(existing.installDir, skill.file)
      if (!isPathInside(existing.installDir, resolvedFile)) return null

      try {
        return await readFile(resolvedFile, 'utf-8')
      } catch {
        return null
      }
    },

    async invokeTool(
      pluginId: string,
      toolName: string,
      args: Record<string, unknown>,
      workspaceDir?: string
    ): Promise<PluginToolInvokeResult> {
      const existing = findRow(pluginId)
      if (!existing) {
        throw new Error(`插件 "${pluginId}" 未安装`)
      }
      if (!existing.enabled) {
        throw new Error(`插件 "${pluginId}" 当前已禁用`)
      }

      const dto = toDto(existing)
      if (dto.manifest.runtime !== 'node') {
        throw new Error(`插件 "${pluginId}" 运行时为 "${dto.manifest.runtime}"，不能在主进程 Node 侧执行`)
      }

      const allowedPlatforms = dto.manifest.platforms ?? ['desktop', 'browser']
      if (!allowedPlatforms.includes('desktop')) {
        throw new Error(`插件 "${pluginId}" 未声明支持 desktop 平台`)
      }

      const toolEntry = dto.manifest.tools.find((item) => item.name === toolName)
      if (!toolEntry) {
        throw new Error(`插件 "${pluginId}" 未声明工具 "${toolName}"`)
      }
      const toolPlatforms = toolEntry.platforms ?? allowedPlatforms
      if (!toolPlatforms.includes('desktop')) {
        throw new Error(`工具 "${toolName}" 不支持 desktop 平台`)
      }
      if (!toolEntry.file) {
        throw new Error(`Node 插件工具 "${toolName}" 缺少执行入口 file`)
      }

      const resolvedFile = resolvePath(existing.installDir, toolEntry.file)
      if (!isPathInside(existing.installDir, resolvedFile)) {
        throw new Error(`工具 "${toolName}" 脚本路径越界：${toolEntry.file}`)
      }

      const slot = ensureWorker(pluginId, existing.installDir)
      if (slot.idleTimer) {
        clearTimeout(slot.idleTimer)
        slot.idleTimer = null
      }

      const requestId = randomUUID()
      const sendToWorker = slot.proc.postMessage.bind(slot.proc)
      return new Promise<PluginToolInvokeResult>((resolve, reject) => {
        const timer = setTimeout(() => {
          slot.pending.delete(requestId)
          killWorker(pluginId, `插件 "${pluginId}" 执行超时（${TOOL_TIMEOUT_MS / 1000}s），已强制终止进程`)
          reject(new Error(`工具 "${toolName}" 执行超时（${TOOL_TIMEOUT_MS / 1000}s）`))
        }, TOOL_TIMEOUT_MS)

        slot.pending.set(requestId, { resolve, reject, timer })

        const request: PluginWorkerRequest = {
          requestId,
          pluginId,
          resolvedFile,
          toolName,
          args: args ?? {},
          config: dto.config,
          workspaceDir,
          timeoutMs: TOOL_TIMEOUT_MS,
        }
        sendToWorker(request)
      })
    },

    async readScript(pluginId: string, relativePath: string): Promise<string | null> {
      const existing = findRow(pluginId)
      if (!existing || !existing.enabled) return null

      const resolvedFile = resolvePath(existing.installDir, relativePath)
      if (!isPathInside(existing.installDir, resolvedFile)) return null

      try {
        return await readFile(resolvedFile, 'utf-8')
      } catch {
        return null
      }
    },

    disposeAll(): void {
      for (const pluginId of Array.from(workers.keys())) {
        killWorker(pluginId, '应用正在退出')
      }
    },
  }
}

function sanitizePluginDirName(id: string): string {
  return id.replace(/[^a-zA-Z0-9._-]/g, '_')
}

function isPathInside(rootDir: string, targetPath: string): boolean {
  const rel = relative(resolvePath(rootDir), resolvePath(targetPath))
  return rel !== '' && !rel.startsWith('..') && !isAbsolute(rel)
}

async function extractZipArchive(zipPath: string, destDir: string): Promise<void> {
  if (process.platform === 'win32') {
    await execFileAsync(
      'powershell',
      [
        '-NoProfile',
        '-NonInteractive',
        '-Command',
        'Expand-Archive -LiteralPath $env:AGENT_PLUGIN_ZIP_SRC -DestinationPath $env:AGENT_PLUGIN_ZIP_DST -Force',
      ],
      {
        env: {
          ...process.env,
          AGENT_PLUGIN_ZIP_SRC: zipPath,
          AGENT_PLUGIN_ZIP_DST: destDir,
        },
        windowsHide: true,
      }
    )
    return
  }

  await execFileAsync('unzip', ['-o', '-q', zipPath, '-d', destDir])
}

async function resolvePluginSourceDir(scanRoot: string): Promise<string | null> {
  const direct = await stat(join(scanRoot, 'manifest.json')).catch(() => null)
  if (direct?.isFile()) return scanRoot

  const entries = await readdir(scanRoot, { withFileTypes: true })
  const meaningful = entries.filter((entry) => !IGNORED_ARCHIVE_ENTRIES.has(entry.name))
  if (meaningful.length === 1 && meaningful[0].isDirectory()) {
    const nestedDir = join(scanRoot, meaningful[0].name)
    const nestedManifest = await stat(join(nestedDir, 'manifest.json')).catch(() => null)
    if (nestedManifest?.isFile()) return nestedDir
  }

  return null
}

async function validateToolFiles(pluginDir: string, manifest: PluginManifest): Promise<string | null> {
  if (manifest.runtime !== 'node') return null

  const checks: Array<{ name: string; file: string; resolvedFile: string }> = []
  for (const tool of manifest.tools) {
    if (!tool.file) {
      return `Node 插件工具「${tool.name}」缺少必填字段 file（如 tools/index.cjs）。`
    }
    const resolvedFile = resolvePath(pluginDir, tool.file)
    if (!isPathInside(pluginDir, resolvedFile)) {
      return `工具「${tool.name}」的文件路径越界：${tool.file}`
    }
    checks.push({ name: tool.name, file: tool.file, resolvedFile })
  }

  const stats = await Promise.all(
    checks.map((item) => stat(item.resolvedFile).catch(() => null))
  )

  for (let index = 0; index < checks.length; index += 1) {
    if (!stats[index]?.isFile()) {
      return `找不到工具「${checks[index].name}」声明的执行脚本：${checks[index].file}`
    }
  }

  return null
}

async function validateSkillFiles(pluginDir: string, manifest: PluginManifest): Promise<string | null> {
  const checks: Array<{ name: string; file: string; resolvedFile: string }> = []
  for (const skill of manifest.skills) {
    if (!skill.file) continue
    const resolvedFile = resolvePath(pluginDir, skill.file)
    if (!isPathInside(pluginDir, resolvedFile)) {
      return `Skill「${skill.name}」的文档路径越界：${skill.file}`
    }
    checks.push({ name: skill.name, file: skill.file, resolvedFile })
  }

  if (checks.length === 0) return null

  const stats = await Promise.all(
    checks.map((item) => stat(item.resolvedFile).catch(() => null))
  )

  for (let index = 0; index < checks.length; index += 1) {
    if (!stats[index]?.isFile()) {
      return `找不到 Skill「${checks[index].name}」声明的文档文件：${checks[index].file}`
    }
  }

  return null
}

async function validateUiExtensionFiles(
  pluginDir: string,
  manifest: PluginManifest
): Promise<string | null> {
  const defaultFile = manifest.runtime === 'browser' ? 'index.js' : 'ui/index.js'
  const checks: Array<{ id: string; file: string; resolvedFile: string }> = []
  for (const ext of manifest.uiExtensions ?? []) {
    const file = ext.file ?? defaultFile
    const resolvedFile = resolvePath(pluginDir, file)
    if (!isPathInside(pluginDir, resolvedFile)) {
      return `UI 扩展「${ext.id}」的脚本路径越界：${file}`
    }
    checks.push({ id: ext.id, file, resolvedFile })
  }

  if (checks.length === 0) return null

  const stats = await Promise.all(
    checks.map((item) => stat(item.resolvedFile).catch(() => null))
  )

  for (let index = 0; index < checks.length; index += 1) {
    if (!stats[index]?.isFile()) {
      return `找不到 UI 扩展「${checks[index].id}」声明的脚本文件：${checks[index].file}`
    }
  }

  return null
}

async function inlinePluginIcon(pluginDir: string, icon?: string): Promise<string | undefined> {
  if (!icon) return undefined
  if (icon.startsWith('data:') || icon.startsWith('http://') || icon.startsWith('https://')) {
    return icon
  }

  const resolvedIcon = resolvePath(pluginDir, icon)
  if (!isPathInside(pluginDir, resolvedIcon)) return undefined

  const mime = ICON_MIME_BY_EXT[extname(resolvedIcon).toLowerCase()]
  if (!mime) return undefined

  try {
    const buffer = await readFile(resolvedIcon)
    return `data:${mime};base64,${buffer.toString('base64')}`
  } catch {
    return undefined
  }
}

function mergePluginConfig(
  manifest: PluginManifest,
  existing: Record<string, string | number | boolean>
): Record<string, string | number | boolean> {
  const result: Record<string, string | number | boolean> = {}
  for (const field of manifest.config) {
    if (Object.prototype.hasOwnProperty.call(existing, field.key)) {
      result[field.key] = existing[field.key]
    } else if (field.defaultValue !== undefined) {
      result[field.key] = field.defaultValue
    }
  }
  return result
}

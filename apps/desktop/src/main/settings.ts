import { readFile, rm } from 'node:fs/promises'
import { join } from 'node:path'
import { app } from 'electron'
import {
  mergeAppSettings,
  SETTINGS_GROUPS,
  type AppSettings,
  type SettingsGroup,
  type ShellLimits,
} from '@agent/platform'
import { parseAppSettings } from '@agent/platform/schema'
import type { AppDatabase } from './db'
import { settings } from './db/schema'

/**
 * 本机设置的唯一权威。
 *
 * 主进程持一份内存副本：命令执行路径要**同步**读边界，每次执行都去查库没有意义；
 * 磁盘只是为了让下次启动还记得。读进来的东西一律先过 zod 再 clamp——
 * 库里的 JSON 可能是旧版本写的，也可能被手改过。
 */
export interface SettingsStore {
  current(): AppSettings
  /** patch 只带要改的分组；返回夹好范围的完整设置，前端不自己算边界 */
  update(patch: Partial<AppSettings>): Promise<AppSettings>
}

export async function openSettings(db: AppDatabase): Promise<SettingsStore> {
  const rows = await db.select().from(settings).all()
  const stored = new Map(rows.map((row) => [row.key, readJson(row.value)]))

  let cached = parseAppSettings(Object.fromEntries(stored))

  // 上一版把边界写在 userData/settings.json。只在库里还没有这组时导入一次，然后删文件：
  // 两处都写迟早会打架，之后所有人只认库。
  if (!stored.has('shell')) {
    const legacy = await readLegacyShellLimits()
    if (legacy) {
      cached = mergeAppSettings(cached, { shell: legacy })
      await writeGroup(db, 'shell', cached.shell)
      await rm(legacyFile(), { force: true })
    }
  }

  return {
    current: () => cached,
    async update(patch) {
      const next = mergeAppSettings(cached, patch)
      // 值没变就不写库：设置面板每次失焦都会提交一次
      const changed = SETTINGS_GROUPS.filter(
        (group) => JSON.stringify(next[group]) !== JSON.stringify(cached[group])
      )

      await Promise.all(changed.map((group) => writeGroup(db, group, next[group])))

      cached = next
      return next
    },
  }
}

async function writeGroup<K extends SettingsGroup>(db: AppDatabase, group: K, value: AppSettings[K]): Promise<void> {
  const now = new Date()
  const payload = { key: group, value: JSON.stringify(value), updatedAt: now }

  await db
    .insert(settings)
    .values(payload)
    .onConflictDoUpdate({ target: settings.key, set: { value: payload.value, updatedAt: now } })
}

function readJson(value: string): unknown {
  try {
    return JSON.parse(value)
  } catch {
    return undefined
  }
}

function legacyFile(): string {
  return join(app.getPath('userData'), 'settings.json')
}

/** 旧文件里只有 shell 边界；读不出来就当没有，按默认值起 */
async function readLegacyShellLimits(): Promise<ShellLimits | undefined> {
  try {
    const parsed = JSON.parse(await readFile(legacyFile(), 'utf8')) as { shell?: unknown }
    if (!parsed.shell) return undefined

    return parseAppSettings({ shell: parsed.shell }).shell
  } catch {
    return undefined
  }
}

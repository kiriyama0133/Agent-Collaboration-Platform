import { readFile, rm } from 'node:fs/promises'
import { join } from 'node:path'
import { app } from 'electron'
import {
  mergeAppSettings,
  SETTINGS_GROUPS,
  type AppSettings,
  type AppSettingsPatch,
  type SettingsGroup,
  type ShellLimits,
} from '@agent/platform'
import { parseAppSettings } from '@agent/platform/schema'
import type { AppDatabase } from './db'
import { settings } from './db/schema'

export interface SettingsStore {
  current(): AppSettings
  update(patch: AppSettingsPatch): Promise<AppSettings>
}

export async function openSettings(db: AppDatabase): Promise<SettingsStore> {
  const rows = await db.select().from(settings).all()
  const stored = new Map(rows.map((row) => [row.key, readJson(row.value)]))

  let cached = parseAppSettings(Object.fromEntries(stored))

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
      const changed = SETTINGS_GROUPS.filter(
        (group) => JSON.stringify(next[group]) !== JSON.stringify(cached[group])
      )

      await Promise.all(changed.map((group) => writeGroup(db, group, next[group])))
      cached = next
      return next
    },
  }
}

async function writeGroup<K extends SettingsGroup>(
  db: AppDatabase,
  group: K,
  value: AppSettings[K]
): Promise<void> {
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

async function readLegacyShellLimits(): Promise<ShellLimits | undefined> {
  try {
    const parsed = JSON.parse(await readFile(legacyFile(), 'utf8')) as { shell?: unknown }
    if (!parsed.shell) return undefined

    return parseAppSettings({ shell: parsed.shell }).shell
  } catch {
    return undefined
  }
}

import { readFile, rm } from 'node:fs/promises'
import { join } from 'node:path'
import { app, safeStorage } from 'electron'
import {
  mergeAppSettings,
  SETTINGS_GROUPS,
  type AppSettings,
  type ProviderConfig,
  type SettingsGroup,
  type ShellLimits,
} from '@agent/platform'
import { parseAppSettings } from '@agent/platform/schema'
import type { AppDatabase } from './db'
import { settings } from './db/schema'

export interface ProviderSecret {
  endpoint: string
  modelId: string
  apiKey: string
}

export interface SettingsStore {
  /** 返回给渲染进程的脱敏配置（provider.apiKey 恒为空串，仅保留 hasApiKey） */
  current(): AppSettings
  /** 仅主进程内部读取真实解密后的模型配置，用于直灌原生模块 */
  providerSecret(): ProviderSecret
  onProviderChange(listener: (secret: ProviderSecret) => void): () => void
  update(patch: Partial<AppSettings>): Promise<AppSettings>
}

interface StoredProviderPayload {
  endpoint?: string
  modelId?: string
  apiKey?: string
  encryptedApiKey?: string
}

export async function openSettings(db: AppDatabase): Promise<SettingsStore> {
  const rows = await db.select().from(settings).all()
  const stored = new Map(rows.map((row) => [row.key, readJson(row.value)]))

  const rawProvider = (stored.get('provider') ?? {}) as StoredProviderPayload
  let secretApiKey = restoreSecretKey(rawProvider)

  let cached = redactSettings(parseAppSettings(Object.fromEntries(stored)), secretApiKey)

  // 若旧库里存的是明文 apiKey 且本机支持 safeStorage，首次启动即升级为加密落盘
  if (rawProvider.apiKey && !rawProvider.encryptedApiKey && safeStorage.isEncryptionAvailable()) {
    await writeProviderRow(db, cached.provider.endpoint, cached.provider.modelId, secretApiKey)
  }

  if (!stored.has('shell')) {
    const legacy = await readLegacyShellLimits()
    if (legacy) {
      cached = redactSettings(mergeAppSettings(cached, { shell: legacy }), secretApiKey)
      await writeGroup(db, 'shell', cached.shell)
      await rm(legacyFile(), { force: true })
    }
  }

  const providerListeners = new Set<(secret: ProviderSecret) => void>()

  function currentSecret(): ProviderSecret {
    return {
      endpoint: cached.provider.endpoint,
      modelId: cached.provider.modelId,
      apiKey: secretApiKey,
    }
  }

  return {
    current: () => cached,
    providerSecret: currentSecret,
    onProviderChange(listener) {
      providerListeners.add(listener)
      return () => {
        providerListeners.delete(listener)
      }
    },
    async update(patch) {
      const merged = mergeAppSettings(cached, patch)
      let nextSecretKey = secretApiKey
      let providerDirty = false

      if (patch.provider) {
        const incomingKey = typeof patch.provider.apiKey === 'string' ? patch.provider.apiKey.trim() : ''
        const endpointChanged = merged.provider.endpoint !== cached.provider.endpoint
        const modelChanged = merged.provider.modelId !== cached.provider.modelId

        if (incomingKey.length > 0) {
          nextSecretKey = incomingKey
          providerDirty = true
        } else if (endpointChanged) {
          // 变更 Endpoint 但未提供新 Key 时清空旧凭据，防止 SSRF 外泄
          nextSecretKey = ''
          providerDirty = true
        } else if (modelChanged) {
          providerDirty = true
        }
      }

      const next = redactSettings(merged, nextSecretKey)
      const nonProviderChanged = SETTINGS_GROUPS.filter(
        (group): group is Exclude<SettingsGroup, 'provider'> =>
          group !== 'provider' && JSON.stringify(next[group]) !== JSON.stringify(cached[group])
      )

      await Promise.all([
        ...nonProviderChanged.map((group) => writeGroup(db, group, next[group])),
        ...(providerDirty
          ? [writeProviderRow(db, next.provider.endpoint, next.provider.modelId, nextSecretKey)]
          : []),
      ])

      secretApiKey = nextSecretKey
      cached = next

      if (providerDirty) {
        const secret = currentSecret()
        for (const listener of providerListeners) listener(secret)
      }

      return next
    },
  }
}

function redactSettings(base: AppSettings, secretApiKey: string): AppSettings {
  const provider: ProviderConfig = {
    endpoint: base.provider.endpoint,
    modelId: base.provider.modelId,
    apiKey: '',
    hasApiKey: secretApiKey.length > 0,
  }
  return { ...base, provider }
}

function restoreSecretKey(raw: StoredProviderPayload): string {
  if (typeof raw.encryptedApiKey === 'string' && raw.encryptedApiKey.length > 0) {
    try {
      if (safeStorage.isEncryptionAvailable()) {
        return safeStorage.decryptString(Buffer.from(raw.encryptedApiKey, 'base64')).trim()
      }
    } catch {
      return ''
    }
  }
  return typeof raw.apiKey === 'string' ? raw.apiKey.trim() : ''
}

async function writeProviderRow(
  db: AppDatabase,
  endpoint: string,
  modelId: string,
  secretApiKey: string
): Promise<void> {
  const canEncrypt = secretApiKey.length > 0 && safeStorage.isEncryptionAvailable()
  const record: StoredProviderPayload = canEncrypt
    ? {
        endpoint,
        modelId,
        apiKey: '',
        encryptedApiKey: safeStorage.encryptString(secretApiKey).toString('base64'),
      }
    : {
        endpoint,
        modelId,
        apiKey: secretApiKey,
      }

  const now = new Date()
  const value = JSON.stringify(record)
  await db
    .insert(settings)
    .values({ key: 'provider', value, updatedAt: now })
    .onConflictDoUpdate({ target: settings.key, set: { value, updatedAt: now } })
}

async function writeGroup<K extends Exclude<SettingsGroup, 'provider'>>(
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

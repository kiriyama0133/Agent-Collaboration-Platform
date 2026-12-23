import { readFile, rm } from 'node:fs/promises'
import { join } from 'node:path'
import { app, safeStorage } from 'electron'
import {
  mergeAppSettings,
  SETTINGS_GROUPS,
  type AppSettings,
  type DatabaseConfig,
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
  /** 返回给渲染进程的脱敏配置（provider.apiKey 与 database.password 恒为空串） */
  current(): AppSettings
  /** 仅主进程内部读取真实解密后的模型配置，用于直灌原生模块 */
  providerSecret(): ProviderSecret
  onProviderChange(listener: (secret: ProviderSecret) => void): () => void
  /** 仅主进程内部读取真实解密后的数据库配置（含明文 password） */
  databaseSecret(): DatabaseConfig
  onDatabaseChange(listener: (config: DatabaseConfig) => void): () => void
  update(patch: Partial<AppSettings>): Promise<AppSettings>
}

interface StoredProviderPayload {
  endpoint?: string
  modelId?: string
  apiKey?: string
  encryptedApiKey?: string
}

interface StoredDatabasePayload extends Partial<DatabaseConfig> {
  encryptedPassword?: string
}

export async function openSettings(db: AppDatabase): Promise<SettingsStore> {
  const rows = await db.select().from(settings).all()
  const stored = new Map(rows.map((row) => [row.key, readJson(row.value)]))

  const rawProvider = (stored.get('provider') ?? {}) as StoredProviderPayload
  let secretApiKey = restoreSecretString(rawProvider.encryptedApiKey, rawProvider.apiKey)

  const rawDatabase = (stored.get('database') ?? {}) as StoredDatabasePayload
  let secretDbPassword = restoreSecretString(rawDatabase.encryptedPassword, rawDatabase.password)

  let cached = redactSettings(
    parseAppSettings(Object.fromEntries(stored)),
    secretApiKey,
    secretDbPassword
  )

  // 若旧库里存的是明文凭据且本机支持 safeStorage，首次启动即升级为加密落盘
  if (rawProvider.apiKey && !rawProvider.encryptedApiKey && safeStorage.isEncryptionAvailable()) {
    await writeProviderRow(db, cached.provider.endpoint, cached.provider.modelId, secretApiKey)
  }
  if (rawDatabase.password && !rawDatabase.encryptedPassword && safeStorage.isEncryptionAvailable()) {
    await writeDatabaseRow(db, cached.database, secretDbPassword)
  }

  if (!stored.has('shell')) {
    const legacy = await readLegacyShellLimits()
    if (legacy) {
      cached = redactSettings(
        mergeAppSettings(cached, { shell: legacy }),
        secretApiKey,
        secretDbPassword
      )
      await writeGroup(db, 'shell', cached.shell)
      await rm(legacyFile(), { force: true })
    }
  }

  const providerListeners = new Set<(secret: ProviderSecret) => void>()
  const databaseListeners = new Set<(config: DatabaseConfig) => void>()

  function currentSecret(): ProviderSecret {
    return {
      endpoint: cached.provider.endpoint,
      modelId: cached.provider.modelId,
      apiKey: secretApiKey,
    }
  }

  function currentDatabaseSecret(): DatabaseConfig {
    return {
      ...cached.database,
      password: secretDbPassword,
      hasPassword: secretDbPassword.length > 0,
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
    databaseSecret: currentDatabaseSecret,
    onDatabaseChange(listener) {
      databaseListeners.add(listener)
      return () => {
        databaseListeners.delete(listener)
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

      let nextDbPassword = secretDbPassword
      let databaseDirty = false

      if (patch.database) {
        const incomingPass =
          typeof patch.database.password === 'string' ? patch.database.password.trim() : ''
        const hostOrEngineChanged =
          merged.database.host !== cached.database.host ||
          merged.database.engine !== cached.database.engine
        const dbMetaChanged =
          JSON.stringify({ ...merged.database, password: '', hasPassword: false }) !==
          JSON.stringify({ ...cached.database, password: '', hasPassword: false })

        if (incomingPass.length > 0) {
          nextDbPassword = incomingPass
          databaseDirty = true
        } else if (hostOrEngineChanged) {
          nextDbPassword = ''
          databaseDirty = true
        } else if (dbMetaChanged) {
          databaseDirty = true
        }
      }

      const next = redactSettings(merged, nextSecretKey, nextDbPassword)
      const plainChanged = SETTINGS_GROUPS.filter(
        (group): group is Exclude<SettingsGroup, 'provider' | 'database'> =>
          group !== 'provider' &&
          group !== 'database' &&
          JSON.stringify(next[group]) !== JSON.stringify(cached[group])
      )

      await Promise.all([
        ...plainChanged.map((group) => writeGroup(db, group, next[group])),
        ...(providerDirty
          ? [writeProviderRow(db, next.provider.endpoint, next.provider.modelId, nextSecretKey)]
          : []),
        ...(databaseDirty ? [writeDatabaseRow(db, next.database, nextDbPassword)] : []),
      ])

      secretApiKey = nextSecretKey
      secretDbPassword = nextDbPassword
      cached = next

      if (providerDirty) {
        const secret = currentSecret()
        for (const listener of providerListeners) listener(secret)
      }
      if (databaseDirty) {
        const dbSecret = currentDatabaseSecret()
        for (const listener of databaseListeners) listener(dbSecret)
      }

      return next
    },
  }
}

function redactSettings(
  base: AppSettings,
  secretApiKey: string,
  secretDbPassword: string
): AppSettings {
  const provider: ProviderConfig = {
    endpoint: base.provider.endpoint,
    modelId: base.provider.modelId,
    apiKey: '',
    hasApiKey: secretApiKey.length > 0,
  }
  const database: DatabaseConfig = {
    ...base.database,
    password: '',
    hasPassword: secretDbPassword.length > 0,
  }
  return { ...base, provider, database }
}

function restoreSecretString(encrypted?: string, plain?: string): string {
  if (typeof encrypted === 'string' && encrypted.length > 0) {
    try {
      if (safeStorage.isEncryptionAvailable()) {
        return safeStorage.decryptString(Buffer.from(encrypted, 'base64')).trim()
      }
    } catch {
      return ''
    }
  }
  return typeof plain === 'string' ? plain.trim() : ''
}

async function writeDatabaseRow(
  db: AppDatabase,
  config: DatabaseConfig,
  secretPassword: string
): Promise<void> {
  const canEncrypt = secretPassword.length > 0 && safeStorage.isEncryptionAvailable()
  const record: StoredDatabasePayload = canEncrypt
    ? {
        ...config,
        password: '',
        hasPassword: true,
        encryptedPassword: safeStorage.encryptString(secretPassword).toString('base64'),
      }
    : {
        ...config,
        password: secretPassword,
        hasPassword: secretPassword.length > 0,
      }

  const now = new Date()
  const value = JSON.stringify(record)
  await db
    .insert(settings)
    .values({ key: 'database', value, updatedAt: now })
    .onConflictDoUpdate({ target: settings.key, set: { value, updatedAt: now } })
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

async function writeGroup<K extends Exclude<SettingsGroup, 'provider' | 'database'>>(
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

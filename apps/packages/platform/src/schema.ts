import { z } from 'zod'
import { clampAppSettings, SETTINGS_GROUPS, type AppSettings, type SettingsGroup } from './settings'

/**
 * 磁盘上读到的东西一律当不可信输入：可能是旧版本写的，也可能被手改过。
 * zod 只校验**形状**（类型、整数），范围交给 clamp —— 边界规则只维护一份。
 *
 * 只有主进程 import 这个文件（`@agent/platform/schema`），渲染进程走 index，
 * 不会把 zod 打进浏览器产物。
 */
export const SETTINGS_SCHEMAS = {
  chat: z.object({ maxContextTokens: z.number().int().optional().default(0) }),
  agent: z.object({
    maxRounds: z.number().int().optional().default(50),
    maxContextTokens: z.number().int().optional().default(0),
  }),
  design: z.object({
    maxRounds: z.number().int().optional().default(50),
    maxContextTokens: z.number().int().optional().default(0),
  }),
  shell: z.object({
    defaultTimeoutSeconds: z.number().int(),
    maxTimeoutSeconds: z.number().int(),
    maxOutputChars: z.number().int(),
  }),
  provider: z.object({
    endpoint: z.string(),
    modelId: z.string(),
    apiKey: z.string().optional().default(''),
    encryptedApiKey: z.string().optional(),
  }),
  database: z.object({
    enabled: z.boolean().optional().default(false),
    engine: z.string().optional().default('postgresql'),
    host: z.string().optional().default('127.0.0.1'),
    port: z.number().int().optional().default(5432),
    database: z.string().optional().default('postgres'),
    username: z.string().optional().default('postgres'),
    password: z.string().optional().default(''),
    encryptedPassword: z.string().optional(),
    ssl: z.boolean().optional().default(false),
    pgvectorEnabled: z.boolean().optional().default(true),
    heartbeatIntervalSeconds: z.number().int().optional().default(15),
    maxConnections: z.number().int().optional().default(10),
  }),
} satisfies Record<SettingsGroup, z.ZodType>

export function parseSettingsGroup<K extends SettingsGroup>(group: K, raw: unknown): AppSettings[K] | undefined {
  const parsed = SETTINGS_SCHEMAS[group].safeParse(raw)

  return parsed.success ? (parsed.data as AppSettings[K]) : undefined
}

/**
 * 逐组校验再合并：某一条坏掉只回退那一组，不该把别的设置一起打回默认。
 * `rows` 里缺的组按 `undefined` 处理，由 clamp 补默认值。
 */
export function parseAppSettings(rows: Partial<Record<SettingsGroup, unknown>>): AppSettings {
  const merged: Partial<Record<SettingsGroup, unknown>> = {}

  for (const group of SETTINGS_GROUPS) merged[group] = parseSettingsGroup(group, rows[group])

  return clampAppSettings(merged as Partial<AppSettings>)
}

import { z } from 'zod'
import {
  clampAppSettings,
  SETTINGS_GROUPS,
  type AppSettings,
  type SettingsGroup,
} from './contracts/settings'

/**
 * 主进程专用磁盘配置校验（`@agent/platform/schema`），不打进浏览器产物。
 */
export const SETTINGS_SCHEMAS = {
  shell: z.object({
    defaultTimeoutSeconds: z.number().int(),
    maxTimeoutSeconds: z.number().int(),
    maxOutputChars: z.number().int(),
  }),
} satisfies Record<SettingsGroup, z.ZodType>

export function parseSettingsGroup<K extends SettingsGroup>(
  group: K,
  raw: unknown
): AppSettings[K] | undefined {
  const parsed = SETTINGS_SCHEMAS[group].safeParse(raw)

  return parsed.success ? (parsed.data as AppSettings[K]) : undefined
}

export function parseAppSettings(rows: Partial<Record<SettingsGroup, unknown>>): AppSettings {
  const merged: Partial<Record<SettingsGroup, unknown>> = {}

  for (const group of SETTINGS_GROUPS) merged[group] = parseSettingsGroup(group, rows[group])

  return clampAppSettings(merged as Partial<AppSettings>)
}

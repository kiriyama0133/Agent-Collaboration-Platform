import { DEFAULT_SHELL_LIMITS, clampShellLimits, type ShellLimits } from './shell'

/**
 * 桌面宿主级本机设置数据契约（零业务微应用视野）。
 */

export interface AppSettings {
  shell: ShellLimits
}

export const SETTINGS_GROUPS = ['shell'] as const

export type SettingsGroup = (typeof SETTINGS_GROUPS)[number]

export const DEFAULT_APP_SETTINGS: AppSettings = {
  shell: DEFAULT_SHELL_LIMITS,
} satisfies AppSettings

export interface AppSettingsPatch {
  shell?: Partial<ShellLimits>
}

export function mergeAppSettings(
  current: AppSettings,
  patch?: AppSettingsPatch | null
): AppSettings {
  return {
    shell: clampShellLimits({ ...current.shell, ...patch?.shell }),
  }
}

export function clampAppSettings(input?: Partial<AppSettings> | null): AppSettings {
  return {
    shell: clampShellLimits(input?.shell),
  }
}

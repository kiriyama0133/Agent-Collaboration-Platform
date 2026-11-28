import { computed, watch } from 'vue'
import {
  globalStore,
  type FontSize,
  type LocaleCode,
  type ThemeMode,
} from '../stores/globalStore'

const STORAGE_KEY = 'agent.preferences'

interface PersistedPreferences {
  theme: ThemeMode
  fontSize: FontSize
  locale: LocaleCode
}

const THEMES = new Set<ThemeMode>(['light', 'dark'])
const FONT_SIZES = new Set<FontSize>(['sm', 'md', 'lg'])
const LOCALES = new Set<LocaleCode>(['zh-cn', 'en'])

function readPersisted(): Partial<PersistedPreferences> {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY)
    return raw ? (JSON.parse(raw) as Partial<PersistedPreferences>) : {}
  } catch {
    return {}
  }
}

function persist() {
  try {
    const snapshot: PersistedPreferences = {
      theme: globalStore.theme,
      fontSize: globalStore.fontSize,
      locale: globalStore.locale,
    }
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(snapshot))
  } catch {
    // 隐私模式 / 存储被禁用时静默降级为仅内存态
  }
}

let initialized = false

/**
 * 在应用挂载前调用一次：回填 localStorage 中的偏好并订阅后续变更。
 * 放在 mount 之前是为了避免主题与字号的首屏闪烁。
 */
export function initPreferences() {
  if (initialized) return
  initialized = true

  const stored = readPersisted()
  if (stored.theme && THEMES.has(stored.theme)) {
    globalStore.setTheme(stored.theme)
  }
  if (stored.fontSize && FONT_SIZES.has(stored.fontSize)) {
    globalStore.setFontSize(stored.fontSize)
  }
  if (stored.locale && LOCALES.has(stored.locale)) {
    globalStore.setLocale(stored.locale)
  }

  watch(
    [() => globalStore.theme, () => globalStore.fontSize, () => globalStore.locale],
    persist
  )
}

export function usePreferences() {
  return {
    theme: computed(() => globalStore.theme),
    fontSize: computed(() => globalStore.fontSize),
    locale: computed(() => globalStore.locale),
    setTheme: (value: ThemeMode) => globalStore.setTheme(value),
    setFontSize: (value: FontSize) => globalStore.setFontSize(value),
    setLocale: (value: LocaleCode) => globalStore.setLocale(value),
  }
}

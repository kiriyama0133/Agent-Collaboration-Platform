import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { setI18nLocale, type SupportedLocale } from '@agent/locales'
import { pinia } from './pinia'

export type ThemeMode = 'light' | 'dark'
export type LocaleCode = SupportedLocale
export type FontSize = 'sm' | 'md' | 'lg'
export type UserStatus = 'active' | 'inactive' | 'unactivated'

export interface GlobalUserProfile {
  userId: string
  username: string
  email: string
  tenantId: string
  companyName: string
  status: UserStatus
  avatarUrl?: string
}

/**
 * 字号通过 CSS 变量落到 <html> 上，由 design-system 的
 * `html { font-size: var(--app-font-size, 16px) }` 消费，Tailwind 的 rem 尺寸随之等比缩放。
 */
export const FONT_SIZE_PX: Record<FontSize, string> = {
  sm: '14px',
  md: '16px',
  lg: '18px',
}

function applyThemeToDocument(nextTheme: ThemeMode) {
  if (typeof document !== 'undefined') {
    document.documentElement.classList.toggle('dark', nextTheme === 'dark')
  }
}

function applyFontSizeToDocument(nextFontSize: FontSize) {
  if (typeof document !== 'undefined') {
    document.documentElement.style.setProperty('--app-font-size', FONT_SIZE_PX[nextFontSize])
  }
}

const useHostGlobalStore = defineStore('host-global', () => {
  const user = ref<GlobalUserProfile | null>(null)
  const theme = ref<ThemeMode>('light')
  const fontSize = ref<FontSize>('md')
  const locale = ref<LocaleCode>('zh-cn')

  const isAuthenticated = computed(() => user.value !== null && user.value.status === 'active')

  function setTheme(nextTheme: ThemeMode) {
    theme.value = nextTheme
    applyThemeToDocument(nextTheme)
  }

  function toggleTheme() {
    setTheme(theme.value === 'light' ? 'dark' : 'light')
  }

  function setFontSize(nextFontSize: FontSize) {
    fontSize.value = nextFontSize
    applyFontSizeToDocument(nextFontSize)
  }

  function setLocale(nextLocale: LocaleCode) {
    locale.value = nextLocale
    setI18nLocale(nextLocale)
  }

  function toggleLocale() {
    setLocale(locale.value === 'zh-cn' ? 'en' : 'zh-cn')
  }

  function setUser(nextUser: GlobalUserProfile | null) {
    user.value = nextUser
  }

  return {
    user,
    theme,
    fontSize,
    locale,
    isAuthenticated,
    setTheme,
    toggleTheme,
    setFontSize,
    setLocale,
    toggleLocale,
    setUser,
  }
})

export const globalStore = useHostGlobalStore(pinia)
export type GlobalStoreInstance = typeof globalStore

export default globalStore

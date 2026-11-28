import { createI18n, useI18n } from 'vue-i18n'
import { en } from './messages/en'
import { type LocaleMessageSchema, zhCN } from './messages/zh-CN'

export type SupportedLocale = 'zh-cn' | 'en'

export const SUPPORTED_LOCALES: readonly SupportedLocale[] = ['zh-cn', 'en'] as const

export const localeMessages: Record<SupportedLocale, LocaleMessageSchema> = {
  'zh-cn': zhCN,
  en,
}

export function normalizeLocale(input?: string | null): SupportedLocale {
  if (!input) return 'zh-cn'
  const lower = input.toLowerCase()
  if (lower.startsWith('en')) return 'en'
  return 'zh-cn'
}

/**
 * 全局共享的 vue-i18n 单例实例
 * 支持 'zh-cn' 与 'en' 两种语言，供宿主与所有远程微应用统一使用
 */
export const i18n = createI18n<[LocaleMessageSchema], SupportedLocale, false>({
  legacy: false,
  locale: 'zh-cn',
  fallbackLocale: 'en',
  messages: localeMessages,
})

export function setI18nLocale(locale: SupportedLocale) {
  i18n.global.locale.value = locale
  if (typeof document !== 'undefined') {
    document.documentElement.setAttribute('lang', locale)
  }
}

export { useI18n, en, zhCN, type LocaleMessageSchema }

<script setup lang="ts">
import { computed, type Component } from 'vue'
import { useI18n } from '@agent/locales'
import { Check, Languages, Moon, Sun, Type } from 'lucide-vue-next'
import { usePreferences } from '../../composables/usePreferences'
import type { FontSize, LocaleCode, ThemeMode } from '../../stores/globalStore'

interface Option<T> {
  value: T
  label: string
  icon?: Component
}

const { t } = useI18n()
const { theme, fontSize, locale, setTheme, setFontSize, setLocale } = usePreferences()

const themeOptions = computed<Option<ThemeMode>[]>(() => [
  { value: 'light', label: t('settings.theme.light'), icon: Sun },
  { value: 'dark', label: t('settings.theme.dark'), icon: Moon },
])

const fontSizeOptions = computed<Option<FontSize>[]>(() => [
  { value: 'sm', label: t('settings.fontSize.sm') },
  { value: 'md', label: t('settings.fontSize.md') },
  { value: 'lg', label: t('settings.fontSize.lg') },
])

const localeOptions = computed<Option<LocaleCode>[]>(() => [
  { value: 'zh-cn', label: t('settings.language.zhCN'), icon: Languages },
  { value: 'en', label: t('settings.language.en'), icon: Languages },
])

const sectionClass = 'space-y-3 border-t border-border pt-5'
const labelClass = 'text-sm font-medium text-foreground'
const hintClass = 'text-xs leading-relaxed text-muted-foreground'
const optionBaseClass =
  'flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2.5 text-xs transition-colors'

function optionClass(selected: boolean) {
  return [
    optionBaseClass,
    selected
      ? 'border-primary bg-accent text-accent-foreground'
      : 'border-border bg-background text-muted-foreground hover:bg-accent/50 hover:text-accent-foreground',
  ]
}
</script>

<template>
  <div class="space-y-5 px-6 py-5">
    <section class="space-y-3">
      <div class="space-y-1">
        <p :class="labelClass">{{ t('settings.theme.label') }}</p>
        <p :class="hintClass">{{ t('settings.theme.description') }}</p>
      </div>
      <div class="grid grid-cols-2 gap-2" role="radiogroup" :aria-label="t('settings.theme.label')">
        <button
          v-for="option in themeOptions"
          :key="option.value"
          type="button"
          role="radio"
          :aria-checked="theme === option.value"
          :class="optionClass(theme === option.value)"
          @click="setTheme(option.value)"
        >
          <component :is="option.icon" class="size-4 shrink-0" />
          <span class="truncate">{{ option.label }}</span>
          <Check v-if="theme === option.value" class="ml-auto size-3.5 shrink-0" />
        </button>
      </div>
    </section>

    <section :class="sectionClass">
      <div class="space-y-1">
        <p :class="labelClass">{{ t('settings.fontSize.label') }}</p>
        <p :class="hintClass">{{ t('settings.fontSize.description') }}</p>
      </div>
      <div class="grid grid-cols-3 gap-2" role="radiogroup" :aria-label="t('settings.fontSize.label')">
        <button
          v-for="option in fontSizeOptions"
          :key="option.value"
          type="button"
          role="radio"
          :aria-checked="fontSize === option.value"
          :class="optionClass(fontSize === option.value)"
          @click="setFontSize(option.value)"
        >
          <Type class="size-4 shrink-0" />
          <span class="truncate">{{ option.label }}</span>
        </button>
      </div>
    </section>

    <section :class="sectionClass">
      <div class="space-y-1">
        <p :class="labelClass">{{ t('settings.language.label') }}</p>
        <p :class="hintClass">{{ t('settings.language.description') }}</p>
      </div>
      <div class="grid grid-cols-2 gap-2" role="radiogroup" :aria-label="t('settings.language.label')">
        <button
          v-for="option in localeOptions"
          :key="option.value"
          type="button"
          role="radio"
          :aria-checked="locale === option.value"
          :class="optionClass(locale === option.value)"
          @click="setLocale(option.value)"
        >
          <component :is="option.icon" class="size-4 shrink-0" />
          <span class="truncate">{{ option.label }}</span>
          <Check v-if="locale === option.value" class="ml-auto size-3.5 shrink-0" />
        </button>
      </div>
    </section>
  </div>
</template>

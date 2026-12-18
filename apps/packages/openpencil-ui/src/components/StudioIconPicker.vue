<script setup lang="ts">
import { ref, shallowRef, watch } from 'vue'
import { ArkPopover } from '@agent/design-system'
import { useEditor } from '@open-pencil/vue'
import { Loader2, Search, Shapes } from 'lucide-vue-next'

const editor = useEditor()

const open = ref(false)
const scope = ref<'guidance' | 'all'>('guidance')
const query = ref('')
const loading = ref(false)
const inserting = ref<string | null>(null)
const iconNames = shallowRef<string[]>([])
const previewMasks = shallowRef<Record<string, string>>({})

let searchToken = 0
let debounceTimer: ReturnType<typeof setTimeout> | undefined

function toSvgMaskUrl(svgMarkup: string): string {
  const encoded = encodeURIComponent(svgMarkup)
  return `url("data:image/svg+xml,${encoded}")`
}

async function loadIcons() {
  const token = ++searchToken
  loading.value = true
  try {
    const cleanQuery = query.value.trim()
    let names: string[] = []

    if (scope.value === 'guidance') {
      if (!cleanQuery) {
        const all = await editor.iconProvider.browse('guidance')
        names = all.slice(0, 60)
      } else {
        const res = await editor.iconProvider.search(cleanQuery, {
          prefix: 'guidance',
          limit: 60,
        })
        names = res.icons
      }
    } else if (!cleanQuery) {
      const all = await editor.iconProvider.browse('guidance')
      names = all.slice(0, 60)
    } else {
      const res = await editor.iconProvider.search(cleanQuery, { limit: 60 })
      names = res.icons
    }

    if (token !== searchToken) return
    iconNames.value = names

    if (names.length > 0) {
      const missing = names.filter((n) => !(n in previewMasks.value))
      if (missing.length > 0) {
        const previews = await editor.iconProvider.previews(missing).catch(() => new Map<string, string>())
        if (token !== searchToken) return
        const nextMasks = { ...previewMasks.value }
        for (const [iconName, svg] of previews.entries()) {
          nextMasks[iconName] = toSvgMaskUrl(svg)
        }
        previewMasks.value = nextMasks
      }
    }
  } finally {
    if (token === searchToken) {
      loading.value = false
    }
  }
}

function handleOpenChange(details: { open: boolean }) {
  open.value = details.open
  if (details.open && iconNames.value.length === 0) {
    void loadIcons()
  }
}

watch([query, scope], () => {
  if (!open.value) return
  if (debounceTimer) clearTimeout(debounceTimer)
  debounceTimer = setTimeout(() => {
    void loadIcons()
  }, 150)
})

async function handlePickIcon(name: string) {
  if (inserting.value) return
  inserting.value = name
  try {
    const isDark =
      typeof document !== 'undefined' && document.documentElement.classList.contains('dark')
    const defaultTint = isDark
      ? { r: 0.91, g: 0.88, b: 0.93, a: 1 }
      : { r: 0.11, g: 0.1, b: 0.13, a: 1 }
    await editor.insertIcon(name, defaultTint)
    open.value = false
  } finally {
    inserting.value = null
  }
}

function shortLabel(fullName: string): string {
  const colon = fullName.indexOf(':')
  return colon > 0 ? fullName.slice(colon + 1) : fullName
}
</script>

<template>
  <ArkPopover.Root
    :open="open"
    :positioning="{ placement: 'top', gutter: 10 }"
    @open-change="handleOpenChange"
  >
    <ArkPopover.Trigger as-child>
      <button
        type="button"
        title="插入矢量图标 (内置离线 Guidance & Iconify)"
        class="flex size-8 cursor-pointer items-center justify-center rounded-xl transition-all duration-150"
        :class="
          open
            ? 'bg-primary text-primary-foreground shadow-sm'
            : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground'
        "
      >
        <Shapes class="size-4" />
      </button>
    </ArkPopover.Trigger>

    <ArkPopover.Positioner class="z-50">
      <ArkPopover.Content
        class="flex w-76 flex-col gap-2 rounded-2xl border border-border bg-popover p-2.5 text-popover-foreground shadow-xl outline-none"
      >
        <div class="flex items-center justify-between gap-2">
          <span class="text-xs font-semibold text-foreground">Iconify 矢量图标</span>
          <div class="flex items-center rounded-md bg-muted p-0.5 text-[11px]">
            <button
              type="button"
              class="cursor-pointer rounded px-2 py-0.5 font-medium transition-colors"
              :class="
                scope === 'guidance'
                  ? 'bg-card text-primary shadow-2xs'
                  : 'text-muted-foreground hover:text-foreground'
              "
              @click="scope = 'guidance'"
            >
              Guidance (离线)
            </button>
            <button
              type="button"
              class="cursor-pointer rounded px-2 py-0.5 font-medium transition-colors"
              :class="
                scope === 'all'
                  ? 'bg-card text-primary shadow-2xs'
                  : 'text-muted-foreground hover:text-foreground'
              "
              @click="scope = 'all'"
            >
              全库
            </button>
          </div>
        </div>

        <div class="relative flex items-center">
          <Search class="pointer-events-none absolute left-2.5 size-3.5 text-muted-foreground" />
          <input
            v-model="query"
            type="text"
            :placeholder="
              scope === 'guidance'
                ? '搜索内置 360 个 Guidance 图标…'
                : '搜索 Iconify (如 arrow, bell, user)…'
            "
            class="h-8 w-full rounded-lg border border-border bg-muted/40 pr-2.5 pl-8 text-xs text-foreground outline-none transition-colors focus-visible:border-primary focus-visible:bg-card"
          />
        </div>

        <div
          v-if="loading && iconNames.length === 0"
          class="flex h-48 items-center justify-center gap-1.5 text-xs text-muted-foreground"
        >
          <Loader2 class="size-3.5 animate-spin text-primary" />
          <span>加载图标中…</span>
        </div>

        <div
          v-else-if="iconNames.length === 0"
          class="flex h-48 items-center justify-center px-4 text-center text-xs text-muted-foreground"
        >
          未找到匹配图标，试试英文关键词（如 arrow、alarm、bank、user）
        </div>

        <div
          v-else
          class="grid max-h-56 grid-cols-6 gap-1 overflow-y-auto pr-0.5"
        >
          <button
            v-for="name in iconNames"
            :key="name"
            type="button"
            :title="name"
            :disabled="Boolean(inserting)"
            class="flex aspect-square cursor-pointer flex-col items-center justify-center rounded-lg border border-transparent text-foreground transition-colors hover:border-border hover:bg-accent hover:text-primary disabled:opacity-45"
            @click="handlePickIcon(name)"
          >
            <Loader2 v-if="inserting === name" class="size-4 animate-spin text-primary" />
            <span
              v-else-if="previewMasks[name]"
              class="inline-block size-4.5 bg-current"
              :style="{
                maskImage: previewMasks[name],
                WebkitMaskImage: previewMasks[name],
                maskSize: 'contain',
                maskRepeat: 'no-repeat',
                maskPosition: 'center',
              }"
            />
            <span v-else class="max-w-full truncate px-0.5 text-[9px] text-muted-foreground">
              {{ shortLabel(name) }}
            </span>
          </button>
        </div>
      </ArkPopover.Content>
    </ArkPopover.Positioner>
  </ArkPopover.Root>
</template>

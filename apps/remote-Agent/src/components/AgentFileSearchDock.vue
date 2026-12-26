<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { FileText, Search, X } from 'lucide-vue-next'
import type { FileNode } from '@agent/fs-node/client'
import { useI18n } from '@agent/locales'
import { useAgentWorkspace } from '../composables/useAgentWorkspace'
import {
  matchMentions,
  splitHighlight,
  type MentionFile,
} from '../composables/useFileMentions'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import '../bootstrap'

const { t } = useI18n()
const projectStore = useAgentProjectStore()
const { hasProject } = storeToRefs(projectStore)
const { nodes, activePath, revealAndOpenFile } = useAgentWorkspace()

const containerRef = ref<HTMLElement>()
const inputRef = ref<HTMLInputElement>()
const popoverInputRef = ref<HTMLInputElement>()
const dropdownRef = ref<HTMLElement>()

const query = ref('')
const open = ref(false)
const activeIndex = ref(0)
const dropdownPos = ref({ top: 44, left: 0, width: 360 })

const isMac =
  typeof navigator !== 'undefined' && /Mac|iPhone|iPad|iPod/i.test(navigator.platform)
const shortcutLabel = isMac ? '⌘K' : 'Ctrl K'

function flattenTree(treeNodes: FileNode[], directory: string, out: MentionFile[]): void {
  for (const node of treeNodes) {
    const subDir = `${directory === '/' ? '' : directory}/${node.name}`
    if (node.type === 'directory') {
      flattenTree(node.children ?? [], subDir, out)
    } else {
      out.push({ path: node.path, name: node.name, directory })
    }
  }
}

const allFiles = computed<MentionFile[]>(() => {
  const list: MentionFile[] = []
  flattenTree(nodes.value, '/', list)
  return list
})

const matches = computed(() => matchMentions(allFiles.value, query.value, 30))

watch(matches, () => {
  activeIndex.value = 0
})

function syncDropdownPosition() {
  const el = containerRef.value
  if (!el) return
  const rect = el.getBoundingClientRect()
  const width = Math.min(Math.max(rect.width, 320), window.innerWidth - 24)
  const left = Math.max(12, Math.min(rect.left - (width - rect.width) / 2, window.innerWidth - width - 12))
  dropdownPos.value = {
    top: Math.round(rect.bottom + 6),
    left: Math.round(left),
    width: Math.round(width),
  }
}

function openSearch() {
  syncDropdownPosition()
  open.value = true
  activeIndex.value = 0
  void nextTick(() => {
    const inlineInput = inputRef.value
    if (inlineInput && inlineInput.offsetParent !== null) {
      inlineInput.focus()
    } else {
      popoverInputRef.value?.focus()
    }
  })
}

function closeSearch() {
  open.value = false
  inputRef.value?.blur()
  popoverInputRef.value?.blur()
}

function clearQuery() {
  query.value = ''
  activeIndex.value = 0
  const inlineInput = inputRef.value
  if (inlineInput && inlineInput.offsetParent !== null) {
    inlineInput.focus()
  } else {
    popoverInputRef.value?.focus()
  }
}

async function pickFile(file: MentionFile) {
  closeSearch()
  query.value = ''
  await revealAndOpenFile(file.path)
}

function onInputKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.preventDefault()
    closeSearch()
    return
  }
  if (!open.value) open.value = true
  const total = matches.value.length
  if (event.key === 'ArrowDown') {
    event.preventDefault()
    if (total > 0) activeIndex.value = (activeIndex.value + 1) % total
  } else if (event.key === 'ArrowUp') {
    event.preventDefault()
    if (total > 0) activeIndex.value = (activeIndex.value - 1 + total) % total
  } else if (event.key === 'Enter') {
    event.preventDefault()
    const target = matches.value[activeIndex.value]
    if (target) void pickFile(target)
  }
}

function onGlobalKeydown(event: KeyboardEvent) {
  if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault()
    if (open.value) {
      closeSearch()
    } else {
      openSearch()
    }
  }
}

function onGlobalPointerDown(event: PointerEvent) {
  if (!open.value) return
  const target = event.target as Node | null
  if (!target) return
  if (containerRef.value?.contains(target) || dropdownRef.value?.contains(target)) return
  open.value = false
}

onMounted(() => {
  void projectStore.initialize()
  window.addEventListener('keydown', onGlobalKeydown)
  window.addEventListener('pointerdown', onGlobalPointerDown)
  window.addEventListener('resize', syncDropdownPosition)
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onGlobalKeydown)
  window.removeEventListener('pointerdown', onGlobalPointerDown)
  window.removeEventListener('resize', syncDropdownPosition)
})
</script>

<template>
  <div ref="containerRef" class="relative flex items-center">
    <!-- 窄窗口 (< md) 收敛为图标按钮 -->
    <button
      type="button"
      class="inline-flex h-7 w-7 cursor-pointer items-center justify-center rounded-lg border text-xs transition-colors md:hidden"
      :class="
        open
          ? 'border-primary/60 bg-background text-primary ring-2 ring-primary/15'
          : 'border-border/80 bg-muted/45 text-muted-foreground hover:border-border hover:bg-muted/70 hover:text-foreground'
      "
      :title="`${t('agent.topBar.searchPlaceholder')} (${shortcutLabel})`"
      :aria-label="t('agent.topBar.searchPlaceholder')"
      @click="openSearch"
    >
      <Search class="size-3.5 shrink-0" />
    </button>

    <!-- 常规宽度 (>= md) 展示完整搜索框 -->
    <div
      class="hidden h-7 w-[min(340px,30vw)] min-w-[180px] items-center gap-2 rounded-full border px-3 text-xs transition-colors md:flex"
      :class="
        open
          ? 'border-primary/60 bg-background ring-2 ring-primary/15'
          : 'border-border/80 bg-muted/45 hover:border-border hover:bg-muted/70'
      "
      @click="openSearch"
    >
      <Search class="size-3.5 shrink-0 text-muted-foreground" />
      <input
        ref="inputRef"
        v-model="query"
        type="text"
        spellcheck="false"
        autocomplete="off"
        :placeholder="t('agent.topBar.searchPlaceholder')"
        class="min-w-0 flex-1 bg-transparent text-xs text-foreground outline-none placeholder:text-muted-foreground/75"
        @focus="openSearch"
        @input="open = true"
        @keydown="onInputKeydown"
      />
      <button
        v-if="query"
        type="button"
        class="flex size-4 shrink-0 cursor-pointer items-center justify-center rounded-full text-muted-foreground hover:bg-accent hover:text-foreground"
        @click.stop="clearQuery"
      >
        <X class="size-3" />
      </button>
      <kbd
        v-else
        class="hidden shrink-0 rounded border border-border/80 bg-background/80 px-1.5 py-0.5 font-mono text-[10px] leading-none text-muted-foreground lg:inline"
      >
        {{ shortcutLabel }}
      </kbd>
    </div>

    <Teleport to="body">
      <div
        v-if="open"
        ref="dropdownRef"
        class="fixed z-50 overflow-hidden rounded-xl border border-border bg-popover text-popover-foreground shadow-lg"
        :style="{
          top: `${dropdownPos.top}px`,
          left: `${dropdownPos.left}px`,
          width: `${dropdownPos.width}px`,
        }"
      >
        <!-- 窄窗口 (< md) 在浮层顶部提供输入框 -->
        <div class="flex items-center gap-2 border-b border-border px-3 py-2 md:hidden">
          <Search class="size-3.5 shrink-0 text-muted-foreground" />
          <input
            ref="popoverInputRef"
            v-model="query"
            type="text"
            spellcheck="false"
            autocomplete="off"
            :placeholder="t('agent.topBar.searchPlaceholder')"
            class="min-w-0 flex-1 bg-transparent text-xs text-foreground outline-none placeholder:text-muted-foreground/75"
            @keydown="onInputKeydown"
          />
          <button
            v-if="query"
            type="button"
            class="flex size-4 shrink-0 cursor-pointer items-center justify-center rounded-full text-muted-foreground hover:bg-accent hover:text-foreground"
            @click.stop="clearQuery"
          >
            <X class="size-3" />
          </button>
        </div>
        <div v-if="!hasProject" class="px-3.5 py-5 text-center text-xs text-muted-foreground">
          {{ t('agent.topBar.searchNoProject') }}
        </div>

        <div v-else-if="matches.length === 0" class="px-3.5 py-5 text-center text-xs text-muted-foreground">
          {{ t('agent.topBar.searchEmpty') }}
        </div>

        <ul v-else class="max-h-72 overflow-y-auto p-1.5" role="listbox">
          <li
            v-for="(file, idx) in matches"
            :key="file.path"
            role="option"
            :aria-selected="idx === activeIndex"
            class="flex cursor-pointer items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-xs transition-colors"
            :class="
              idx === activeIndex
                ? 'bg-accent text-accent-foreground'
                : 'text-foreground hover:bg-accent/60'
            "
            @mouseenter="activeIndex = idx"
            @click="void pickFile(file)"
          >
            <div class="flex min-w-0 items-center gap-2">
              <FileText
                class="size-3.5 shrink-0"
                :class="file.path === activePath ? 'text-primary' : 'text-muted-foreground'"
              />
              <span class="truncate font-mono text-xs">
                <span
                  v-for="(seg, sIdx) in splitHighlight(file.name, query)"
                  :key="sIdx"
                  :class="seg.hit ? 'font-semibold text-primary' : ''"
                >{{ seg.text }}</span>
              </span>
            </div>
            <span
              v-if="file.directory !== '/'"
              class="max-w-[45%] shrink-0 truncate font-mono text-[11px] text-muted-foreground"
            >
              {{ file.directory.slice(1) }}
            </span>
          </li>
        </ul>
      </div>
    </Teleport>
  </div>
</template>

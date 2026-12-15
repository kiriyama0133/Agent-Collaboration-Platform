<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import {
  Accordion,
  ArkDialog,
  Badge,
  Button,
  Drawer,
  SearchInput,
  Switch,
  Tabs,
  toaster,
  type AccordionSection,
  type TabItem,
} from '@agent/design-system'
import { MarkdownRender } from '@agent/design-system/markdown'
import { useI18n } from '@agent/locales'
import type { McpPluginDescriptorDto } from '@agent/api-client'
import type { InstalledRemoteAppDto } from '@agent/platform'
import type { McpServerRecord } from '@agent/tools'
import {
  AlertCircle,
  BookOpen,
  Blocks,
  Download,
  PackagePlus,
  Plug,
  Plus,
  RotateCcw,
  Settings2,
  Trash2,
  Wrench,
  X,
} from 'lucide-vue-next'
import {
  useToolsCatalog,
  type BuiltinPluginEntry,
  type UpsertMcpPayload,
} from '../composables/useToolsCatalog'
import { useRemoteAppsCatalog } from '../composables/useRemoteAppsCatalog'
import PluginConfigDialog from './PluginConfigDialog.vue'

const { t } = useI18n()

const activeTab = ref<'builtin' | 'apps' | 'mcp'>('builtin')
const dialogOpen = ref(false)
const dialogMode = ref<'builtin' | 'mcp'>('builtin')
const activeBuiltin = ref<BuiltinPluginEntry | undefined>(undefined)
const activeMcpPlugin = ref<McpPluginDescriptorDto | undefined>(undefined)
const editingMcpRecord = ref<McpServerRecord | undefined>(undefined)

// 拖拽安装遮罩、安装忙碌态与错误弹窗状态
const dragDepth = ref(0)
const isDraggingOver = computed(() => dragDepth.value > 0)
const installingDrop = ref(false)
const installingPackageName = ref('')
const installErrorOpen = ref(false)
const installErrorMessage = ref('')

// 卸载/移除确认弹窗状态
type PendingRemoveTarget =
  | { kind: 'builtin'; id: string; name: string }
  | { kind: 'remote-app'; id: string; name: string }
  | { kind: 'mcp'; id: string; name: string }

const confirmRemoveOpen = ref(false)
const removingTool = ref(false)
const pendingRemove = ref<PendingRemoveTarget | null>(null)

// 微应用 README 详情抽屉 & OTA 安装状态
const readmeOpen = ref(false)
const readmeTitle = ref('')
const readmeContent = ref('')
const otaUrl = ref('')
const installingOta = ref(false)
const isInstallingBusy = computed(() => installingDrop.value || installingOta.value)

const {
  searchQuery,
  installedBuiltin,
  availableBuiltin,
  installedMcp,
  availablePlugins,
  refreshBackendPlugins,
  installDroppedFile,
  saveBuiltinPlugin,
  toggleBuiltinPlugin,
  uninstallBuiltinPlugin,
  upsertMcpServer,
  toggleMcpServer,
  removeMcpServer,
} = useToolsCatalog()

let mcpLoadedOnce = false
watch(activeTab, (tab) => {
  if (tab === 'mcp' && !mcpLoadedOnce) {
    mcpLoadedOnce = true
    void refreshBackendPlugins()
  }
})

const {
  hasRemoteAppsBridge,
  filteredRemoteApps,
  installDroppedRemoteApp,
  installRemoteAppFromUrl,
  toggleRemoteApp,
  rollbackRemoteApp,
  uninstallRemoteApp,
  readRemoteAppReadme,
} = useRemoteAppsCatalog(() => installedBuiltin.value, searchQuery)

const tabItems = computed<TabItem[]>(() => [
  { value: 'builtin', label: t('tools.tabs.builtin'), icon: Wrench },
  { value: 'apps', label: '扩展微应用', icon: Blocks },
  { value: 'mcp', label: t('tools.tabs.mcp'), icon: Plug },
])

const builtinSections = computed<AccordionSection[]>(() => [
  {
    value: 'installed',
    title: t('tools.groups.installed'),
    description: t('tools.groups.installedDesc'),
    badge: installedBuiltin.value.length,
  },
  {
    value: 'available',
    title: t('tools.groups.available'),
    description: t('tools.groups.availableDesc'),
    badge: availableBuiltin.value.length,
  },
])

const mcpSections = computed<AccordionSection[]>(() => [
  {
    value: 'installed',
    title: t('tools.groups.installed'),
    description: t('tools.groups.installedDesc'),
    badge: installedMcp.value.length,
  },
  {
    value: 'available',
    title: t('tools.groups.available'),
    description: t('tools.groups.availableDesc'),
    badge: availablePlugins.value.length,
  },
])

function openEditBuiltin(entry: BuiltinPluginEntry) {
  dialogMode.value = 'builtin'
  activeBuiltin.value = entry
  activeMcpPlugin.value = undefined
  editingMcpRecord.value = undefined
  dialogOpen.value = true
}

function openInstallMcpPlugin(plugin: McpPluginDescriptorDto) {
  dialogMode.value = 'mcp'
  activeBuiltin.value = undefined
  editingMcpRecord.value = undefined
  activeMcpPlugin.value = plugin
  dialogOpen.value = true
}

function openCustomMcp() {
  dialogMode.value = 'mcp'
  activeBuiltin.value = undefined
  editingMcpRecord.value = undefined
  activeMcpPlugin.value = undefined
  dialogOpen.value = true
}

function openEditMcp(record: McpServerRecord) {
  dialogMode.value = 'mcp'
  activeBuiltin.value = undefined
  editingMcpRecord.value = record
  activeMcpPlugin.value = availablePlugins.value.find((p) => p.id === record.pluginId)
  dialogOpen.value = true
}

async function handleSaveBuiltin(
  pluginId: string,
  config: Record<string, string | number | boolean>
) {
  await saveBuiltinPlugin(pluginId, config, true)
  dialogOpen.value = false
  toaster.success({ title: t('tools.mcpForm.saved') })
}

function requestUninstallBuiltin(entry: BuiltinPluginEntry) {
  pendingRemove.value = {
    kind: 'builtin',
    id: entry.manifest.id,
    name: entry.manifest.name,
  }
  confirmRemoveOpen.value = true
}

function requestRemoveMcp(record: McpServerRecord) {
  pendingRemove.value = {
    kind: 'mcp',
    id: record.id,
    name: record.name,
  }
  confirmRemoveOpen.value = true
}

async function confirmRemove() {
  const target = pendingRemove.value
  if (!target || removingTool.value) return

  removingTool.value = true
  try {
    if (target.kind === 'builtin') {
      const result = await uninstallBuiltinPlugin(target.id)
      confirmRemoveOpen.value = false
      pendingRemove.value = null
      if (result.ok) {
        toaster.success({ title: t('tools.confirmRemove.success', { name: target.name }) })
      } else {
        toaster.error({
          title: t('tools.confirmRemove.failed', { name: target.name }),
          description: result.error,
        })
      }
      return
    }

    if (target.kind === 'remote-app') {
      const removed = await uninstallRemoteApp(target.id)
      confirmRemoveOpen.value = false
      pendingRemove.value = null
      if (removed) {
        toaster.success({ title: `已卸载扩展微应用「${target.name}」` })
      } else {
        toaster.error({ title: `卸载「${target.name}」失败` })
      }
      return
    }

    const removed = removeMcpServer(target.id)
    confirmRemoveOpen.value = false
    pendingRemove.value = null
    if (removed) {
      toaster.success({ title: t('tools.confirmRemove.mcpSuccess', { name: target.name }) })
    } else {
      toaster.error({ title: t('tools.confirmRemove.failed', { name: target.name }) })
    }
  } finally {
    removingTool.value = false
  }
}

function hasFilePayload(event: DragEvent): boolean {
  const types = event.dataTransfer?.types
  if (!types) return false
  return Array.from(types).includes('Files')
}

function handleDragEnter(event: DragEvent) {
  if (isInstallingBusy.value || !hasFilePayload(event)) return
  dragDepth.value += 1
}

function handleDragOver(event: DragEvent) {
  if (isInstallingBusy.value || !hasFilePayload(event)) return
  if (event.dataTransfer) {
    event.dataTransfer.dropEffect = 'copy'
  }
}

function handleDragLeave(event: DragEvent) {
  if (isInstallingBusy.value || !hasFilePayload(event)) return
  dragDepth.value = Math.max(0, dragDepth.value - 1)
}

const MIN_INSTALL_MASK_MS = 350

async function handleDrop(event: DragEvent) {
  dragDepth.value = 0
  if (isInstallingBusy.value) return
  const file = event.dataTransfer?.files?.[0]
  if (!file) return

  installingPackageName.value = file.name || ''
  installingDrop.value = true
  const startedAt = performance.now()
  await nextTick()

  try {
    // 若用户在「扩展微应用」页签拖入，优先按微应用安装；否则先按工具插件尝试，未找到 manifest.json 自动回退微应用安装
    if (activeTab.value === 'apps') {
      const appResult = await installDroppedRemoteApp(file)
      const waitMs = MIN_INSTALL_MASK_MS - (performance.now() - startedAt)
      if (waitMs > 0) await new Promise((resolve) => setTimeout(resolve, waitMs))

      if (appResult.ok) {
        toaster.success({
          title: `已安装扩展微应用「${appResult.app.manifest.name}」v${appResult.app.activeVersion}`,
        })
        return
      }
      installErrorMessage.value = appResult.error
      installErrorOpen.value = true
      return
    }

    const result = await installDroppedFile(file)
    if (result.ok) {
      const waitMs = MIN_INSTALL_MASK_MS - (performance.now() - startedAt)
      if (waitMs > 0) await new Promise((resolve) => setTimeout(resolve, waitMs))

      activeTab.value = 'builtin'
      toaster.success({
        title: result.upgraded
          ? t('tools.dropInstall.upgraded', {
              name: result.plugin.manifest.name,
              version: result.plugin.manifest.version,
            })
          : t('tools.dropInstall.installed', { name: result.plugin.manifest.name }),
      })
      return
    }

    // 智能识别：若是含 app.manifest.json 的扩展微应用包，自动走微应用安装通道
    if (result.error.includes('manifest.json')) {
      const appResult = await installDroppedRemoteApp(file)
      if (appResult.ok) {
        const waitMs = MIN_INSTALL_MASK_MS - (performance.now() - startedAt)
        if (waitMs > 0) await new Promise((resolve) => setTimeout(resolve, waitMs))

        activeTab.value = 'apps'
        toaster.success({
          title: `已安装扩展微应用「${appResult.app.manifest.name}」v${appResult.app.activeVersion}`,
        })
        return
      }
    }

    const waitMs = MIN_INSTALL_MASK_MS - (performance.now() - startedAt)
    if (waitMs > 0) await new Promise((resolve) => setTimeout(resolve, waitMs))
    installErrorMessage.value = result.error
    installErrorOpen.value = true
  } finally {
    installingDrop.value = false
    installingPackageName.value = ''
  }
}

async function openRemoteReadme(app: InstalledRemoteAppDto) {
  readmeTitle.value = `${app.manifest.name} v${app.activeVersion}`
  const md = await readRemoteAppReadme(app.id)
  readmeContent.value = md || `> 该微应用未附带 \`README.md\`。\n\n${app.manifest.description}`
  readmeOpen.value = true
}

async function handleRollbackRemoteApp(app: InstalledRemoteAppDto) {
  const result = await rollbackRemoteApp(app.id)
  if (result.ok) {
    toaster.success({
      title: `已回滚「${result.app.manifest.name}」至 v${result.app.activeVersion}`,
    })
  } else {
    toaster.error({ title: '回滚失败', description: result.error })
  }
}

async function handleOtaInstall() {
  const url = otaUrl.value.trim()
  if (!url || isInstallingBusy.value) return
  installingPackageName.value = url.split('/').pop()?.split('?')[0] ?? url
  installingOta.value = true
  await nextTick()
  try {
    const result = await installRemoteAppFromUrl(url)
    if (result.ok) {
      otaUrl.value = ''
      toaster.success({
        title: `OTA 安装成功：「${result.app.manifest.name}」v${result.app.activeVersion}`,
      })
    } else {
      toaster.error({ title: 'OTA 安装失败', description: result.error })
    }
  } finally {
    installingOta.value = false
    installingPackageName.value = ''
  }
}

function handleSaveMcp(payload: UpsertMcpPayload) {
  const result = upsertMcpServer(payload)
  if (!result.ok) {
    toaster.error({ title: t('tools.mcpForm.invalidConfig'), description: result.error })
    return
  }

  dialogOpen.value = false
  toaster.success({ title: t('tools.mcpForm.saved') })
}
</script>

<template>
  <div
    class="relative flex h-full w-full flex-col bg-background text-foreground"
    @dragenter.prevent="handleDragEnter"
    @dragover.prevent="handleDragOver"
    @dragleave.prevent="handleDragLeave"
    @drop.prevent="handleDrop"
  >
    <!-- 安装进行中轻量覆盖遮罩层 -->
    <div
      v-if="isInstallingBusy"
      class="install-busy-overlay"
      role="status"
      aria-live="polite"
      aria-busy="true"
      :aria-label="t('tools.dropInstall.busyAriaLabel')"
    >
      <div class="install-spinner-wrap">
        <svg class="spinner-ring" viewBox="0 0 48 48" fill="none" aria-hidden="true">
          <circle
            class="spinner-track"
            cx="24"
            cy="24"
            r="22"
            stroke-width="2"
          />
          <circle
            class="spinner-arc"
            cx="24"
            cy="24"
            r="22"
            stroke-width="2"
            stroke-linecap="round"
            stroke-dasharray="42 98"
          />
        </svg>

        <div class="spinner-core">
          <svg width="16" height="16" viewBox="0 0 20 20" fill="none" aria-hidden="true">
            <rect x="3" y="3" width="6" height="6" rx="1.5" stroke="currentColor" stroke-width="1.6" />
            <rect
              class="microapp-icon-tile"
              x="11.5"
              y="2.5"
              width="6"
              height="6"
              rx="1.5"
              transform="rotate(12 11.5 2.5)"
              stroke="currentColor"
              stroke-width="1.6"
            />
            <rect x="3" y="11" width="6" height="6" rx="1.5" stroke="currentColor" stroke-width="1.6" />
            <rect x="11" y="11" width="6" height="6" rx="1.5" stroke="currentColor" stroke-width="1.6" />
          </svg>
        </div>
      </div>

      <div class="install-text-group">
        <div class="install-title">
          {{ t('tools.dropInstall.busyTitle') }}<span class="install-dots" aria-hidden="true"><span>.</span><span>.</span><span>.</span></span>
        </div>
        <div class="install-subtitle">
          {{
            installingPackageName
              ? t('tools.dropInstall.busySubtitleNamed', { name: installingPackageName })
              : t('tools.dropInstall.busySubtitle')
          }}
        </div>
      </div>
    </div>

    <!-- 拖拽安装全窗口遮罩层 -->
    <div
      v-else-if="isDraggingOver"
      class="pointer-events-none absolute inset-0 z-50 flex items-center justify-center bg-background/80 p-6 backdrop-blur-sm"
    >
      <div
        class="flex h-full w-full flex-col items-center justify-center gap-3 rounded-2xl border-2 border-dashed border-primary bg-primary/5 px-6 text-center"
      >
        <div class="flex size-14 items-center justify-center rounded-2xl bg-primary/10 text-primary">
          <PackagePlus class="size-7" />
        </div>
        <p class="text-lg font-semibold tracking-tight text-foreground">
          {{ t('tools.dropInstall.hint') }}
        </p>
        <p class="max-w-sm text-xs text-muted-foreground">
          {{ t('tools.dropInstall.subhint') }}
        </p>
      </div>
    </div>

    <!-- 顶部栏 -->
    <header class="flex shrink-0 flex-wrap items-center justify-between gap-3 border-b border-border px-6 py-4">
      <div class="min-w-0">
        <h1 class="text-base font-semibold tracking-tight">{{ t('tools.title') }}</h1>
        <p class="mt-0.5 text-xs text-muted-foreground">{{ t('tools.subtitle') }}</p>
      </div>

      <div class="flex items-center gap-2">
        <SearchInput
          v-model="searchQuery"
          :placeholder="t('tools.searchPlaceholder')"
          :debounce-ms="250"
          class="w-64"
        />

        <Button v-if="activeTab === 'mcp'" size="sm" @click="openCustomMcp">
          <Plus class="size-3.5" />
          {{ t('tools.actions.addCustomMcp') }}
        </Button>
      </div>
    </header>

    <!-- Tab 切换 + 手风琴内容区 -->
    <div class="flex min-h-0 flex-1 flex-col overflow-hidden px-6 pt-4">
      <Tabs
        :model-value="activeTab"
        :items="tabItems"
        variant="line"
        @update:model-value="(val) => (activeTab = val as 'builtin' | 'apps' | 'mcp')"
      />

      <div class="min-h-0 flex-1 overflow-y-auto py-4">
        <!-- 自有工具 Tab -->
        <Accordion
          v-if="activeTab === 'builtin'"
          :items="builtinSections"
          :default-value="['installed', 'available']"
        >
          <template #installed>
            <p v-if="installedBuiltin.length === 0" class="py-3 text-center text-xs text-muted-foreground">
              {{ searchQuery ? t('tools.emptySearch') : t('tools.emptyInstalled') }}
            </p>
            <div v-else class="grid gap-3 sm:grid-cols-2">
              <div
                v-for="entry in installedBuiltin"
                :key="entry.manifest.id"
                class="flex flex-col justify-between gap-3 rounded-xl border border-border bg-card p-4"
              >
                <div class="flex items-start gap-3">
                  <div
                    class="flex size-10 shrink-0 items-center justify-center overflow-hidden rounded-lg border border-border bg-muted/50"
                  >
                    <img
                      v-if="entry.manifest.icon && /^(data:|https?:|\/)/.test(entry.manifest.icon)"
                      :src="entry.manifest.icon"
                      :alt="entry.manifest.name"
                      class="size-6 object-contain"
                    />
                    <Wrench v-else class="size-5 text-primary" />
                  </div>

                  <div class="min-w-0 flex-1">
                    <div class="flex items-center justify-between gap-2">
                      <span class="truncate text-sm font-semibold text-foreground">{{ entry.manifest.name }}</span>
                      <div class="flex shrink-0 items-center gap-1">
                        <Badge variant="secondary">v{{ entry.manifest.version }}</Badge>
                        <Badge variant="outline">{{ entry.manifest.runtime }}</Badge>
                      </div>
                    </div>
                    <p class="mt-1 text-xs leading-relaxed text-muted-foreground">
                      {{ entry.manifest.description }}
                    </p>
                    <div class="mt-1.5 flex flex-wrap items-center gap-1">
                      <Badge
                        v-for="platform in entry.manifest.platforms"
                        :key="platform"
                        variant="secondary"
                        class="text-[10px]"
                      >
                        {{ platform }}
                      </Badge>
                      <Badge
                        v-for="appId in entry.manifest.appIds"
                        :key="appId"
                        variant="outline"
                        class="font-mono text-[10px]"
                      >
                        {{ appId }}
                      </Badge>
                    </div>
                    <div
                      v-if="entry.manifest.guid"
                      class="mt-1 truncate font-mono text-[10px] text-muted-foreground/80"
                      :title="entry.manifest.guid"
                    >
                      GUID: {{ entry.manifest.guid }}
                    </div>
                    <div
                      v-if="entry.manifest.dependencies?.length"
                      class="mt-1 flex flex-wrap items-center gap-1"
                    >
                      <Badge
                        v-for="dep in entry.manifest.dependencies"
                        :key="`${dep.id}:${dep.guid}`"
                        variant="outline"
                        class="font-mono text-[10px] text-amber-600 dark:text-amber-400"
                        :title="`前置依赖: ${dep.name ?? dep.id} · GUID: ${dep.guid}`"
                      >
                        requires {{ dep.id }}
                      </Badge>
                    </div>
                  </div>
                </div>

                <div class="flex items-center justify-between gap-2 border-t border-border/60 pt-2.5">
                  <span class="truncate font-mono text-[11px] text-muted-foreground">
                    {{ entry.manifest.id }}
                  </span>
                  <div class="flex shrink-0 items-center gap-2">
                    <Switch
                      :model-value="entry.enabled"
                      :aria-label="entry.enabled ? t('tools.actions.enable') : t('tools.actions.disable')"
                      @update:model-value="toggleBuiltinPlugin(entry.manifest.id)"
                    />
                    <Button
                      variant="ghost"
                      size="icon"
                      class="h-8 w-8"
                      :title="t('tools.actions.edit')"
                      @click="openEditBuiltin(entry)"
                    >
                      <Settings2 class="size-4" />
                    </Button>
                    <Button
                      variant="ghost"
                      size="icon"
                      class="h-8 w-8 text-destructive hover:text-destructive"
                      :title="t('tools.actions.remove')"
                      @click="requestUninstallBuiltin(entry)"
                    >
                      <Trash2 class="size-4" />
                    </Button>
                  </div>
                </div>
              </div>
            </div>
          </template>

          <template #available>
            <p v-if="availableBuiltin.length === 0" class="py-3 text-center text-xs text-muted-foreground">
              {{ searchQuery ? t('tools.emptySearch') : t('tools.emptyAvailable') }}
            </p>
            <div v-else class="grid gap-3 sm:grid-cols-2">
              <div
                v-for="entry in availableBuiltin"
                :key="entry.manifest.id"
                class="flex flex-col justify-between gap-3 rounded-xl border border-dashed border-border bg-card/60 p-4"
              >
                <div class="flex items-start gap-3">
                  <div
                    class="flex size-10 shrink-0 items-center justify-center overflow-hidden rounded-lg border border-border bg-muted/40"
                  >
                    <img
                      v-if="entry.manifest.icon && /^(data:|https?:|\/)/.test(entry.manifest.icon)"
                      :src="entry.manifest.icon"
                      :alt="entry.manifest.name"
                      class="size-6 object-contain"
                    />
                    <Wrench v-else class="size-5 text-muted-foreground" />
                  </div>
                  <div class="min-w-0 flex-1">
                    <div class="flex items-center justify-between gap-2">
                      <span class="truncate text-sm font-semibold text-foreground">{{ entry.manifest.name }}</span>
                      <Badge variant="outline">{{ entry.manifest.runtime }}</Badge>
                    </div>
                    <p class="mt-1 text-xs leading-relaxed text-muted-foreground">
                      {{ entry.manifest.description }}
                    </p>
                    <div class="mt-1.5 flex flex-wrap items-center gap-1">
                      <Badge
                        v-for="platform in entry.manifest.platforms"
                        :key="platform"
                        variant="secondary"
                        class="text-[10px]"
                      >
                        {{ platform }}
                      </Badge>
                      <Badge
                        v-for="appId in entry.manifest.appIds"
                        :key="appId"
                        variant="outline"
                        class="font-mono text-[10px]"
                      >
                        {{ appId }}
                      </Badge>
                    </div>
                    <div
                      v-if="entry.manifest.guid"
                      class="mt-1 truncate font-mono text-[10px] text-muted-foreground/80"
                      :title="entry.manifest.guid"
                    >
                      GUID: {{ entry.manifest.guid }}
                    </div>
                    <div
                      v-if="entry.manifest.dependencies?.length"
                      class="mt-1 flex flex-wrap items-center gap-1"
                    >
                      <Badge
                        v-for="dep in entry.manifest.dependencies"
                        :key="`${dep.id}:${dep.guid}`"
                        variant="outline"
                        class="font-mono text-[10px] text-amber-600 dark:text-amber-400"
                        :title="`前置依赖: ${dep.name ?? dep.id} · GUID: ${dep.guid}`"
                      >
                        requires {{ dep.id }}
                      </Badge>
                    </div>
                  </div>
                </div>

                <div class="flex justify-end">
                  <Button size="sm" @click="openEditBuiltin(entry)">
                    <Plus class="size-3.5" />
                    {{ t('tools.actions.install') }}
                  </Button>
                </div>
              </div>
            </div>
          </template>
        </Accordion>

        <!-- 扩展微应用 Tab（动态安装 / OTA 升级 / 回滚 / README 详情） -->
        <div v-else-if="activeTab === 'apps'" class="space-y-4">
          <div
            v-if="hasRemoteAppsBridge"
            class="flex flex-wrap items-center gap-2 rounded-xl border border-border bg-card p-3"
          >
            <input
              v-model="otaUrl"
              type="url"
              placeholder="输入微应用 .zip 的 OTA 下载地址（或直接拖入 .dist 文件夹 / .zip 包）"
              class="min-w-[240px] flex-1 rounded-lg border border-border bg-background px-3 py-1.5 text-xs text-foreground outline-none focus:border-primary"
              @keydown.enter="handleOtaInstall"
            />
            <Button size="sm" :disabled="!otaUrl.trim() || installingOta" @click="handleOtaInstall">
              <Download class="size-3.5" />
              {{ installingOta ? '安装中…' : 'OTA 安装 / 更新' }}
            </Button>
          </div>

          <p
            v-if="filteredRemoteApps.length === 0"
            class="rounded-xl border border-dashed border-border bg-card/50 py-10 text-center text-xs text-muted-foreground"
          >
            {{
              hasRemoteAppsBridge
                ? '暂无已安装的扩展微应用，直接将打包产物（.dist 目录或 .zip 包）拖入此窗口即可安装。'
                : '扩展微应用的本地安装与 OTA 更新需在桌面端环境中运行。'
            }}
          </p>

          <div v-else class="grid gap-3 md:grid-cols-2">
            <div
              v-for="app in filteredRemoteApps"
              :key="app.id"
              class="flex flex-col justify-between gap-3 rounded-xl border border-border bg-card p-4 transition-colors hover:border-border/80"
            >
              <div class="flex items-start gap-3">
                <div
                  class="flex size-10 shrink-0 items-center justify-center overflow-hidden rounded-lg border border-border bg-muted/50"
                >
                  <img
                    v-if="app.manifest.nav.icon && /^(data:|https?:|\/)/.test(app.manifest.nav.icon)"
                    :src="app.manifest.nav.icon"
                    :alt="app.manifest.name"
                    class="size-6 object-contain"
                  />
                  <Blocks v-else class="size-5 text-primary" />
                </div>

                <div class="min-w-0 flex-1">
                  <div class="flex items-center justify-between gap-2">
                    <span class="truncate text-sm font-semibold text-foreground">{{ app.manifest.name }}</span>
                    <div class="flex shrink-0 items-center gap-1">
                      <Badge variant="secondary">v{{ app.activeVersion }}</Badge>
                      <Badge variant="outline">ABI {{ app.manifest.hostApiVersion }}</Badge>
                    </div>
                  </div>
                  <p class="mt-1 text-xs leading-relaxed text-muted-foreground">
                    {{ app.manifest.description }}
                  </p>
                  <div class="mt-1.5 flex flex-wrap items-center gap-1">
                    <Badge
                      v-for="platform in app.manifest.platforms"
                      :key="platform"
                      variant="secondary"
                      class="text-[10px]"
                    >
                      {{ platform }}
                    </Badge>
                    <Badge
                      v-for="perm in app.manifest.permissions"
                      :key="perm"
                      variant="outline"
                      class="font-mono text-[10px]"
                    >
                      {{ perm }}
                    </Badge>
                  </div>
                  <div
                    class="mt-1 truncate font-mono text-[10px] text-muted-foreground/80"
                    :title="app.guid"
                  >
                    GUID: {{ app.guid }}
                  </div>
                  <div
                    v-if="app.manifest.dependencies?.length"
                    class="mt-1 flex flex-wrap items-center gap-1"
                  >
                    <Badge
                      v-for="dep in app.manifest.dependencies"
                      :key="`${dep.id}:${dep.guid}`"
                      variant="outline"
                      class="font-mono text-[10px] text-amber-600 dark:text-amber-400"
                      :title="`前置插件: ${dep.name ?? dep.id} · GUID: ${dep.guid}`"
                    >
                      requires {{ dep.id }}
                    </Badge>
                  </div>
                </div>
              </div>

              <div class="flex items-center justify-between gap-2 border-t border-border/60 pt-2.5">
                <span class="truncate font-mono text-[11px] text-muted-foreground">{{ app.id }}</span>
                <div class="flex shrink-0 items-center gap-1.5">
                  <Switch
                    :model-value="app.enabled"
                    :aria-label="app.enabled ? '禁用微应用' : '启用微应用'"
                    @update:model-value="toggleRemoteApp(app.id)"
                  />
                  <Button
                    variant="ghost"
                    size="icon"
                    class="h-8 w-8"
                    title="查看 README 文档"
                    @click="openRemoteReadme(app)"
                  >
                    <BookOpen class="size-3.5" />
                  </Button>
                  <Button
                    v-if="app.previousVersion"
                    variant="ghost"
                    size="icon"
                    class="h-8 w-8"
                    :title="`回滚至 v${app.previousVersion}`"
                    @click="handleRollbackRemoteApp(app)"
                  >
                    <RotateCcw class="size-3.5" />
                  </Button>
                  <Button
                    variant="ghost"
                    size="icon"
                    class="h-8 w-8 text-muted-foreground hover:text-destructive"
                    title="卸载微应用"
                    @click="
                      pendingRemove = { kind: 'remote-app', id: app.id, name: app.manifest.name };
                      confirmRemoveOpen = true
                    "
                  >
                    <Trash2 class="size-3.5" />
                  </Button>
                </div>
              </div>
            </div>
          </div>
        </div>

        <!-- MCP 工具 Tab -->
        <Accordion
          v-else
          :items="mcpSections"
          :default-value="['installed', 'available']"
        >
          <template #installed>
            <p v-if="installedMcp.length === 0" class="py-3 text-center text-xs text-muted-foreground">
              {{ searchQuery ? t('tools.emptySearch') : t('tools.emptyInstalled') }}
            </p>
            <div v-else class="space-y-2.5">
              <div
                v-for="record in installedMcp"
                :key="record.id"
                class="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-card p-3"
              >
                <div class="min-w-0 flex-1">
                  <div class="flex items-center gap-2">
                    <span class="truncate text-sm font-medium text-foreground">{{ record.name }}</span>
                    <Badge variant="secondary">{{ record.transportType }}</Badge>
                    <Badge v-if="record.pluginId" variant="outline">{{ record.pluginId }}</Badge>
                  </div>
                  <p class="mt-0.5 truncate font-mono text-[11px] text-muted-foreground">
                    {{ record.endpointOrCommand }}
                  </p>
                </div>

                <div class="flex shrink-0 items-center gap-2">
                  <Switch
                    :model-value="record.enabled"
                    :aria-label="record.enabled ? t('tools.actions.enable') : t('tools.actions.disable')"
                    @update:model-value="toggleMcpServer(record.id)"
                  />
                  <Button variant="ghost" size="icon" class="h-8 w-8" @click="openEditMcp(record)">
                    <Settings2 class="size-4" />
                  </Button>
                  <Button
                    variant="ghost"
                    size="icon"
                    class="h-8 w-8 text-destructive hover:text-destructive"
                    :title="t('tools.actions.remove')"
                    @click="requestRemoveMcp(record)"
                  >
                    <Trash2 class="size-4" />
                  </Button>
                </div>
              </div>
            </div>
          </template>

          <template #available>
            <p
              v-if="availablePlugins.length === 0"
              class="py-3 text-center text-xs text-muted-foreground"
            >
              {{ searchQuery ? t('tools.emptySearch') : t('tools.emptyAvailable') }}
            </p>

            <div v-else class="grid gap-3 sm:grid-cols-2">
              <div
                v-for="plugin in availablePlugins"
                :key="plugin.id"
                class="flex flex-col justify-between gap-3 rounded-lg border border-border bg-card p-4"
              >
                <div class="space-y-1.5">
                  <div class="flex items-start justify-between gap-2">
                    <h3 class="text-sm font-semibold text-foreground">{{ plugin.displayName }}</h3>
                    <Badge variant="secondary">DLL Plugin</Badge>
                  </div>
                  <p class="text-xs leading-relaxed text-muted-foreground">{{ plugin.description }}</p>
                  <p v-if="plugin.defaultEndpoint" class="truncate font-mono text-[11px] text-muted-foreground/80">
                    {{ plugin.defaultEndpoint }}
                  </p>
                </div>

                <div class="flex items-center justify-between gap-2 pt-1">
                  <div class="flex flex-wrap gap-1">
                    <Badge v-for="tr in plugin.supportedTransports" :key="tr" variant="outline">
                      {{ tr }}
                    </Badge>
                  </div>
                  <Button size="sm" @click="openInstallMcpPlugin(plugin)">
                    <Plus class="size-3.5" />
                    {{ t('tools.actions.install') }}
                  </Button>
                </div>
              </div>
            </div>
          </template>
        </Accordion>
      </div>
    </div>

    <PluginConfigDialog
      v-model:open="dialogOpen"
      :mode="dialogMode"
      :builtin-plugin="activeBuiltin"
      :mcp-plugin="activeMcpPlugin"
      :editing-mcp="editingMcpRecord"
      @save-builtin="handleSaveBuiltin"
      @save-mcp="handleSaveMcp"
    />

    <!-- 微应用 README 详情抽屉 -->
    <Drawer v-model:open="readmeOpen" side="right" size="lg" :title="readmeTitle">
      <div class="prose prose-sm dark:prose-invert max-w-none p-4">
        <MarkdownRender :content="readmeContent" />
      </div>
    </Drawer>

    <!-- 插件安装失败错误提示弹窗 -->
    <ArkDialog.Root
      :open="installErrorOpen"
      @update:open="(val: boolean) => (installErrorOpen = val)"
    >
      <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
      <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
        <ArkDialog.Content
          class="relative flex w-[min(92vw,460px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground shadow-lg outline-none"
        >
          <div class="flex items-start justify-between gap-3 border-b border-border px-5 py-4">
            <div class="flex items-center gap-2.5">
              <div class="flex size-9 shrink-0 items-center justify-center rounded-xl bg-destructive/10 text-destructive">
                <AlertCircle class="size-5" />
              </div>
              <ArkDialog.Title class="text-base font-semibold text-foreground">
                {{ t('tools.dropInstall.failedTitle') }}
              </ArkDialog.Title>
            </div>
            <ArkDialog.CloseTrigger as-child>
              <Button variant="ghost" size="icon" class="h-8 w-8">
                <X class="size-4" />
              </Button>
            </ArkDialog.CloseTrigger>
          </div>

          <div class="px-5 py-4">
            <ArkDialog.Description
              class="rounded-xl border border-destructive/20 bg-destructive/5 p-3.5 text-xs leading-relaxed text-foreground break-words"
            >
              {{ installErrorMessage }}
            </ArkDialog.Description>
          </div>

          <div class="flex justify-end border-t border-border px-5 py-3">
            <Button size="sm" @click="installErrorOpen = false">
              {{ t('tools.dropInstall.close') }}
            </Button>
          </div>
        </ArkDialog.Content>
      </ArkDialog.Positioner>
    </ArkDialog.Root>

    <!-- 卸载 / 移除二次确认弹窗 -->
    <ArkDialog.Root
      :open="confirmRemoveOpen"
      @update:open="(val: boolean) => { if (!removingTool) confirmRemoveOpen = val }"
    >
      <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
      <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
        <ArkDialog.Content
          class="relative flex w-[min(92vw,420px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground shadow-lg outline-none"
        >
          <div class="flex items-start justify-between gap-3 border-b border-border px-5 py-4">
            <div class="flex items-center gap-2.5">
              <div class="flex size-9 shrink-0 items-center justify-center rounded-xl bg-destructive/10 text-destructive">
                <Trash2 class="size-4" />
              </div>
              <ArkDialog.Title class="text-base font-semibold text-foreground">
                {{
                  pendingRemove?.kind === 'mcp'
                    ? t('tools.confirmRemove.mcpTitle')
                    : t('tools.confirmRemove.title')
                }}
              </ArkDialog.Title>
            </div>
            <ArkDialog.CloseTrigger as-child>
              <Button variant="ghost" size="icon" class="h-8 w-8" :disabled="removingTool">
                <X class="size-4" />
              </Button>
            </ArkDialog.CloseTrigger>
          </div>

          <div class="px-5 py-4">
            <ArkDialog.Description class="text-xs leading-relaxed text-muted-foreground">
              {{
                pendingRemove?.kind === 'mcp'
                  ? t('tools.confirmRemove.mcpDesc', { name: pendingRemove.name })
                  : t('tools.confirmRemove.builtinDesc', { name: pendingRemove?.name ?? '' })
              }}
            </ArkDialog.Description>
          </div>

          <div class="flex items-center justify-end gap-2 border-t border-border px-5 py-3">
            <Button
              variant="outline"
              size="sm"
              :disabled="removingTool"
              @click="confirmRemoveOpen = false"
            >
              {{ t('tools.actions.cancel') }}
            </Button>
            <Button
              variant="destructive"
              size="sm"
              :disabled="removingTool"
              @click="confirmRemove"
            >
              {{
                pendingRemove?.kind === 'mcp'
                  ? t('tools.confirmRemove.confirmMcp')
                  : t('tools.confirmRemove.confirm')
              }}
            </Button>
          </div>
        </ArkDialog.Content>
      </ArkDialog.Positioner>
    </ArkDialog.Root>
  </div>
</template>

<style scoped>
.install-busy-overlay {
  --brand-purple: #69499a;
  --brand-purple-soft: #ede9f5;
  --brand-purple-tint: #f5f2fa;
  --brand-purple-border: #e2daee;
  --overlay-bg: rgba(255, 255, 255, 0.82);

  position: absolute;
  inset: 0;
  z-index: 50;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 12px;
  background: var(--overlay-bg);
  backdrop-filter: blur(6px);
  -webkit-backdrop-filter: blur(6px);
  cursor: wait;
  user-select: none;
  pointer-events: auto;
}

:global(.dark) .install-busy-overlay {
  --brand-purple: #cbb4f6;
  --brand-purple-soft: rgba(203, 180, 246, 0.16);
  --brand-purple-tint: rgba(203, 180, 246, 0.1);
  --brand-purple-border: rgba(203, 180, 246, 0.24);
  --overlay-bg: rgba(20, 18, 24, 0.78);
}

.install-spinner-wrap {
  position: relative;
  width: 48px;
  height: 48px;
  display: flex;
  align-items: center;
  justify-content: center;
}

.spinner-ring {
  position: absolute;
  inset: 0;
  width: 48px;
  height: 48px;
  animation: spinSmooth 1.4s cubic-bezier(0.5, 0.15, 0.5, 0.85) infinite;
}

.spinner-track {
  stroke: var(--brand-purple-soft);
}

.spinner-arc {
  stroke: var(--brand-purple);
}

.spinner-core {
  width: 32px;
  height: 32px;
  border-radius: 8px;
  background: var(--brand-purple-tint);
  border: 1px solid var(--brand-purple-border);
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--brand-purple);
}

.microapp-icon-tile {
  animation: tileSoftPulse 1.6s ease-in-out infinite;
}

.install-text-group {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 2px;
  max-width: min(88%, 360px);
}

.install-title {
  font-size: 14px;
  font-weight: 500;
  color: var(--color-foreground, #1f2937);
  letter-spacing: 0.01em;
  display: inline-flex;
  align-items: baseline;
}

.install-dots {
  display: inline-flex;
  width: 15px;
  margin-left: 1px;
}

.install-dots span {
  animation: dotFade 1.4s ease-in-out infinite;
}

.install-dots span:nth-child(1) {
  animation-delay: 0s;
}

.install-dots span:nth-child(2) {
  animation-delay: 0.2s;
}

.install-dots span:nth-child(3) {
  animation-delay: 0.4s;
}

.install-subtitle {
  font-size: 12px;
  color: var(--color-muted-foreground, #6b7280);
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

@keyframes spinSmooth {
  0% {
    transform: rotate(0deg);
  }
  100% {
    transform: rotate(360deg);
  }
}

@keyframes tileSoftPulse {
  0%,
  100% {
    opacity: 1;
  }
  50% {
    opacity: 0.35;
  }
}

@keyframes dotFade {
  0%,
  20% {
    opacity: 0.2;
  }
  50% {
    opacity: 1;
  }
  80%,
  100% {
    opacity: 0.2;
  }
}

@media (prefers-reduced-motion: reduce) {
  .spinner-ring,
  .microapp-icon-tile,
  .install-dots span {
    animation: none;
  }
}
</style>

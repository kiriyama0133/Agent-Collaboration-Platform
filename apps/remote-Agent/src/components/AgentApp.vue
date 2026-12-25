<script setup lang="ts">
import { computed, defineAsyncComponent, defineComponent, h, nextTick, onMounted, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { globalStore } from '@agent/app-state'
import { useI18n } from '@agent/locales'
import {
  ArkDialog,
  Button,
  FileTree,
  Skeleton,
  SplitPane,
  toaster,
  type DropdownItem,
  type FileTreeContextAction,
  type FileTreeNode,
  type SplitterPanel,
} from '@agent/design-system'
import { createRemoteTaskReporter, useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { activateProject } from '@agent/fs'
import { detectRuntime } from '@agent/platform'
import { setActiveWorkspaceDir, type AgentFileChange } from '@agent/tools'
import {
  CircleAlert,
  ClipboardPaste,
  Copy,
  Download,
  FileText,
  FilePlus2,
  FolderPlus,
  FolderTree,
  Loader2,
  Pencil,
  RefreshCw,
  Save,
  Terminal,
  Trash2,
  X,
} from 'lucide-vue-next'
import { useAgentWorkspace } from '../composables/useAgentWorkspace'
import { useWorkspaceExport } from '../composables/useWorkspaceExport'
import { registerProjectIdFallback, setProject } from '../services/agentSession'
import { bindMafRuntime } from '../services/mafRuntime'
import { useAgentChatStore } from '../stores/agentChatStore'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import { useAgentTerminalStore } from '../stores/agentTerminalStore'
import AgentChatPanel from './AgentChatPanel.vue'
import AgentTerminalDrawer from './AgentTerminalDrawer.vue'
import EditorTabs from './EditorTabs.vue'
import '../bootstrap'

/**
 * Monaco 单独切一个异步块：文件树先出来，编辑器几百毫秒后到。
 * 同步引入会把 monaco 的全部语言包算进首屏，侧栏要等它们解析完才出现。
 */
const EditorLoading = defineComponent({
  setup: () => () =>
    h('div', { class: 'flex flex-1 flex-col gap-2 p-4' }, [
      h(Skeleton, { class: 'h-4 w-2/3' }),
      h(Skeleton, { class: 'h-4 w-1/2' }),
      h(Skeleton, { class: 'h-4 w-3/4' }),
    ]),
})

const MonacoEditor = defineAsyncComponent({
  loader: () => import('./MonacoEditor.vue'),
  loadingComponent: EditorLoading,
  delay: 0,
})

/** 模块级常量：面板数组必须稳定，否则每次渲染都会重建 splitter 状态 */
const splitPanels: SplitterPanel[] = [
  { id: 'tree', minSize: 12, maxSize: 45 },
  { id: 'work', minSize: 40 },
]
const splitDefaultSize = [22, 78]

/** 右栏再切一刀：上面编辑文件，下面留给 AI 交互 */
const workPanels: SplitterPanel[] = [
  { id: 'editor', minSize: 20 },
  { id: 'chat', minSize: 15, maxSize: 70 },
]
const workDefaultSize = [66, 34]

bindMafRuntime()
const { t } = useI18n()
const { theme } = storeToRefs(globalStore)

const projectStore = useAgentProjectStore()
const chatStore = useAgentChatStore()
chatStore.bindTaskReporter(createRemoteTaskReporter(useRemoteHost(), { appLabel: 'Agent' }))
const { hasProject, current: currentProject } = storeToRefs(projectStore)
registerProjectIdFallback(() => projectStore.currentId)

/** 导出能力由平台给出，不靠「是不是浏览器」的猜测；桌面端文件本来就在磁盘上，没有导出 */
const runtime = detectRuntime()
const isDesktop = runtime.capabilities.storage === 'native'
const { exporting, exportWorkspace } = useWorkspaceExport()

/** 终端面板：命令记录在 store 里，开关面板不影响正在跑的命令 */
const terminal = useAgentTerminalStore()
const terminalOpen = ref(false)
const terminalUnread = computed(() => terminal.sessions.some((session) => session.unread))

// 面板打开过就算已读：新输出不再点亮按钮上的圆点
watch(terminalOpen, (value) => terminal.setVisible(value), { immediate: true })

function exportArchive() {
  void exportWorkspace(currentProject.value?.name ?? 'workspace')
}

const {
  nodes,
  expanded,
  loadingPaths,
  tabs,
  activePath,
  selectedPath,
  activeName,
  clipboard,
  content,
  dirty,
  language,
  busy,
  errorKey,
  errorDetail,
  initialize,
  reset,
  reload,
  openFile,
  revealAndOpenFile,
  revealRequest,
  closeFile,
  togglePin,
  saveFile,
  createEntry,
  moveEntry,
  copyNode,
  renameNode,
  pasteNode,
  deleteEntry,
  applyExternalChange,
  clearError,
} = useAgentWorkspace()

const openTabPaths = computed(() => tabs.value.map((tab) => tab.path))

const creating = ref<'file' | 'directory' | null>(null)
const draftName = ref('')
const draftInput = ref<HTMLInputElement>()

const projectName = ref('')
const creatingProject = ref(false)

// 右键菜单：重命名与删除确认弹窗状态
const renameDialogOpen = ref(false)
const renameTarget = ref<FileTreeNode | null>(null)
const renameDraft = ref('')
const renameInput = ref<HTMLInputElement>()

const deleteDialogOpen = ref(false)
const deleteTarget = ref<{ path: string; name: string } | null>(null)

async function createProject() {
  if (creatingProject.value) return

  // 桌面端没有"起名字"这一步：弹目录选择框，名字取文件夹名
  const name = isDesktop ? '' : projectName.value.trim()
  if (!isDesktop && !name) return

  creatingProject.value = true
  try {
    // create() 内部会 open()，切换由下面的 watch 统一接管；返回 null 是用户取消了选择
    await projectStore.create(name)
    projectName.value = ''
  } finally {
    creatingProject.value = false
  }
}

const outlineButton =
  'flex h-6 w-6 cursor-pointer items-center justify-center rounded text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40'

const placeholder = computed(() =>
  creating.value === 'directory' ? t('agent.create.folderPlaceholder') : t('agent.create.filePlaceholder')
)

async function onSelect(node: FileTreeNode) {
  selectedPath.value = node.path
  if (node.type !== 'file') return
  // 换文件不会丢改动：每个标签各自留着缓冲，所以这里不再问"要不要放弃"
  await openFile(node.path)
}

async function selectTab(path: string) {
  selectedPath.value = path
  await openFile(path)
}

function normalizeWorkspacePath(rawPath: string): string {
  const cleaned = rawPath.trim().replace(/\\/g, '/').replace(/^\.\//, '')
  return cleaned.startsWith('/') ? cleaned : `/${cleaned}`
}

async function openFileFromChat(rawPath: string) {
  const normalized = normalizeWorkspacePath(rawPath)
  await revealAndOpenFile(normalized)
}

async function onAgentFileChanged(change: AgentFileChange) {
  await applyExternalChange(change)
  if (change.after !== '' && /(^|\/)interview\/[^/]+\.ts$/i.test(change.path)) {
    await revealAndOpenFile(normalizeWorkspacePath(change.path))
  }
}

/** 只问有未保存改动的那一个标签，磁盘还是没动 */
function closeTab(path: string) {
  const tab = tabs.value.find((item) => item.path === path)
  if (tab && tab.content !== tab.saved && !window.confirm(t('agent.confirm.discard'))) return

  closeFile(path)
  selectedPath.value = activePath.value
}

function startCreate(kind: 'file' | 'directory') {
  creating.value = kind
  draftName.value = kind === 'file' ? 'untitled.md' : 'new-folder'
  void nextTick(() => {
    draftInput.value?.focus()
    draftInput.value?.select()
  })
}

function cancelCreate() {
  creating.value = null
  draftName.value = ''
}

async function commitCreate() {
  const kind = creating.value
  const name = draftName.value.trim()
  if (!kind) return
  if (!name || name.includes('/')) return
  await createEntry(kind, name)
  selectedPath.value = activePath.value
  cancelCreate()
}

async function save() {
  await saveFile()
}

function setContent(value: string) {
  content.value = value
}

function requestDelete(path: string, name: string) {
  deleteTarget.value = { path, name }
  deleteDialogOpen.value = true
}

async function confirmDelete() {
  const target = deleteTarget.value
  if (!target) return

  const ok = await deleteEntry(target.path)
  deleteDialogOpen.value = false
  deleteTarget.value = null

  if (ok) {
    if (selectedPath.value === target.path || selectedPath.value?.startsWith(`${target.path}/`)) {
      selectedPath.value = activePath.value
    }
    toaster.success({ title: t('agent.tree.deleted', { name: target.name }) })
  }
}

function removeActive() {
  const path = activePath.value
  if (!path) return
  requestDelete(path, activeName.value)
}

function openRenameDialog(node: FileTreeNode) {
  renameTarget.value = node
  renameDraft.value = node.name
  renameDialogOpen.value = true

  void nextTick(() => {
    const input = renameInput.value
    if (!input) return
    input.focus()
    const dot = node.type === 'file' ? node.name.lastIndexOf('.') : -1
    if (dot > 0) {
      input.setSelectionRange(0, dot)
    } else {
      input.select()
    }
  })
}

async function confirmRename() {
  const target = renameTarget.value
  const nextName = renameDraft.value.trim()
  if (!target || !nextName) return

  const renamedPath = await renameNode(target.path, nextName)
  if (!renamedPath) return

  renameDialogOpen.value = false
  renameTarget.value = null
  if (selectedPath.value === target.path) {
    selectedPath.value = renamedPath
  }
  toaster.success({ title: t('agent.tree.renamed', { name: nextName }) })
}

function contextMenuItems(node: FileTreeNode | null): DropdownItem[] {
  if (!node) {
    return [
      {
        value: 'paste',
        label: t('agent.tree.paste'),
        icon: ClipboardPaste,
        disabled: !clipboard.value,
      },
    ]
  }

  return [
    {
      value: 'copy',
      label: t('agent.tree.copy'),
      icon: Copy,
    },
    {
      value: 'paste',
      label: t('agent.tree.paste'),
      icon: ClipboardPaste,
      disabled: !clipboard.value,
    },
    {
      value: 'rename',
      label: t('agent.tree.rename'),
      icon: Pencil,
      separatorBefore: true,
    },
    {
      value: 'delete',
      label: t('agent.tree.delete'),
      icon: Trash2,
      danger: true,
    },
  ]
}

async function onTreeContextAction({ action, node }: FileTreeContextAction) {
  if (action === 'copy' && node) {
    copyNode(node)
    toaster.info({ title: t('agent.tree.copied', { name: node.name }) })
    return
  }

  if (action === 'paste') {
    const pastedPath = await pasteNode(node)
    if (pastedPath) {
      selectedPath.value = pastedPath
      const pastedName = pastedPath.slice(pastedPath.lastIndexOf('/') + 1)
      toaster.success({ title: t('agent.tree.pasted', { name: pastedName }) })
    }
    return
  }

  if (action === 'rename' && node) {
    openRenameDialog(node)
    return
  }

  if (action === 'delete' && node) {
    requestDelete(node.path, node.name)
  }
}

onMounted(() => {
  void projectStore.initialize()
})

/**
 * 只认 currentId 变化这一个入口：首次挂载、侧栏切换项目、删掉当前项目都走这里。
 * immediate 是为了组件被重建（宿主换 remoteRenderKey）时也能把已有的项目接上。
 */
let loadedProjectId: string | undefined

watch(
  () => projectStore.currentId,
  async (projectId) => {
    if (!projectId || projectId === loadedProjectId) return

    // 确保热重载/重挂载时 @agent/fs、Node 插件工作区与新 bundle 的 agentSession 严格绑定到当前项目
    activateProject(projectId)
    setActiveWorkspaceDir(projectStore.projects.find((item) => item.id === projectId)?.path)
    setProject(projectId)
    projectStore.open(projectId)

    // 真正换项目才丢会话：只是组件重建时对话还得留着
    const switching = loadedProjectId !== undefined
    loadedProjectId = projectId

    if (switching) chatStore.reset()
    reset()
    await initialize()

    // 首次进入或换项目都恢复最近一条会话；正在跑的一轮由 store 自己挡住
    void chatStore.restore()
  },
  { immediate: true }
)
</script>

<template>
  <!-- data-agent-root 是截图工具的默认取景框：截的是这个应用，不是宿主侧栏 -->
  <div class="flex h-full min-h-0 w-full flex-col bg-background text-foreground" data-agent-root>
    <AgentTerminalDrawer v-model:open="terminalOpen" />

    <div
      v-if="errorKey"
      class="flex shrink-0 items-start gap-2 border-b border-destructive/30 bg-destructive/5 px-3 py-2 text-xs text-destructive"
    >
      <CircleAlert class="mt-px size-3.5 shrink-0" />
      <div class="min-w-0 flex-1">
        <p>{{ t(errorKey) }}</p>
        <p v-if="errorDetail" class="truncate text-[11px] opacity-70">{{ errorDetail }}</p>
      </div>
      <button type="button" class="cursor-pointer opacity-60 hover:opacity-100" @click="clearError">
        <X class="size-3.5" />
      </button>
    </div>

    <div v-if="!hasProject" class="flex min-h-0 flex-1 flex-col items-center justify-center gap-3 px-6">
      <FolderTree class="size-10 text-muted-foreground/40" />
      <p class="text-sm font-medium text-foreground">{{ t('agent.project.empty') }}</p>
      <p class="max-w-sm text-center text-xs text-muted-foreground">{{ t('agent.project.emptyHint') }}</p>
      <div class="mt-1 flex w-80 items-center gap-1.5">
        <input
          v-if="!isDesktop"
          v-model="projectName"
          :placeholder="t('agent.project.placeholder')"
          class="h-8 min-w-0 flex-1 rounded border border-input bg-background px-2 text-[13px] text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
          @keydown.enter.prevent="createProject"
        />
        <Button
          size="sm"
          class="flex-1"
          :disabled="(!isDesktop && !projectName.trim()) || creatingProject"
          @click="createProject"
        >
          {{ t(isDesktop ? 'agent.project.pick' : 'agent.project.create') }}
        </Button>
      </div>
    </div>

    <SplitPane v-else :panels="splitPanels" :default-size="splitDefaultSize">
      <template #tree>
        <div class="flex h-9 shrink-0 items-center gap-1 border-b border-border px-2.5">
          <span class="text-[11px] font-medium tracking-wide text-muted-foreground uppercase">
            {{ t('agent.tree.label') }}
          </span>
          <div class="ms-auto flex items-center gap-0.5">
            <button type="button" :class="outlineButton" :title="t('agent.tree.newFile')" @click="startCreate('file')">
              <FilePlus2 class="size-3.5" />
            </button>
            <button
              type="button"
              :class="outlineButton"
              :title="t('agent.tree.newFolder')"
              @click="startCreate('directory')"
            >
              <FolderPlus class="size-3.5" />
            </button>
          </div>
        </div>

        <div v-if="creating" class="flex shrink-0 items-center gap-1 border-b border-border px-2 py-1.5">
          <input
            ref="draftInput"
            v-model="draftName"
            :placeholder="placeholder"
            class="h-7 min-w-0 flex-1 rounded border border-input bg-background px-2 text-[13px] text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
            @keydown.enter.prevent="commitCreate"
            @keydown.esc.prevent="cancelCreate"
          />
          <button type="button" :class="outlineButton" :title="t('agent.create.cancel')" @click="cancelCreate">
            <X class="size-3.5" />
          </button>
        </div>

        <div class="min-h-0 flex-1 overflow-auto p-1.5">
          <div v-if="busy && nodes.length === 0" class="space-y-1.5 p-1">
            <Skeleton v-for="row in 6" :key="row" class="h-5 w-full" />
          </div>
          <p v-else-if="nodes.length === 0" class="px-2 py-3 text-xs text-muted-foreground">
            {{ t('agent.tree.empty') }}
          </p>
          <FileTree
            v-else
            v-model:expanded="expanded"
            v-model:selected-path="selectedPath"
            :nodes="nodes"
            :loading-paths="loadingPaths"
            :context-menu-items="contextMenuItems"
            draggable
            @select="onSelect"
            @move="moveEntry"
            @context-action="onTreeContextAction"
          />
        </div>
      </template>

      <template #work>
        <SplitPane :panels="workPanels" :default-size="workDefaultSize" orientation="vertical">
          <template #editor>
            <!-- 标签条自己横向滚，保存/删除钉在右侧，再多标签也不会被挤走 -->
            <div class="flex h-9 shrink-0 items-stretch border-b border-border">
              <EditorTabs
                :tabs="tabs"
                :active-path="activePath"
                @select="selectTab"
                @close="closeTab"
                @pin="togglePin"
              />
              <div class="flex shrink-0 items-center gap-1 border-s border-border/60 px-2">
                <Button variant="ghost" size="sm" :disabled="!activePath || !dirty || busy" @click="save">
                  <Save class="size-3.5" />
                  {{ t('agent.editor.save') }}
                </Button>
                <Button variant="ghost" size="sm" :disabled="!activePath || busy" @click="removeActive">
                  <Trash2 class="size-3.5" />
                  {{ t('agent.tree.delete') }}
                </Button>
                <Button
                  v-if="runtime.capabilities.workspaceExport === 'archive'"
                  variant="ghost"
                  size="sm"
                  :disabled="exporting || !hasProject"
                  :title="t('agent.export.hint')"
                  @click="exportArchive"
                >
                  <Loader2 v-if="exporting" class="size-3.5 animate-spin" />
                  <Download v-else class="size-3.5" />
                  {{ t('agent.export.action') }}
                </Button>
                <Button
                  v-if="runtime.capabilities.workspaceRefresh"
                  variant="ghost"
                  size="sm"
                  :disabled="busy"
                  @click="reload"
                >
                  <RefreshCw class="size-3.5" />
                  {{ t('agent.tree.refresh') }}
                </Button>
                <Button
                  v-if="runtime.capabilities.shell"
                  variant="outline"
                  size="sm"
                  class="h-7 px-2.5 text-xs"
                  @click="terminalOpen = true"
                >
                  <Terminal class="size-3.5" />
                  {{ t('agent.terminal.open') }}
                  <span
                    v-if="terminal.running"
                    class="flex h-4 min-w-4 items-center justify-center rounded-full bg-primary px-1 text-[10px] font-medium text-primary-foreground"
                  >
                    {{ terminal.running }}
                  </span>
                  <span v-else-if="terminalUnread" class="size-1.5 rounded-full bg-primary" />
                </Button>
              </div>
            </div>

            <!-- 单实例复用 MonacoEditor + 有界 ITextModel 缓存，切标签零重建、关标签即释放内存 -->
            <div v-if="activePath" class="relative min-h-0 flex-1">
              <MonacoEditor
                :path="activePath"
                :open-paths="openTabPaths"
                :model-value="content"
                :language="language"
                :theme="theme"
                :reveal-request="revealRequest"
                class="absolute inset-0"
                @update:model-value="setContent"
                @save="save"
              />
            </div>

            <div v-else class="flex min-h-0 flex-1 flex-col items-center justify-center gap-2 text-muted-foreground">
              <FileText class="size-8 opacity-30" />
              <p class="text-sm">{{ t('agent.editor.empty') }}</p>
              <p class="text-xs opacity-70">{{ t('agent.editor.emptyHint') }}</p>
            </div>
          </template>

          <template #chat>
            <AgentChatPanel
              :file-path="activePath"
              :file-name="activeName"
              :theme="theme"
              @file-changed="onAgentFileChanged"
              @workspace-changed="reload"
              @open-file="openFileFromChat"
            />
          </template>
        </SplitPane>
      </template>
    </SplitPane>

    <!-- 重命名弹窗 -->
    <ArkDialog.Root
      :open="renameDialogOpen"
      @update:open="(val: boolean) => (renameDialogOpen = val)"
    >
      <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
      <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
        <ArkDialog.Content
          class="relative flex w-[min(92vw,400px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground shadow-lg outline-none"
        >
          <div class="flex items-center justify-between gap-3 border-b border-border px-5 py-3.5">
            <div class="flex items-center gap-2">
              <Pencil class="size-4 text-primary" />
              <ArkDialog.Title class="text-sm font-semibold text-foreground">
                {{ t('agent.tree.renameTitle') }}
              </ArkDialog.Title>
            </div>
            <ArkDialog.CloseTrigger as-child>
              <Button variant="ghost" size="icon" class="h-7 w-7">
                <X class="size-4" />
              </Button>
            </ArkDialog.CloseTrigger>
          </div>

          <form class="flex flex-col gap-4 p-5" @submit.prevent="confirmRename">
            <input
              ref="renameInput"
              v-model="renameDraft"
              :placeholder="t('agent.tree.renamePlaceholder')"
              class="h-9 w-full rounded-lg border border-input bg-background px-3 text-sm text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
            />
            <div class="flex justify-end gap-2">
              <Button type="button" variant="outline" size="sm" @click="renameDialogOpen = false">
                {{ t('agent.create.cancel') }}
              </Button>
              <Button type="submit" size="sm" :disabled="!renameDraft.trim() || busy">
                {{ t('agent.tree.renameConfirm') }}
              </Button>
            </div>
          </form>
        </ArkDialog.Content>
      </ArkDialog.Positioner>
    </ArkDialog.Root>

    <!-- 删除确认弹窗 -->
    <ArkDialog.Root
      :open="deleteDialogOpen"
      @update:open="(val: boolean) => (deleteDialogOpen = val)"
    >
      <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
      <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
        <ArkDialog.Content
          class="relative flex w-[min(92vw,400px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground shadow-lg outline-none"
        >
          <div class="flex items-center justify-between gap-3 border-b border-border px-5 py-3.5">
            <div class="flex items-center gap-2">
              <div class="flex size-8 shrink-0 items-center justify-center rounded-lg bg-destructive/10 text-destructive">
                <Trash2 class="size-4" />
              </div>
              <ArkDialog.Title class="text-sm font-semibold text-foreground">
                {{ t('agent.tree.deleteTitle') }}
              </ArkDialog.Title>
            </div>
            <ArkDialog.CloseTrigger as-child>
              <Button variant="ghost" size="icon" class="h-7 w-7">
                <X class="size-4" />
              </Button>
            </ArkDialog.CloseTrigger>
          </div>

          <div class="px-5 py-4">
            <ArkDialog.Description class="text-xs leading-relaxed text-muted-foreground">
              {{ t('agent.confirm.delete', { name: deleteTarget?.name ?? '' }) }}
            </ArkDialog.Description>
          </div>

          <div class="flex justify-end gap-2 border-t border-border px-5 py-3">
            <Button variant="outline" size="sm" :disabled="busy" @click="deleteDialogOpen = false">
              {{ t('agent.create.cancel') }}
            </Button>
            <Button variant="destructive" size="sm" :disabled="busy" @click="confirmDelete">
              {{ t('agent.tree.deleteConfirm') }}
            </Button>
          </div>
        </ArkDialog.Content>
      </ArkDialog.Positioner>
    </ArkDialog.Root>
  </div>
</template>

<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch, type Component } from 'vue'
import type {
  ChatTraceStepDto,
  ConversationDto,
  ConversationMessageDto,
  MafAgentMode,
  MafPlanDecisionDto,
  MafPlanProposalDto,
} from '@kiriyama-agent/remote-sdk'
import {
  AgentTrace,
  PlanApprovalCard,
  Skeleton,
  VirtualList,
  type AgentPhase,
  type AgentStep,
  type DropdownItem,
} from '@agent/design-system'
import { MarkdownRender } from '@agent/design-system/markdown'
import { globalStore } from '@agent/app-state'
import { useEditor } from '@open-pencil/vue'
import {
  AlertCircle,
  AtSign,
  Check,
  Circle,
  Component as ComponentIcon,
  Frame,
  ListChecks,
  Plus,
  Send,
  Sparkles,
  Square,
  Star,
  Type,
  X,
} from 'lucide-vue-next'
import { useDesignStore } from '../stores/designStore'
import {
  describeDesignAgentError,
  listDesignConversations,
  loadDesignConversationMessages,
  runDesignAgentTurn,
  setDesignStyleSession,
  submitDesignPlanDecision,
} from '../services/designAgentSession'
import {
  extractAssistantStructuredInsights,
  getInteractiveStylePresets,
  isComponentNodeType,
  parseStoredUserMessage,
  type AssistantStructuredInsights,
  type CanvasLayerCandidate,
  type MentionedLayerRef,
  type PaletteSwatchItem,
  type StylePresetOption,
} from '../services/designMentions'
import { getSemanticTokenPalette, rgbaToHex } from '../services/designTokens'
import { bindMafRuntime, onMafRuntimeBound, onMafSettingsChanged } from '../services/mafRuntime'
import DesignLayerMentionPopover from './DesignLayerMentionPopover.vue'
import DesignStructuredBlocks from './DesignStructuredBlocks.vue'

bindMafRuntime()

interface DesignMessage {
  id: string
  role: 'user' | 'assistant'
  content: string
  mentions: MentionedLayerRef[]
  status: 'streaming' | 'done' | 'failed'
  phase: AgentPhase
  steps: AgentStep[]
  startedAt: number
  durationMs?: number
  error?: string
  plan?: MafPlanProposalDto
  planDecision?: MafPlanDecisionDto
  submittingPlan?: boolean
}

function toDesignSteps(steps?: ChatTraceStepDto[] | null): AgentStep[] {
  return (steps ?? []).map((step) => ({
    id: crypto.randomUUID(),
    kind: step.kind,
    status: step.failed ? 'failed' : 'completed',
    content: step.content ?? '',
    toolName: step.toolName ?? undefined,
    args: step.args,
    result: step.result ?? undefined,
    durationMs: step.durationMs,
  }))
}

function toDesignMessage(dto: ConversationMessageDto): DesignMessage {
  const isAssistant = dto.role === 'assistant'
  const parsed = isAssistant
    ? { content: dto.text, mentions: [] }
    : parseStoredUserMessage(dto.text)
  return {
    id: dto.id,
    role: isAssistant ? 'assistant' : 'user',
    content: parsed.content,
    mentions: parsed.mentions,
    status: 'done',
    phase: 'finished',
    steps: toDesignSteps(dto.steps),
    startedAt: Date.parse(dto.createdAt) || Date.now(),
  }
}

const store = useDesignStore()
const editor = useEditor()
const isDark = computed(() => globalStore.theme === 'dark')
const codeBlockProps = { theme: { light: 'vitesse-light', dark: 'vitesse-dark' } }

const messages = ref<DesignMessage[]>([])
const conversations = ref<ConversationDto[]>([])
const conversationId = ref<string | null>(null)
const loadingHistory = ref(false)
const draft = ref('')
const mentionedLayers = ref<MentionedLayerRef[]>([])
const agentMode = ref<MafAgentMode>('agent')
const isRunning = ref(false)

const composerRootRef = ref<HTMLElement | null>(null)
const textareaRef = ref<HTMLTextAreaElement | null>(null)
const mentionPopoverRef = ref<InstanceType<typeof DesignLayerMentionPopover> | null>(null)
const mentionOpen = ref(false)
const inlineMentionRange = ref<{ start: number; end: number; query: string } | null>(null)
const mentionActiveIndex = ref(0)

let activeAbort: AbortController | null = null
let loadToken = 0
const activePreviewBlobUrls = new Set<string>()
const insightsCache = new Map<string, { content: string; layerCount: number; value: AssistantStructuredInsights }>()

/**
 * 将工具返回的大型 data:image/...;base64 字符串转为可回收的 blob: URL，
 * 避免多轮画布预览在 Vue 响应式树与 V8 堆里长期驻留数十 MB UTF-16 base64 字符串。
 */
function toLightweightPreviewImages<T extends { name: string; mediaType: string; dataUrl: string; size: number }>(
  images?: T[]
): T[] | undefined {
  if (!images || images.length === 0) return undefined
  return images.map((img) => {
    if (!img.dataUrl.startsWith('data:')) return img
    const comma = img.dataUrl.indexOf(',')
    if (comma < 0) return img
    try {
      const binary = atob(img.dataUrl.slice(comma + 1))
      const bytes = new Uint8Array(binary.length)
      for (let i = 0; i < binary.length; i += 1) {
        bytes[i] = binary.charCodeAt(i)
      }
      const url = URL.createObjectURL(new Blob([bytes], { type: img.mediaType || 'image/png' }))
      activePreviewBlobUrls.add(url)
      return { ...img, dataUrl: url }
    } catch {
      return img
    }
  })
}

function clearPreviewResources() {
  for (const url of activePreviewBlobUrls) {
    URL.revokeObjectURL(url)
  }
  activePreviewBlobUrls.clear()
  insightsCache.clear()
}

function stopTurn() {
  activeAbort?.abort()
}

const keyOfMessage = (message: DesignMessage) => message.id
const stylePresets = getInteractiveStylePresets()

const canvasLayers = computed<CanvasLayerCandidate[]>(() => {
  void editor.state.sceneVersion
  const selectedSet = editor.state.selectedIds
  return editor.getLayerTree().map(({ node, depth }) => ({
    id: node.id,
    name: node.name || node.type,
    type: node.type,
    width: Math.round(node.width),
    height: Math.round(node.height),
    depth,
    selected: selectedSet.has(node.id),
    isComponent: isComponentNodeType(node.type),
    fillHex: rgbaToHex(node.fills?.[0]?.color),
    textPreview: node.type === 'TEXT' ? node.text : undefined,
  }))
})

const selectedCanvasLayers = computed(() => canvasLayers.value.filter((item) => item.selected))
const primarySelectedLayer = computed(() => selectedCanvasLayers.value[0] ?? null)

const contextBadgeLabel = computed(() => {
  if (selectedCanvasLayers.value.length > 1) {
    return `${primarySelectedLayer.value?.name ?? '图层'} +${selectedCanvasLayers.value.length - 1}`
  }
  if (primarySelectedLayer.value) {
    return primarySelectedLayer.value.name
  }
  return store.activeCanvas?.name ?? 'OpenPencil'
})

const mentionedIdSet = computed(() => new Set(mentionedLayers.value.map((item) => item.id)))

const recommendedSwatches = computed<PaletteSwatchItem[]>(() => {
  void globalStore.theme
  const palette = getSemanticTokenPalette()
  const wanted = ['$primary', '$bg', '$surface-muted', '$border']
  const swatches: PaletteSwatchItem[] = []
  for (const tokenName of wanted) {
    const found = palette.tokens.find((item) => item.token === tokenName)
    if (found?.hex) {
      swatches.push({ token: found.token, hex: found.hex.toUpperCase() })
    }
  }
  return swatches
})

const paletteTitle = computed(() => `推荐色板 · ${isDark.value ? 'Dark' : 'Light'}`)

const historyItems = computed<DropdownItem[]>(() => {
  const head: DropdownItem = { value: 'new', label: '新对话' }
  if (conversations.value.length === 0) {
    return [head, { value: 'empty', label: '当前画布暂无历史会话', disabled: true, separatorBefore: true }]
  }
  return [
    head,
    ...conversations.value.map<DropdownItem>((item, index) => ({
      value: item.id,
      label: item.title,
      icon: item.id === conversationId.value ? Check : undefined,
      separatorBefore: index === 0,
    })),
  ]
})

function iconForLayer(type: string): Component {
  if (isComponentNodeType(type)) return ComponentIcon
  if (type === 'FRAME' || type === 'SECTION' || type === 'GROUP') return Frame
  if (type === 'TEXT') return Type
  if (type === 'ELLIPSE') return Circle
  if (type === 'STAR' || type === 'POLYGON' || type === 'VECTOR') return Star
  return Square
}

function focusLayerOnCanvas(layerId: string) {
  if (!editor.getNode(layerId)) return
  editor.select([layerId])
  editor.requestRender()
}

function addLayerMention(layer: MentionedLayerRef) {
  if (!mentionedIdSet.value.has(layer.id)) {
    mentionedLayers.value = [...mentionedLayers.value, layer]
  }

  if (inlineMentionRange.value) {
    const { start, end } = inlineMentionRange.value
    const before = draft.value.slice(0, start)
    const after = draft.value.slice(end)
    draft.value = `${before}${after}`
  }

  closeMentionPopover()
  void nextTick(() => {
    textareaRef.value?.focus()
  })
}

function removeLayerMention(layerId: string) {
  mentionedLayers.value = mentionedLayers.value.filter((item) => item.id !== layerId)
}

function toggleContextBadgeMention() {
  if (selectedCanvasLayers.value.length === 0) return
  for (const layer of selectedCanvasLayers.value) {
    if (!mentionedIdSet.value.has(layer.id)) {
      mentionedLayers.value = [...mentionedLayers.value, layer]
    }
  }
  void nextTick(() => {
    textareaRef.value?.focus()
  })
}

function toggleManualMentionPopover() {
  if (mentionOpen.value && inlineMentionRange.value === null) {
    closeMentionPopover()
    return
  }
  inlineMentionRange.value = null
  mentionActiveIndex.value = 0
  mentionOpen.value = true
}

function closeMentionPopover() {
  mentionOpen.value = false
  inlineMentionRange.value = null
}

function syncInlineMentionFromCaret() {
  const el = textareaRef.value
  if (!el) return
  const caret = el.selectionStart ?? draft.value.length
  const head = draft.value.slice(0, caret)
  const match = /(?:^|\s)(@([^\s@]*))$/.exec(head)
  if (!match) {
    if (inlineMentionRange.value !== null) {
      closeMentionPopover()
    }
    return
  }

  const tokenText = match[1]
  const query = match[2] ?? ''
  const start = caret - tokenText.length
  inlineMentionRange.value = { start, end: caret, query }
  mentionActiveIndex.value = 0
  mentionOpen.value = true
}

function onTextareaInput() {
  syncInlineMentionFromCaret()
}

function onTextareaKeydown(event: KeyboardEvent) {
  if (mentionOpen.value) {
    const candidates = mentionPopoverRef.value?.filteredLayers ?? []
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      if (candidates.length > 0) {
        mentionActiveIndex.value = (mentionActiveIndex.value + 1) % candidates.length
      }
      return
    }
    if (event.key === 'ArrowUp') {
      event.preventDefault()
      if (candidates.length > 0) {
        mentionActiveIndex.value =
          (mentionActiveIndex.value - 1 + candidates.length) % candidates.length
      }
      return
    }
    if ((event.key === 'Enter' || event.key === 'Tab') && candidates.length > 0) {
      event.preventDefault()
      const picked = candidates[mentionActiveIndex.value] ?? candidates[0]
      if (picked) addLayerMention(picked)
      return
    }
    if (event.key === 'Escape') {
      event.preventDefault()
      closeMentionPopover()
      return
    }
  }

  if (
    event.key === 'Backspace' &&
    draft.value.length === 0 &&
    mentionedLayers.value.length > 0
  ) {
    mentionedLayers.value = mentionedLayers.value.slice(0, -1)
    return
  }

  if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
    event.preventDefault()
    void submit()
  }
}

function handleDocumentPointerDown(event: MouseEvent) {
  if (!mentionOpen.value) return
  const root = composerRootRef.value
  if (root && !root.contains(event.target as Node)) {
    closeMentionPopover()
  }
}

function insightsForMessage(message: DesignMessage): AssistantStructuredInsights {
  if (message.role !== 'assistant' || message.status !== 'done' || !message.content) {
    return { hexColors: [], presets: [], referencedLayers: [] }
  }
  const layers = canvasLayers.value
  const cached = insightsCache.get(message.id)
  if (cached && cached.content === message.content && cached.layerCount === layers.length) {
    return cached.value
  }
  const value = extractAssistantStructuredInsights(message.content, layers)
  insightsCache.set(message.id, { content: message.content, layerCount: layers.length, value })
  return value
}

function applyStylePreset(preset: StylePresetOption) {
  if (isRunning.value) return
  const activeMentions =
    mentionedLayers.value.length > 0
      ? [...mentionedLayers.value]
      : [...selectedCanvasLayers.value]

  const targetDesc =
    activeMentions.length > 0
      ? `针对引用图层（${activeMentions.map((item) => `@${item.name}`).join('、')}）`
      : `围绕当前画布「${store.activeCanvas?.name ?? 'OpenPencil'}」`

  void submit(
    `请读取并使用 ${preset.key} 设计规范，${targetDesc}生成或优化符合该风格的高完成度视觉方案。`,
    activeMentions
  )
}

async function refreshCanvasConversations(canvasId: string): Promise<ConversationDto[]> {
  try {
    const list = await listDesignConversations(canvasId)
    if (store.activeCanvasId === canvasId) {
      conversations.value = list
    }
    return list
  } catch {
    return []
  }
}

async function openHistoryConversation(id: string) {
  if (isRunning.value || id === conversationId.value) return
  const token = ++loadToken
  loadingHistory.value = true
  try {
    const history = await loadDesignConversationMessages(id)
    if (token !== loadToken) return
    clearPreviewResources()
    conversationId.value = id
    setDesignStyleSession(id)
    messages.value = history.map(toDesignMessage)
  } finally {
    if (token === loadToken) loadingHistory.value = false
  }
}

async function restoreCanvasHistory(canvasId: string) {
  const token = ++loadToken
  loadingHistory.value = true
  clearPreviewResources()
  messages.value = []
  mentionedLayers.value = []
  closeMentionPopover()
  conversationId.value = null
  conversations.value = []

  try {
    const list = await listDesignConversations(canvasId)
    if (token !== loadToken) return
    conversations.value = list

    const latest = list[0]
    if (!latest) return

    const history = await loadDesignConversationMessages(latest.id)
    if (token !== loadToken) return
    conversationId.value = latest.id
    setDesignStyleSession(latest.id)
    messages.value = history.map(toDesignMessage)
  } catch {
    // 后端未就绪时不阻塞画布编辑
  } finally {
    if (token === loadToken) loadingHistory.value = false
  }
}

function startNewChat() {
  if (isRunning.value) return
  setDesignStyleSession(`new-${Date.now()}`)
  clearPreviewResources()
  messages.value = []
  mentionedLayers.value = []
  closeMentionPopover()
  conversationId.value = null
}

function onHistorySelect(value: string) {
  if (value === 'new') startNewChat()
  else if (value !== 'empty') void openHistoryConversation(value)
}

watch(
  () => store.activeCanvasId,
  (nextCanvasId) => {
    if (!nextCanvasId || isRunning.value) return
    void restoreCanvasHistory(nextCanvasId)
  }
)

const offRuntimeBound = onMafRuntimeBound(() => {
  if (store.activeCanvasId && !isRunning.value && conversations.value.length === 0) {
    void restoreCanvasHistory(store.activeCanvasId)
  }
})

const offSettingsChanged = onMafSettingsChanged(() => {
  if (store.activeCanvasId && !isRunning.value) {
    void restoreCanvasHistory(store.activeCanvasId)
  }
})

onMounted(() => {
  document.addEventListener('mousedown', handleDocumentPointerDown)
  if (store.activeCanvasId) {
    void restoreCanvasHistory(store.activeCanvasId)
  }
})

onUnmounted(() => {
  document.removeEventListener('mousedown', handleDocumentPointerDown)
  offRuntimeBound()
  offSettingsChanged()
  clearPreviewResources()
})

const canSubmit = computed(
  () => !isRunning.value && (draft.value.trim().length > 0 || mentionedLayers.value.length > 0)
)

async function submit(promptText?: string, explicitMentions?: MentionedLayerRef[]) {
  const rawText = (promptText ?? draft.value).trim()
  const turnMentions = explicitMentions ? [...explicitMentions] : [...mentionedLayers.value]
  if ((!rawText && turnMentions.length === 0) || isRunning.value) return

  const canvas = store.activeCanvas
  if (!canvas) return

  const effectivePrompt =
    rawText ||
    `请检查并优化所引用的图层：${turnMentions.map((item) => `@${item.name}`).join('、')}`

  if (promptText === undefined) {
    draft.value = ''
  }
  mentionedLayers.value = []
  closeMentionPopover()

  const now = Date.now()
  messages.value.push({
    id: crypto.randomUUID(),
    role: 'user',
    content: rawText,
    mentions: turnMentions,
    status: 'done',
    phase: 'finished',
    steps: [],
    startedAt: now,
  })

  const assistant: DesignMessage = {
    id: crypto.randomUUID(),
    role: 'assistant',
    content: '',
    mentions: [],
    status: 'streaming',
    phase: 'thinking',
    steps: [],
    startedAt: now,
  }
  messages.value.push(assistant)
  const reactiveAssistant = messages.value[messages.value.length - 1]
  const controller = new AbortController()
  activeAbort = controller
  isRunning.value = true

  try {
    const nextConversationId = await runDesignAgentTurn(
      canvas.id,
      canvas.name,
      conversationId.value,
      effectivePrompt,
      {
        thoughtStart(thought) {
          reactiveAssistant.phase = 'thinking'
          reactiveAssistant.steps.push({
            id: crypto.randomUUID(),
            kind: 'thought',
            content: thought,
            status: 'running',
          })
        },
        thoughtDelta(chunk) {
          const last = reactiveAssistant.steps.at(-1)
          if (last && last.kind === 'thought') {
            last.content = `${last.content}${chunk}`
          }
        },
        toolStart(callId, name, args) {
          reactiveAssistant.phase = 'tool_running'
          reactiveAssistant.steps.push({
            id: callId || crypto.randomUUID(),
            kind: 'tool',
            content: '',
            toolName: name,
            args,
            status: 'running',
          })
        },
        toolResult(callId, result, failed, images) {
          const step = reactiveAssistant.steps.find((item) => item.id === callId)
          if (step) {
            step.result = result
            step.status = failed ? 'failed' : 'completed'
            const previewImages = toLightweightPreviewImages(images)
            if (previewImages?.length) step.images = previewImages
          }
          const hasRunningTools = reactiveAssistant.steps.some(
            (item) => item.kind === 'tool' && item.status === 'running'
          )
          reactiveAssistant.phase = hasRunningTools ? 'tool_running' : 'thinking'
        },
        planRequested(plan) {
          reactiveAssistant.plan = plan
          reactiveAssistant.planDecision = undefined
          reactiveAssistant.submittingPlan = false
        },
        planResolved(decision) {
          reactiveAssistant.planDecision = decision
          reactiveAssistant.submittingPlan = false
        },
        delta(chunk) {
          reactiveAssistant.phase = 'generating'
          reactiveAssistant.content += chunk
        },
      },
      controller.signal,
      turnMentions,
      agentMode.value
    )

    if (nextConversationId) conversationId.value = nextConversationId
    reactiveAssistant.status = 'done'
    reactiveAssistant.phase = 'finished'
  } catch (error) {
    if (controller.signal.aborted) {
      reactiveAssistant.status = 'done'
      reactiveAssistant.phase = 'finished'
    } else {
      reactiveAssistant.status = 'failed'
      reactiveAssistant.phase = 'error'
      reactiveAssistant.error = describeDesignAgentError(error)
    }
  } finally {
    if (activeAbort === controller) activeAbort = null
    for (const step of reactiveAssistant.steps) {
      if (step.status === 'running') step.status = 'completed'
    }
    reactiveAssistant.durationMs = Date.now() - reactiveAssistant.startedAt
    isRunning.value = false
    void refreshCanvasConversations(canvas.id)
  }
}

async function decidePlan(messageId: string, decision: MafPlanDecisionDto) {
  const target = messages.value.find((item) => item.id === messageId)
  if (!target?.plan || target.submittingPlan) return
  target.submittingPlan = true
  try {
    const accepted = await submitDesignPlanDecision({
      requestId: target.plan.requestId,
      approved: decision.approved,
      selectedOptionId: decision.selectedOptionId ?? null,
      selectedOptionLabel: decision.selectedOptionLabel ?? null,
      customInput: decision.customInput ?? null,
    })
    if (accepted) {
      target.planDecision = decision
    }
  } finally {
    target.submittingPlan = false
  }
}

defineExpose({
  historyItems,
  isRunning,
  onHistorySelect,
  startNewChat,
})
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col justify-between overflow-hidden bg-card">
    <!-- 子上下文条：Design Agent + 当前选中图层/画布胶囊 -->
    <div class="flex h-9 shrink-0 items-center justify-between gap-2 border-b border-border/70 px-3">
      <span class="text-xs font-semibold text-foreground">Design Agent</span>
      <button
        type="button"
        class="max-w-[160px] truncate rounded-full bg-accent px-2.5 py-0.5 text-[11px] font-medium text-accent-foreground transition-colors"
        :class="selectedCanvasLayers.length > 0 ? 'cursor-pointer hover:bg-primary/20 hover:text-primary' : 'cursor-default'"
        :title="
          selectedCanvasLayers.length > 0
            ? `点击将「${contextBadgeLabel}」加入 @ 图层引用`
            : `当前画布：${contextBadgeLabel}`
        "
        @click="toggleContextBadgeMention"
      >
        {{ contextBadgeLabel }}
      </button>
    </div>

    <!-- 加载历史会话骨架 -->
    <div v-if="loadingHistory" class="flex min-h-0 flex-1 flex-col gap-3 p-4">
      <Skeleton class="ms-auto h-7 w-2/3 rounded-xl" />
      <Skeleton class="h-24 w-full rounded-xl" />
      <Skeleton class="h-3 w-4/5" />
      <Skeleton class="h-9 w-full rounded-md" />
    </div>

    <!-- 空状态：结构化推荐色板摘要卡 + 可直接点击的 Skill 预设胶囊 -->
    <div
      v-else-if="messages.length === 0"
      class="flex min-h-0 flex-1 flex-col gap-3 overflow-x-hidden overflow-y-auto p-4"
    >
      <DesignStructuredBlocks
        :title="paletteTitle"
        badge="85% 底色"
        :swatches="recommendedSwatches"
        :presets="stylePresets"
        :disabled="isRunning"
        @select-preset="applyStylePreset"
      >
        <p class="text-xs leading-relaxed text-foreground/90">
          针对「{{ contextBadgeLabel }}」，建议优先使用品牌展示模板；若用于后台组件则切换至极简风格。点击下方预设可直接生成：
        </p>
      </DesignStructuredBlocks>
    </div>

    <!-- 对话消息流（支持结构化图层引用与结构化色板/Skill 渲染） -->
    <VirtualList
      v-else
      :items="messages"
      :item-key="keyOfMessage"
      :estimate-size="160"
      :overscan="2"
      follow-latest
      class="min-h-0 flex-1"
    >
      <template #default="{ item: message, index }">
        <div class="px-3 pb-3.5" :class="index === 0 ? 'pt-3' : ''">
          <!-- 用户消息：结构化 @ 图层胶囊 + 文本 -->
          <div v-if="message.role === 'user'" class="flex flex-col items-end gap-1.5">
            <div v-if="message.mentions.length > 0" class="flex max-w-[92%] flex-wrap justify-end gap-1">
              <button
                v-for="mention in message.mentions"
                :key="mention.id"
                type="button"
                class="inline-flex cursor-pointer items-center gap-1 rounded-full border border-primary/35 bg-accent/75 px-2 py-0.5 text-[11px] font-medium text-primary transition-colors hover:bg-accent"
                :title="`点击在画布中定位「${mention.name}」(${mention.width}×${mention.height})`"
                @click="focusLayerOnCanvas(mention.id)"
              >
                <component :is="iconForLayer(mention.type)" class="size-3 shrink-0" />
                <span class="max-w-[130px] truncate">@{{ mention.name }}</span>
              </button>
            </div>

            <div
              v-if="message.content"
              class="max-w-[90%] rounded-2xl rounded-br-sm bg-primary px-3 py-1.5 text-xs leading-relaxed whitespace-pre-wrap text-primary-foreground"
            >
              {{ message.content }}
            </div>
          </div>

          <!-- Assistant 消息：执行轨迹 + Markdown + 结构化色板/图层/Skill 卡片 -->
          <div v-else class="min-w-0 space-y-2 text-xs leading-relaxed">
            <AgentTrace
              :steps="message.steps"
              :phase="message.phase"
              :started-at="message.startedAt"
              :duration-ms="message.durationMs"
              :theme="isDark ? 'dark' : 'light'"
            />

            <PlanApprovalCard
              v-if="message.plan"
              compact
              :plan="message.plan"
              :decision="message.planDecision"
              :submitting="message.submittingPlan"
              @decide="(decision) => decidePlan(message.id, decision)"
            />

            <MarkdownRender
              v-if="message.content"
              mode="chat"
              :content="message.content"
              :final="message.status === 'done' || message.status === 'failed'"
              :is-dark="isDark"
              :typewriter="message.status === 'streaming'"
              :code-block-props="codeBlockProps"
              smooth-streaming="auto"
              :max-live-nodes="0"
              :viewport-priority="true"
              :defer-nodes-until-visible="true"
              :batch-rendering="true"
              :render-batch-size="16"
              :render-batch-delay="8"
              :render-batch-budget-ms="4"
              :fade="false"
            />

            <!-- 结构化提取区块：自动识别色值、关联图层与推荐 Skill 预设 -->
            <template v-if="message.status === 'done'">
              <div
                v-for="insights in [insightsForMessage(message)]"
                :key="`${message.id}-insights`"
                class="space-y-2"
              >
                <div
                  v-if="insights.referencedLayers.length > 0"
                  class="flex flex-wrap items-center gap-1 pt-0.5"
                >
                  <button
                    v-for="layer in insights.referencedLayers"
                    :key="layer.id"
                    type="button"
                    class="inline-flex cursor-pointer items-center gap-1 rounded-full border border-border bg-muted/45 px-2 py-0.5 text-[11px] font-medium text-foreground transition-colors hover:border-primary/45 hover:bg-accent/60 hover:text-primary"
                    :title="`在画布中选中「${layer.name}」`"
                    @click="focusLayerOnCanvas(layer.id)"
                  >
                    <component :is="iconForLayer(layer.type)" class="size-3 shrink-0 text-primary" />
                    <span class="max-w-[130px] truncate">{{ layer.name }}</span>
                  </button>
                </div>

                <DesignStructuredBlocks
                  v-if="insights.hexColors.length > 0 || insights.presets.length > 0"
                  title="方案色板"
                  :swatches="insights.hexColors.map((hex) => ({ hex }))"
                  :presets="insights.presets"
                  :disabled="isRunning"
                  @select-preset="applyStylePreset"
                />
              </div>
            </template>

            <div
              v-if="message.status === 'failed'"
              class="flex items-start gap-1.5 rounded-lg border border-destructive/30 bg-destructive/5 px-2.5 py-1.5 text-[11px] text-destructive"
            >
              <AlertCircle class="mt-0.5 size-3.5 shrink-0" />
              <span class="min-w-0 break-words">{{ message.error }}</span>
            </div>
          </div>
        </div>
      </template>
    </VirtualList>

    <!-- 底部增强输入框（支持 @ 图层/组件选择与已选胶囊） -->
    <form
      ref="composerRootRef"
      class="relative shrink-0 border-t border-border bg-card p-3"
      @submit.prevent="submit()"
    >
      <DesignLayerMentionPopover
        ref="mentionPopoverRef"
        :open="mentionOpen"
        :layers="canvasLayers"
        :mentioned-ids="mentionedIdSet"
        :inline-query="inlineMentionRange?.query ?? null"
        :active-index="mentionActiveIndex"
        @update:active-index="(idx) => (mentionActiveIndex = idx)"
        @select="addLayerMention"
        @close="closeMentionPopover"
      />

      <div
        class="flex flex-col gap-2 rounded-xl border border-border bg-muted/35 p-2.5 transition-colors focus-within:border-primary/65 focus-within:bg-card"
      >
        <!-- 已添加的 @ 图层结构化胶囊 -->
        <div v-if="mentionedLayers.length > 0" class="flex flex-wrap items-center gap-1">
          <span
            v-for="item in mentionedLayers"
            :key="item.id"
            class="inline-flex max-w-full items-center gap-1 rounded-full border border-primary/35 bg-accent/70 py-0.5 ps-2 pe-1 text-[11px] font-medium text-primary"
          >
            <component :is="iconForLayer(item.type)" class="size-3 shrink-0" />
            <button
              type="button"
              class="max-w-[130px] cursor-pointer truncate text-left hover:underline"
              :title="`点击在画布选中 ${item.name} (${item.width}×${item.height})`"
              @click="focusLayerOnCanvas(item.id)"
            >
              @{{ item.name }}
            </button>
            <button
              type="button"
              aria-label="移除图层引用"
              class="flex size-4 shrink-0 cursor-pointer items-center justify-center rounded-full text-primary/70 transition-colors hover:bg-primary/15 hover:text-primary"
              @click="removeLayerMention(item.id)"
            >
              <X class="size-2.5" />
            </button>
          </span>
        </div>

        <textarea
          ref="textareaRef"
          v-model="draft"
          rows="2"
          :disabled="isRunning"
          :placeholder="
            agentMode === 'plan'
              ? '描述设计需求，AI 将先生成视觉规划与选项供你确认...'
              : '描述想绘制的图形、图标或修改（输入 @ 引用图层/组件）...'
          "
          class="max-h-28 min-h-9 w-full resize-none bg-transparent text-xs leading-relaxed text-foreground outline-none placeholder:text-muted-foreground/75"
          @input="onTextareaInput"
          @click="syncInlineMentionFromCaret"
          @keydown="onTextareaKeydown"
        />

        <div class="flex items-center justify-between gap-2 pt-0.5">
          <div class="flex min-w-0 flex-wrap items-center gap-1">
            <!-- Agent / Plan 模式胶囊切换 -->
            <div class="flex items-center rounded-full border border-border bg-card p-0.5">
              <button
                type="button"
                :disabled="isRunning"
                class="inline-flex h-5 cursor-pointer items-center gap-0.5 rounded-full px-2 text-[10.5px] font-medium transition-colors disabled:opacity-45"
                :class="
                  agentMode === 'agent'
                    ? 'bg-accent text-primary'
                    : 'text-muted-foreground hover:text-foreground'
                "
                title="Agent 模式：直接绘制画布"
                @click="agentMode = 'agent'"
              >
                <Sparkles class="size-2.5" />
                <span>Agent</span>
              </button>
              <button
                type="button"
                :disabled="isRunning"
                class="inline-flex h-5 cursor-pointer items-center gap-0.5 rounded-full px-2 text-[10.5px] font-medium transition-colors disabled:opacity-45"
                :class="
                  agentMode === 'plan'
                    ? 'bg-accent text-primary'
                    : 'text-muted-foreground hover:text-foreground'
                "
                title="Plan 模式：先规划方案供确认或补充自定义设计要求，批准后再绘制"
                @click="agentMode = 'plan'"
              >
                <ListChecks class="size-2.5" />
                <span>Plan</span>
              </button>
            </div>

            <button
              type="button"
              class="inline-flex h-6 shrink-0 cursor-pointer items-center gap-1 rounded-full border bg-card px-2.5 text-[11px] font-medium transition-colors"
              :class="
                mentionOpen
                  ? 'border-primary text-primary'
                  : 'border-border text-muted-foreground hover:border-primary/50 hover:text-foreground'
              "
              @click="toggleManualMentionPopover"
            >
              <AtSign class="size-3" />
              <span>图层</span>
            </button>

            <button
              v-if="primarySelectedLayer && !mentionedIdSet.has(primarySelectedLayer.id)"
              type="button"
              class="inline-flex h-6 max-w-[135px] cursor-pointer items-center gap-1 truncate rounded-full border border-dashed border-primary/40 bg-accent/40 px-2 text-[11px] text-primary transition-colors hover:bg-accent"
              :title="`一键引用画布当前选中的「${primarySelectedLayer.name}」`"
              @click="addLayerMention(primarySelectedLayer)"
            >
              <Plus class="size-3 shrink-0" />
              <span class="truncate">{{ primarySelectedLayer.name }}</span>
            </button>
          </div>

          <button
            v-if="isRunning"
            type="button"
            aria-label="停止生成"
            title="停止生成"
            class="flex size-7 shrink-0 cursor-pointer items-center justify-center rounded-md bg-destructive text-destructive-foreground transition-colors hover:bg-destructive/90"
            @click="stopTurn"
          >
            <Square class="size-3 fill-current" />
          </button>
          <button
            v-else
            type="submit"
            aria-label="发送"
            :disabled="!canSubmit"
            class="flex size-7 shrink-0 cursor-pointer items-center justify-center rounded-md bg-primary text-primary-foreground transition-colors hover:bg-primary/90 disabled:pointer-events-none disabled:opacity-40"
          >
            <Send class="size-3.5" />
          </button>
        </div>
      </div>
    </form>
  </div>
</template>

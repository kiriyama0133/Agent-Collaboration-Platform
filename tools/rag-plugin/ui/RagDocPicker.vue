<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ArkPopover } from '@agent/design-system'
import { useCapability, type PluginUiMountProps } from '@kiriyama-agent/plugin-tool/ui'

interface PromptContribution {
  id: string
  pluginId: string
  label: string
  tooltip?: string
  promptNote: string
}

interface ComposerToolbarContextLike {
  readonly disabled?: boolean
  readonly contributions: readonly PromptContribution[]
  upsertContribution(item: PromptContribution): void
  removeContribution(id: string): void
  toggleContribution(item: PromptContribution): void
  hasContribution(id: string): boolean
}

interface RagDocSummary {
  id: string
  name: string
  sourceLabel: string
  chunkCount: number
  format: string
}

interface RagSearchCapabilityLike {
  isReady(): boolean
  listDocuments(options?: {
    query?: string
    page?: number
    pageSize?: number
  }): Promise<{ items: RagDocSummary[]; total: number }>
}

const props = defineProps<PluginUiMountProps<ComposerToolbarContextLike>>()

const RAG_CAPABILITY_ID = 'com.kiriyama.rag.search'
const ragCap = useCapability<RagSearchCapabilityLike>(RAG_CAPABILITY_ID)

const open = ref(false)
const loading = ref(false)
const query = ref('')
const docs = ref<RagDocSummary[]>([])

const activeRagCount = computed(() =>
  props.context.contributions.filter((c) => c.pluginId === props.pluginId).length
)

async function loadDocs() {
  const cap = ragCap.value
  if (!cap?.isReady()) {
    docs.value = []
    return
  }
  loading.value = true
  try {
    const res = await cap.listDocuments({ query: query.value, page: 1, pageSize: 30 })
    docs.value = res.items
  } catch {
    docs.value = []
  } finally {
    loading.value = false
  }
}

watch(open, (isOpen) => {
  if (isOpen) void loadDocs()
})

watch(query, () => {
  if (open.value) void loadDocs()
})

function contributionId(docId: string): string {
  return `rag:doc:${docId}`
}

function toggleDoc(doc: RagDocSummary) {
  props.context.toggleContribution({
    id: contributionId(doc.id),
    pluginId: props.pluginId,
    label: doc.name,
    tooltip: `知识库文档：${doc.name}（${doc.chunkCount} 段）`,
    promptNote: `用户引用了本地知识库文档「${doc.name}」(documentId="${doc.id}")，请优先调用 rag_search 工具并传入 documentIds: ["${doc.id}"] 检索相关分段后再作答。`,
  })
}
</script>

<template>
  <ArkPopover.Root v-model:open="open" :positioning="{ placement: 'top-start', gutter: 6 }">
    <ArkPopover.Trigger as-child>
      <button
        type="button"
        :disabled="props.context.disabled || !ragCap"
        :title="ragCap ? '引用知识库文档' : '知识库微应用未就绪'"
        class="relative inline-flex size-7 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground disabled:cursor-not-allowed disabled:opacity-40"
        :class="activeRagCount > 0 ? 'bg-primary/12 text-primary' : ''"
      >
        <svg class="size-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
          <ellipse cx="12" cy="5" rx="8" ry="3" />
          <path d="M4 5v14c0 1.66 3.58 3 8 3s8-1.34 8-3V5" />
          <path d="M4 12c0 1.66 3.58 3 8 3s8-1.34 8-3" />
        </svg>
        <span
          v-if="activeRagCount > 0"
          class="absolute -top-1 -right-1 flex size-3.5 items-center justify-center rounded-full bg-primary font-mono text-[9px] font-semibold text-primary-foreground"
        >
          {{ activeRagCount }}
        </span>
      </button>
    </ArkPopover.Trigger>

    <ArkPopover.Positioner>
      <ArkPopover.Content class="z-50 w-72 overflow-hidden rounded-xl border border-border bg-popover text-popover-foreground shadow-lg outline-none">
        <div class="border-b border-border px-3 py-2">
          <div class="text-xs font-medium text-foreground">引用知识库文档</div>
          <input
            v-model="query"
            type="search"
            placeholder="筛选文档名称…"
            class="mt-1.5 h-7 w-full rounded-md border border-border bg-background px-2 text-xs text-foreground outline-none placeholder:text-muted-foreground/60 focus:border-primary/60"
          />
        </div>

        <div class="max-h-56 overflow-y-auto p-1.5">
          <div v-if="loading" class="py-6 text-center text-xs text-muted-foreground">
            正在加载文档…
          </div>
          <div v-else-if="docs.length === 0" class="py-6 text-center text-xs text-muted-foreground">
            暂无已就绪的知识库文档
          </div>
          <button
            v-for="doc in docs"
            :key="doc.id"
            type="button"
            class="flex w-full cursor-pointer items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-left text-xs transition-colors hover:bg-accent"
            :class="props.context.hasContribution(contributionId(doc.id)) ? 'bg-primary/10 text-primary' : 'text-foreground'"
            @click="toggleDoc(doc)"
          >
            <div class="min-w-0 flex-1">
              <div class="truncate font-medium">{{ doc.name }}</div>
              <div class="truncate font-mono text-[10px] text-muted-foreground">
                {{ doc.sourceLabel }} · {{ doc.chunkCount }} 段
              </div>
            </div>
            <span
              v-if="props.context.hasContribution(contributionId(doc.id))"
              class="shrink-0 text-[10px] font-medium text-primary"
            >
              已引用
            </span>
          </button>
        </div>
      </ArkPopover.Content>
    </ArkPopover.Positioner>
  </ArkPopover.Root>
</template>

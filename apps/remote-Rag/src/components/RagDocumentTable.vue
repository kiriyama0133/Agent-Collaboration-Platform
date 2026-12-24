<script setup lang="ts">
import { computed } from 'vue'
import { Dropdown, Switch, type DropdownItem } from '@agent/design-system'
import {
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  Eye,
  FileCode2,
  FileText,
  Inbox,
  Loader2,
  MoreHorizontal,
  Pin,
  PinOff,
  RefreshCw,
  Trash2,
} from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import { formatDocTime, type RagDocumentDto } from '../services/ragDocuments'
import { formatBytes } from '../services/ragOllama'

const { t } = useRagI18n()

const props = defineProps<{
  documents: RagDocumentDto[]
  selectedIds: Set<string>
  total: number
  page: number
  pageSize: number
}>()

const emit = defineEmits<{
  rowClick: [doc: RagDocumentDto, index: number, event: MouseEvent]
  toggleEnabled: [doc: RagDocumentDto, enabled: boolean]
  togglePin: [doc: RagDocumentDto, pinned: boolean]
  inspect: [doc: RagDocumentDto]
  retry: [doc: RagDocumentDto]
  delete: [doc: RagDocumentDto]
  pageChange: [page: number]
  pageSizeChange: [size: number]
}>()

const totalPages = computed(() => Math.max(1, Math.ceil(props.total / Math.max(1, props.pageSize))))

const visiblePages = computed<number[]>(() => {
  const max = totalPages.value
  const cur = props.page
  const start = Math.max(1, Math.min(cur - 2, max - 4))
  const end = Math.min(max, start + 4)
  const list: number[] = []
  for (let i = start; i <= end; i++) list.push(i)
  return list
})

function iconForFormat(format: string) {
  return format === 'MD' ? FileCode2 : FileText
}

function menuItemsFor(doc: RagDocumentDto): DropdownItem[] {
  return [
    {
      value: 'pin',
      label: doc.pinned ? t('table.actionUnpin') : t('table.actionPin'),
      icon: doc.pinned ? PinOff : Pin,
    },
    {
      value: 'inspect',
      label: t('table.actionInspect'),
      icon: Eye,
    },
    {
      value: 'reindex',
      label: t('table.actionReindex'),
      icon: RefreshCw,
    },
    {
      value: 'delete',
      label: t('table.actionDelete'),
      icon: Trash2,
      danger: true,
      separatorBefore: true,
    },
  ]
}

function handleMenuSelect(doc: RagDocumentDto, value: string) {
  if (value === 'pin') emit('togglePin', doc, !doc.pinned)
  else if (value === 'inspect') emit('inspect', doc)
  else if (value === 'reindex') emit('retry', doc)
  else if (value === 'delete') emit('delete', doc)
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col overflow-hidden rounded-xl border border-border bg-card">
    <div class="min-h-0 flex-1 overflow-auto">
      <table class="w-full border-collapse text-left">
        <thead class="sticky top-0 z-10 border-b border-border bg-muted/60 text-[11.5px] font-medium text-muted-foreground backdrop-blur-xs">
          <tr>
            <th scope="col" class="px-4 py-2.5">{{ t('table.colName') }}</th>
            <th scope="col" class="px-4 py-2.5">{{ t('table.colStatus') }}</th>
            <th scope="col" class="px-4 py-2.5 text-right">{{ t('table.colChunks') }}</th>
            <th scope="col" class="px-4 py-2.5 text-right">{{ t('table.colSizeTime') }}</th>
            <th scope="col" class="px-4 py-2.5 text-center">{{ t('table.colSearchable') }}</th>
            <th scope="col" class="px-4 py-2.5 text-right">{{ t('table.colActions') }}</th>
          </tr>
        </thead>
        <tbody class="divide-y divide-border/60 text-xs select-none">
          <tr v-if="documents.length === 0">
            <td colspan="6" class="px-4 py-16 text-center">
              <div class="flex flex-col items-center gap-2">
                <Inbox class="size-8 text-muted-foreground/50" />
                <div class="text-sm font-medium text-foreground">{{ t('table.emptyTitle') }}</div>
                <p class="text-xs text-muted-foreground">
                  {{ t('table.emptyDesc') }}
                </p>
              </div>
            </td>
          </tr>

          <tr
            v-for="(doc, index) in documents"
            :key="doc.id"
            class="cursor-pointer transition-colors"
            :class="
              selectedIds.has(doc.id)
                ? 'bg-primary/10 ring-1 ring-inset ring-primary/25'
                : 'hover:bg-muted/35'
            "
            @click="emit('rowClick', doc, index, $event)"
          >
            <td class="max-w-xs px-4 py-3">
              <div class="flex min-w-0 items-center gap-3">
                <div
                  class="relative flex size-8 shrink-0 items-center justify-center rounded-lg border border-border bg-muted/35 text-primary"
                >
                  <component :is="iconForFormat(doc.format)" class="size-4" />
                  <Pin
                    v-if="doc.pinned"
                    class="absolute -top-1.5 -right-1.5 size-3 rounded-full bg-primary p-0.5 text-primary-foreground"
                  />
                </div>
                <div class="min-w-0">
                  <button
                    type="button"
                    class="block max-w-full cursor-pointer truncate text-left text-xs font-medium text-foreground transition-colors hover:text-primary"
                    @click.stop="emit('inspect', doc)"
                  >
                    {{ doc.name }}
                  </button>
                  <div class="truncate font-mono text-[11px] text-muted-foreground">
                    {{ doc.sourceLabel }}
                  </div>
                </div>
              </div>
            </td>

            <td class="px-4 py-3">
              <span
                v-if="doc.status === 'ready'"
                class="inline-flex items-center gap-1.5 rounded-full bg-emerald-500/12 px-2.5 py-0.5 text-[11px] font-medium text-emerald-600 dark:text-emerald-400"
              >
                <span class="size-1.5 rounded-full bg-emerald-500" />
                <span>{{ t('table.statusReady') }}</span>
              </span>
              <span
                v-else-if="doc.status === 'indexing' || doc.status === 'pending'"
                class="inline-flex items-center gap-1.5 rounded-full bg-amber-500/12 px-2.5 py-0.5 text-[11px] font-medium text-amber-600 dark:text-amber-400"
              >
                <Loader2 class="size-3 animate-spin" />
                <span>{{ doc.status === 'pending' ? t('table.statusPending') : t('table.statusIndexing') }}</span>
              </span>
              <span
                v-else
                :title="doc.errorMessage || t('table.statusErrorDefault')"
                class="inline-flex items-center gap-1.5 rounded-full bg-destructive/12 px-2.5 py-0.5 text-[11px] font-medium text-destructive"
              >
                <AlertCircle class="size-3" />
                <span>{{ t('table.statusError') }}</span>
              </span>
            </td>

            <td class="px-4 py-3 text-right font-mono tabular-nums text-foreground">
              {{ doc.chunkCount > 0 ? t('table.chunkCount', { count: doc.chunkCount }) : '—' }}
            </td>

            <td class="px-4 py-3 text-right tabular-nums">
              <div class="font-mono text-foreground">{{ formatBytes(doc.sizeBytes) }}</div>
              <div class="text-[11px] text-muted-foreground">{{ formatDocTime(doc.updatedAt) }}</div>
            </td>

            <td class="px-4 py-3 text-center" @click.stop>
              <div class="inline-flex justify-center">
                <Switch
                  :model-value="doc.enabled"
                  @update:model-value="(val) => emit('toggleEnabled', doc, val)"
                />
              </div>
            </td>

            <td class="px-4 py-3 text-right" @click.stop>
              <div class="inline-flex items-center justify-end gap-1">
                <button
                  v-if="doc.status === 'error'"
                  type="button"
                  class="inline-flex cursor-pointer items-center gap-1 rounded-full bg-destructive/12 px-2.5 py-1 text-[11px] font-medium text-destructive transition-colors hover:bg-destructive/20"
                  @click="emit('retry', doc)"
                >
                  <RefreshCw class="size-3" />
                  <span>{{ t('table.actionRetry') }}</span>
                </button>
                <button
                  v-else
                  type="button"
                  class="inline-flex cursor-pointer items-center gap-1 rounded-full px-2.5 py-1 text-[11px] font-medium text-primary transition-colors hover:bg-primary/10"
                  @click="emit('inspect', doc)"
                >
                  <Eye class="size-3.5" />
                  <span>{{ t('table.actionInspect') }}</span>
                </button>

                <Dropdown
                  :items="menuItemsFor(doc)"
                  align="end"
                  content-class="min-w-36"
                  @select="(val) => handleMenuSelect(doc, val)"
                >
                  <template #trigger>
                    <button
                      type="button"
                      :aria-label="t('table.moreActions', { name: doc.name })"
                      class="inline-flex size-7 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                    >
                      <MoreHorizontal class="size-4" />
                    </button>
                  </template>
                </Dropdown>
              </div>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <div class="flex shrink-0 items-center justify-between gap-3 border-t border-border bg-muted/25 px-4 py-2 text-xs text-muted-foreground">
      <div class="flex items-center gap-3">
        <span class="tabular-nums">{{ t('table.totalDocs', { total }) }}</span>
        <span class="hidden text-[11px] text-muted-foreground/75 sm:inline">
          {{ t('table.multiSelectHint') }}
        </span>
      </div>

      <div class="flex items-center gap-2">
        <select
          :value="pageSize"
          :aria-label="t('table.pageSizeLabel')"
          class="h-7 rounded-md border border-border bg-background px-2 text-[11px] text-foreground outline-none focus:border-primary/60"
          @change="emit('pageSizeChange', Number(($event.target as HTMLSelectElement).value))"
        >
          <option :value="10">{{ t('table.pageSizeOption', { size: 10 }) }}</option>
          <option :value="20">{{ t('table.pageSizeOption', { size: 20 }) }}</option>
          <option :value="50">{{ t('table.pageSizeOption', { size: 50 }) }}</option>
        </select>

        <div class="inline-flex items-center gap-1">
          <button
            type="button"
            :disabled="page <= 1"
            class="inline-flex size-7 cursor-pointer items-center justify-center rounded-md border border-border bg-background text-foreground transition-colors hover:bg-muted disabled:cursor-not-allowed disabled:opacity-40"
            @click="emit('pageChange', page - 1)"
          >
            <ChevronLeft class="size-3.5" />
          </button>

          <button
            v-for="p in visiblePages"
            :key="p"
            type="button"
            class="inline-flex h-7 min-w-7 cursor-pointer items-center justify-center rounded-md px-2 font-mono text-[11px] transition-colors"
            :class="
              p === page
                ? 'bg-primary font-medium text-primary-foreground'
                : 'border border-border bg-background text-foreground hover:bg-muted'
            "
            @click="emit('pageChange', p)"
          >
            {{ p }}
          </button>

          <button
            type="button"
            :disabled="page >= totalPages"
            class="inline-flex size-7 cursor-pointer items-center justify-center rounded-md border border-border bg-background text-foreground transition-colors hover:bg-muted disabled:cursor-not-allowed disabled:opacity-40"
            @click="emit('pageChange', page + 1)"
          >
            <ChevronRight class="size-3.5" />
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

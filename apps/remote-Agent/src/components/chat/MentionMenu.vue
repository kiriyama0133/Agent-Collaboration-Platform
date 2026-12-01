<script setup lang="ts">
import { computed } from 'vue'
import { FileText, FolderOpen } from 'lucide-vue-next'
import { Skeleton, VirtualList } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { splitHighlight, type MentionFile } from '../../composables/useFileMentions'

const props = defineProps<{
  files: MentionFile[]
  active: number
  query: string
  loading: boolean
}>()

const emit = defineEmits<{ pick: [file: MentionFile]; hover: [index: number] }>()

const { t } = useI18n()

const keyOf = (file: MentionFile) => file.path
const hasQuery = computed(() => props.query.trim().length > 0)
</script>

<template>
  <div class="flex flex-col overflow-hidden rounded-xl border border-border bg-popover text-popover-foreground shadow-lg">
    <div class="flex h-8 shrink-0 items-center gap-1.5 border-b border-border/70 px-2.5">
      <FolderOpen class="size-3 text-muted-foreground" />
      <span class="text-[11px] font-medium text-muted-foreground">
        {{ hasQuery ? t('agent.chat.mention.searching', { query }) : t('agent.chat.mention.title') }}
      </span>
      <span class="ms-auto text-[11px] tabular-nums text-muted-foreground/60">{{ files.length }}</span>
    </div>

    <div v-if="loading" class="space-y-1 p-1.5">
      <Skeleton v-for="row in 4" :key="row" class="h-6 w-full" />
    </div>

    <p v-else-if="files.length === 0" class="px-3 py-4 text-center text-[12px] text-muted-foreground">
      {{ t('agent.chat.mention.empty') }}
    </p>

    <VirtualList
      v-else
      :items="files"
      :item-key="keyOf"
      :estimate-size="34"
      class="max-h-56 overflow-auto p-1"
    >
      <template #default="{ item: file, index }">
        <button
          type="button"
          role="option"
          :aria-selected="index === active"
          :class="[
            'flex h-[30px] w-full cursor-pointer items-center gap-2 rounded-lg px-2 text-start transition-colors',
            index === active ? 'bg-accent text-accent-foreground' : 'text-foreground hover:bg-accent/50',
          ]"
          @mousedown.prevent="emit('pick', file)"
          @mouseenter="emit('hover', index)"
        >
          <FileText class="size-3.5 shrink-0 opacity-60" />
          <span class="truncate text-[12.5px]">
            <template v-for="(segment, part) in splitHighlight(file.name, query)" :key="part">
              <mark v-if="segment.hit" class="rounded-[3px] bg-primary/15 px-px text-inherit">{{
                segment.text
              }}</mark>
              <template v-else>{{ segment.text }}</template>
            </template>
          </span>
          <span class="ms-auto truncate text-[11px] text-muted-foreground/70">{{ file.directory }}</span>
        </button>
      </template>
    </VirtualList>

    <div class="flex shrink-0 items-center gap-2 border-t border-border/70 px-2.5 py-1 text-[11px] text-muted-foreground/70">
      <span>↑↓</span>
      <span>{{ t('agent.chat.mention.navigate') }}</span>
      <span class="opacity-40">·</span>
      <span>Enter</span>
      <span>{{ t('agent.chat.mention.confirm') }}</span>
      <span class="opacity-40">·</span>
      <span>Esc</span>
      <span>{{ t('agent.chat.mention.dismiss') }}</span>
    </div>
  </div>
</template>

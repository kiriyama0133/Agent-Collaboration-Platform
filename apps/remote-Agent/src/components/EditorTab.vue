<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from '@agent/locales'
import { FileText, Pin, X } from 'lucide-vue-next'
import type { OpenFile } from '../composables/useAgentWorkspace'

const props = defineProps<{ tab: OpenFile; active: boolean }>()
const emit = defineEmits<{ select: []; close: []; pin: [] }>()

const { t } = useI18n()

const name = computed(() => props.tab.path.slice(props.tab.path.lastIndexOf('/') + 1))
const dirty = computed(() => props.tab.content !== props.tab.saved)
</script>

<template>
  <!-- 用 div 而不是 button：里面还要放固定和关闭两个按钮，按钮不能嵌套 -->
  <div
    class="group/tab relative flex h-full max-w-[15rem] min-w-0 shrink-0 cursor-pointer items-center gap-1.5 border-e border-border/60 px-2 text-xs transition-colors"
    :class="
      active
        ? 'bg-background text-foreground'
        : 'text-muted-foreground hover:bg-accent/40 hover:text-foreground'
    "
    :data-active="active ? 'true' : undefined"
    :title="tab.path"
    role="tab"
    :aria-selected="active"
    @click="emit('select')"
    @auxclick.middle.prevent="emit('close')"
  >
    <!-- 当前标签靠顶部这条高亮区分，背景差别太弱，混在多标签里看不出来 -->
    <span v-if="active" class="absolute inset-x-0 top-0 h-0.5 bg-primary" />

    <button
      type="button"
      class="flex size-4 shrink-0 cursor-pointer items-center justify-center rounded transition-colors hover:text-foreground"
      :title="t(tab.pinned ? 'agent.editor.unpin' : 'agent.editor.pin')"
      @click.stop="emit('pin')"
    >
      <Pin v-if="tab.pinned" class="size-3" fill="currentColor" />
      <template v-else>
        <FileText class="size-3.5 group-hover/tab:hidden" />
        <Pin class="hidden size-3 -rotate-45 group-hover/tab:block" />
      </template>
    </button>

    <span class="min-w-0 truncate">{{ name }}</span>

    <span v-if="dirty" class="size-1.5 shrink-0 rounded-full bg-foreground" :title="t('agent.editor.unsaved')" />

    <button
      type="button"
      class="flex size-4 shrink-0 cursor-pointer items-center justify-center rounded transition-opacity hover:bg-accent hover:text-accent-foreground"
      :class="active ? 'opacity-70 hover:opacity-100' : 'opacity-0 group-hover/tab:opacity-100 focus-visible:opacity-100'"
      :title="t('agent.editor.close')"
      @click.stop="emit('close')"
    >
      <X class="size-3" />
    </button>
  </div>
</template>

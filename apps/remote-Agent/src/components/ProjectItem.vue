<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { Check, FolderClosed, MoreHorizontal, PencilLine, Pin, PinOff, Trash2, X } from 'lucide-vue-next'
import { Dropdown, type DropdownItem } from '@agent/design-system'
import type { AgentProject } from '@agent/fs-node/client'
import { useI18n } from '@agent/locales'

interface Props {
  project: AgentProject
  active?: boolean
  pinned?: boolean
}

const props = withDefaults(defineProps<Props>(), { active: false, pinned: false })

const emit = defineEmits<{
  select: [id: string]
  rename: [payload: { id: string; name: string }]
  pin: [id: string]
  delete: [payload: { id: string; name: string }]
}>()

const { t } = useI18n()

const editing = ref(false)
const draft = ref('')
const inputRef = ref<HTMLInputElement | null>(null)

const canCommit = computed(() => draft.value.trim().length > 0)

const actions = computed<DropdownItem[]>(() => [
  { value: 'rename', label: t('chat.actions.rename'), icon: PencilLine },
  {
    value: 'pin',
    label: props.pinned ? t('chat.actions.unpin') : t('chat.actions.pin'),
    icon: props.pinned ? PinOff : Pin,
  },
  {
    value: 'delete',
    label: t('chat.actions.delete'),
    icon: Trash2,
    danger: true,
    separatorBefore: true,
  },
])

async function startEditing() {
  draft.value = props.project.name
  editing.value = true
  await nextTick()
  window.setTimeout(() => inputRef.value?.select(), 0)
}

function cancelEditing() {
  editing.value = false
  draft.value = ''
}

function commitEditing() {
  const name = draft.value.trim()
  editing.value = false
  draft.value = ''
  if (!name || name === props.project.name) return
  emit('rename', { id: props.project.id, name })
}

function onAction(value: string) {
  if (value === 'rename') {
    void startEditing()
    return
  }
  if (value === 'pin') {
    emit('pin', props.project.id)
    return
  }
  if (value === 'delete') {
    emit('delete', { id: props.project.id, name: props.project.name })
  }
}
</script>

<template>
  <div
    class="group flex min-w-0 items-center rounded-lg pr-1 transition-colors"
    :class="
      props.active
        ? 'bg-accent text-accent-foreground'
        : 'text-muted-foreground hover:bg-accent/60 hover:text-accent-foreground'
    "
  >
    <div v-if="editing" class="flex min-w-0 flex-1 items-center gap-0.5 py-1 pl-1.5">
      <input
        ref="inputRef"
        v-model="draft"
        class="h-7 min-w-0 flex-1 rounded-md border border-input bg-background px-2 text-[13px] text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
        maxlength="120"
        :aria-label="t('chat.actions.rename')"
        @keydown.enter.prevent="commitEditing"
        @keydown.esc.prevent="cancelEditing"
      />
      <button
        type="button"
        class="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded-md text-foreground hover:bg-accent disabled:opacity-40"
        :disabled="!canCommit"
        :aria-label="t('chat.actions.save')"
        @click="commitEditing"
      >
        <Check class="size-3.5" />
      </button>
      <button
        type="button"
        class="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded-md hover:bg-accent"
        :aria-label="t('chat.actions.cancel')"
        @click="cancelEditing"
      >
        <X class="size-3.5" />
      </button>
    </div>

    <template v-else>
      <button
        type="button"
        class="flex min-w-0 flex-1 cursor-pointer items-center gap-2 px-2 py-1.5 text-left text-sm"
        :title="props.project.name"
        @click="emit('select', props.project.id)"
      >
        <FolderClosed class="size-4 shrink-0" />
        <span class="truncate">{{ props.project.name }}</span>
      </button>

      <Pin
        v-if="props.pinned"
        class="me-0.5 size-3 shrink-0 text-muted-foreground/70"
        :aria-label="t('chat.actions.pin')"
      />

      <Dropdown :items="actions" @select="onAction">
        <template #trigger>
          <button
            type="button"
            class="flex size-7 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground/70 opacity-0 transition-all duration-150 group-hover:opacity-100 hover:bg-background hover:text-foreground focus-visible:opacity-100 active:scale-90 data-[state=open]:bg-background data-[state=open]:opacity-100"
            :aria-label="t('chat.actions.more')"
          >
            <MoreHorizontal class="size-4" />
          </button>
        </template>
      </Dropdown>
    </template>
  </div>
</template>

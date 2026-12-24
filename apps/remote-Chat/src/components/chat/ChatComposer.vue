<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'
import { PluginSlot } from '@kiriyama-agent/remote-sdk/ui'
import { toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { Blocks, ImagePlus, SendHorizontal, Square, X } from 'lucide-vue-next'
import type { ChatPluginContribution } from '../../composables/useChatSession'
import { fileToAttachment, MAX_ATTACHMENTS } from '../../services/images'
import AttachmentPreview from './AttachmentPreview.vue'

export interface ChatSubmitPayload {
  text: string
  attachments: ChatAttachmentDto[]
  pluginContributions?: ChatPluginContribution[]
}

const props = withDefaults(defineProps<{ disabled?: boolean; placeholder?: string }>(), {
  disabled: false,
})

const draft = defineModel<string>({ default: '' })
const emit = defineEmits<{ submit: [payload: ChatSubmitPayload]; stop: [] }>()

const { t } = useI18n()

const attachments = ref<ChatAttachmentDto[]>([])
const pluginContributions = ref<ChatPluginContribution[]>([])
const textarea = ref<HTMLTextAreaElement>()
const fileInput = ref<HTMLInputElement>()
const isDragOver = ref(false)

const toolbarSlotContext = computed(() => ({
  disabled: props.disabled,
  contributions: pluginContributions.value,
  upsertContribution(item: ChatPluginContribution) {
    const idx = pluginContributions.value.findIndex((c) => c.id === item.id)
    if (idx >= 0) pluginContributions.value[idx] = item
    else pluginContributions.value.push(item)
  },
  removeContribution(id: string) {
    pluginContributions.value = pluginContributions.value.filter((c) => c.id !== id)
  },
  toggleContribution(item: ChatPluginContribution) {
    if (pluginContributions.value.some((c) => c.id === item.id)) {
      pluginContributions.value = pluginContributions.value.filter((c) => c.id !== item.id)
    } else {
      pluginContributions.value.push(item)
    }
  },
  hasContribution(id: string) {
    return pluginContributions.value.some((c) => c.id === id)
  },
}))

const canSend = computed(
  () =>
    !props.disabled &&
    (draft.value.trim().length > 0 ||
      attachments.value.length > 0 ||
      pluginContributions.value.length > 0)
)

function autoGrow() {
  const element = textarea.value
  if (!element) return
  element.style.height = 'auto'
  element.style.height = `${Math.min(element.scrollHeight, 140)}px`
}

watch(draft, () => {
  void nextTick(autoGrow)
})

function removeAttachment(index: number) {
  attachments.value = attachments.value.filter((_, current) => current !== index)
}

function extractImageFiles(data: DataTransfer | null): File[] {
  if (!data) return []
  return [...data.items]
    .filter((item) => item.kind === 'file' && item.type.startsWith('image/'))
    .map((item) => item.getAsFile())
    .filter((file): file is File => file !== null)
}

async function addImages(images: File[]) {
  const room = MAX_ATTACHMENTS - attachments.value.length
  if (room <= 0) {
    toaster.create({
      type: 'warning',
      title: t('chat.attachment.limit', { count: MAX_ATTACHMENTS }),
    })
    return
  }

  if (images.length > room) {
    toaster.create({
      type: 'warning',
      title: t('chat.attachment.limit', { count: MAX_ATTACHMENTS }),
    })
  }

  const settled = await Promise.allSettled(
    images.slice(0, room).map(async (image) => ({
      name: image.name,
      attachment: await fileToAttachment(image),
    }))
  )

  for (const outcome of settled) {
    if (outcome.status === 'fulfilled') {
      attachments.value.push(outcome.value.attachment)
    } else {
      toaster.create({
        type: 'error',
        title: t('chat.attachment.failed'),
      })
    }
  }
}

function triggerFilePicker() {
  if (props.disabled) return
  fileInput.value?.click()
}

function onFileChange(event: Event) {
  const input = event.target as HTMLInputElement
  const selected = input.files ? [...input.files].filter((f) => f.type.startsWith('image/')) : []
  input.value = ''
  if (selected.length > 0) {
    void addImages(selected)
  }
  textarea.value?.focus()
}

function onPaste(event: ClipboardEvent) {
  if (props.disabled) return
  const images = extractImageFiles(event.clipboardData)
  if (images.length === 0) return

  event.preventDefault()
  void addImages(images)
}

function onDragOver(event: DragEvent) {
  if (props.disabled || !event.dataTransfer?.types.includes('Files')) return
  event.preventDefault()
  isDragOver.value = true
}

function onDragLeave() {
  isDragOver.value = false
}

function onDrop(event: DragEvent) {
  isDragOver.value = false
  if (props.disabled) return
  const images = extractImageFiles(event.dataTransfer)
  if (images.length === 0) return

  event.preventDefault()
  void addImages(images)
}

function submit() {
  if (props.disabled) return
  const text = draft.value.trim()
  if (!text && attachments.value.length === 0 && pluginContributions.value.length === 0) return

  const currentAttachments = [...attachments.value]
  const currentContributions = [...pluginContributions.value]
  attachments.value = []
  pluginContributions.value = []
  emit('submit', {
    text,
    attachments: currentAttachments,
    pluginContributions: currentContributions,
  })
}

function onKeydown(event: KeyboardEvent) {
  if (event.isComposing) return
  if (event.key === 'Enter' && !event.shiftKey) {
    event.preventDefault()
    submit()
  }
}

function fill(text: string) {
  draft.value = text
  void nextTick(() => {
    textarea.value?.focus()
    const caret = draft.value.length
    textarea.value?.setSelectionRange(caret, caret)
    autoGrow()
  })
}

defineExpose({ fill })

onMounted(autoGrow)
</script>

<template>
  <form class="shrink-0 px-4 pt-1.5 pb-3.5" @submit.prevent="submit">
    <div
      class="mx-auto max-w-3xl rounded-2xl border bg-card shadow-xs transition-[border-color,box-shadow,background-color] focus-within:border-ring/55 focus-within:shadow-md focus-within:ring-2 focus-within:ring-ring/15"
      :class="isDragOver ? 'border-primary bg-primary/5 ring-2 ring-primary/20' : 'border-border'"
      @paste="onPaste"
      @dragover="onDragOver"
      @dragleave="onDragLeave"
      @drop="onDrop"
    >
      <input
        ref="fileInput"
        type="file"
        accept="image/png,image/jpeg,image/webp,image/gif"
        multiple
        class="hidden"
        @change="onFileChange"
      />

      <div v-if="attachments.length > 0" class="flex flex-wrap gap-2 px-3 pt-2.5">
        <AttachmentPreview
          v-for="(attachment, index) in attachments"
          :key="`${attachment.name}-${index}`"
          :attachment="attachment"
          removable
          @remove="removeAttachment(index)"
        />
      </div>

      <div v-if="pluginContributions.length > 0" class="flex flex-wrap gap-1.5 px-3 pt-2">
        <span
          v-for="item in pluginContributions"
          :key="item.id"
          :title="item.tooltip ?? item.label"
          class="inline-flex max-w-52 items-center gap-1 rounded-md border border-primary/30 bg-primary/10 px-2 py-0.5 text-[11px] text-primary"
        >
          <Blocks class="size-3 shrink-0" />
          <span class="truncate">{{ item.label }}</span>
          <button
            type="button"
            class="cursor-pointer rounded hover:bg-primary/20"
            @click="toolbarSlotContext.removeContribution(item.id)"
          >
            <X class="size-3" />
          </button>
        </span>
      </div>

      <textarea
        ref="textarea"
        v-model="draft"
        rows="1"
        :placeholder="props.placeholder ?? t('chat.inputPlaceholder')"
        class="block max-h-36 w-full resize-none bg-transparent px-3.5 pt-2.5 pb-1.5 text-[13.5px] leading-relaxed text-foreground outline-none placeholder:text-muted-foreground/60"
        @input="autoGrow"
        @keydown="onKeydown"
      />

      <div class="flex items-center gap-1.5 px-2.5 pb-2">
        <button
          type="button"
          class="inline-flex h-6.5 cursor-pointer items-center gap-1 rounded-md px-1.5 text-xs transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40"
          :class="attachments.length > 0 ? 'text-primary' : 'text-muted-foreground'"
          :title="t('chat.attachment.upload')"
          :disabled="props.disabled"
          @click="triggerFilePicker"
        >
          <ImagePlus class="size-3.5 shrink-0" />
          <span v-if="attachments.length > 0" class="font-mono text-[10.5px]">
            {{ attachments.length }}/{{ MAX_ATTACHMENTS }}
          </span>
        </button>

        <PluginSlot
          slot="composer:toolbar"
          app-id="remote-chat"
          :context="toolbarSlotContext"
          class="inline-flex items-center gap-1"
        />

        <span class="hidden truncate text-[11px] text-muted-foreground/60 sm:inline">
          {{ t('chat.composerHint') }}
        </span>

        <div class="ms-auto flex items-center gap-2">
          <span
            v-if="draft.length > 0"
            class="text-[11px] tabular-nums text-muted-foreground/50"
          >
            {{ draft.length }}
          </span>

          <button
            v-if="props.disabled"
            type="button"
            :title="t('chat.stop')"
            class="flex size-7.5 cursor-pointer items-center justify-center rounded-lg bg-destructive text-destructive-foreground shadow-xs transition-colors hover:bg-destructive/90"
            @click="emit('stop')"
          >
            <Square class="size-3 fill-current" />
          </button>
          <button
            v-else
            type="submit"
            :disabled="!canSend"
            :title="t('chat.send')"
            class="flex size-7.5 cursor-pointer items-center justify-center rounded-lg bg-primary text-primary-foreground shadow-xs transition-colors hover:bg-primary/90 disabled:pointer-events-none disabled:bg-muted disabled:text-muted-foreground/40 disabled:shadow-none"
          >
            <SendHorizontal class="size-3.5" />
          </button>
        </div>
      </div>
    </div>
  </form>
</template>

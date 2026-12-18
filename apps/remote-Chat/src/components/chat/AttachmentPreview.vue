<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from '@agent/locales'
import { Image as ImageIcon, X } from 'lucide-vue-next'
import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'

const props = withDefaults(
  defineProps<{ attachment: ChatAttachmentDto; size?: 'sm' | 'md'; removable?: boolean }>(),
  { size: 'sm', removable: false }
)

const emit = defineEmits<{ remove: [] }>()

const { t } = useI18n()

const frame = computed(() => (props.size === 'md' ? 'size-16 rounded-lg' : 'size-11 rounded-lg'))
const hasImage = computed(() => Boolean(props.attachment.dataUrl && props.attachment.dataUrl.length > 0))
</script>

<template>
  <div class="group/img relative shrink-0">
    <div class="overflow-hidden border border-border/75 bg-muted shadow-2xs" :class="frame">
      <img
        v-if="hasImage"
        :src="attachment.dataUrl"
        :alt="attachment.name"
        loading="lazy"
        decoding="async"
        class="h-full w-full object-cover"
      />
      <div
        v-else
        class="flex h-full w-full flex-col items-center justify-center gap-0.5 px-1 text-muted-foreground"
        :title="attachment.name"
      >
        <ImageIcon class="size-4 shrink-0 opacity-80" />
        <span class="w-full truncate text-center text-[9px] leading-tight opacity-75">{{
          attachment.name
        }}</span>
      </div>
    </div>

    <button
      v-if="removable"
      type="button"
      class="absolute -top-1.5 -right-1.5 flex size-4.5 cursor-pointer items-center justify-center rounded-full border border-border bg-card text-muted-foreground shadow-xs transition-colors hover:bg-accent hover:text-accent-foreground"
      :title="t('chat.attachment.remove')"
      @click="emit('remove')"
    >
      <X class="size-2.5" />
    </button>

    <div
      v-if="hasImage"
      class="pointer-events-none absolute bottom-full left-0 z-50 mb-2 hidden w-max max-w-[300px] rounded-xl border border-border bg-card p-1.5 shadow-lg group-hover/img:block"
    >
      <img
        :src="attachment.dataUrl"
        :alt="attachment.name"
        loading="lazy"
        decoding="async"
        class="max-h-[240px] w-auto rounded-lg"
      />
      <p class="mt-1 truncate px-0.5 text-[10.5px] text-muted-foreground">{{ attachment.name }}</p>
    </div>
  </div>
</template>

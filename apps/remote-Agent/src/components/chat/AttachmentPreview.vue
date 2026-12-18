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

const frame = computed(() => (props.size === 'md' ? 'size-16' : 'size-10'))
/** 历史消息不存字节，只有元信息时画一个占位，而不是一张裂图 */
const hasImage = computed(() => props.attachment.dataUrl.length > 0)
</script>

<template>
  <div class="group/img relative shrink-0">
    <div class="overflow-hidden rounded-md border border-border/70 bg-muted" :class="frame">
      <img
        v-if="hasImage"
        :src="attachment.dataUrl"
        :alt="attachment.name"
        loading="lazy"
        decoding="async"
        class="h-full w-full object-cover"
      />
      <div v-else class="flex h-full w-full items-center justify-center text-muted-foreground" :title="attachment.name">
        <ImageIcon class="size-3.5" />
      </div>
    </div>

    <button
      v-if="removable"
      type="button"
      class="absolute -top-1.5 -right-1.5 flex size-4 cursor-pointer items-center justify-center rounded-full border border-border bg-card text-muted-foreground shadow-xs transition-colors hover:bg-accent hover:text-accent-foreground"
      :title="t('agent.chat.attachment.remove')"
      @click="emit('remove')"
    >
      <X class="size-2.5" />
    </button>

    <!-- 悬停看大图。纯 CSS 浮层：虚拟列表会裁掉溢出内容，所以往上翻而不是跟着鼠标 -->
    <div
      v-if="hasImage"
      class="pointer-events-none absolute bottom-full left-0 z-50 mb-2 hidden w-max max-w-[300px] rounded-lg border border-border bg-card p-1 shadow-lg group-hover/img:block"
      data-snapshot-ignore
    >
      <img
        :src="attachment.dataUrl"
        :alt="attachment.name"
        loading="lazy"
        decoding="async"
        class="max-h-[240px] w-auto rounded"
      />
      <p class="mt-1 truncate px-0.5 text-[10.5px] text-muted-foreground">{{ attachment.name }}</p>
    </div>
  </div>
</template>

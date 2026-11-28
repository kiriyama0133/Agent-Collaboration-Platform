<script setup lang="ts">
import { computed, type HTMLAttributes } from 'vue'
import { cn } from '@agent/design-system'
import { Plug } from 'lucide-vue-next'
import { lobeIconUrl } from '../../constants/modelProviders'

interface Props {
  icon?: string
  /** 单色图标用 mask 渲染，跟随当前文字色；彩色图标直接 img */
  mono?: boolean
  class?: HTMLAttributes['class']
}

const props = defineProps<Props>()

const maskImage = computed(() => (props.icon ? `url("${lobeIconUrl(props.icon)}")` : 'none'))
</script>

<template>
  <span
    v-if="props.icon && props.mono"
    :class="cn('block size-5 bg-current', props.class)"
    :style="{
      maskImage,
      maskSize: 'contain',
      maskRepeat: 'no-repeat',
      maskPosition: 'center',
      WebkitMaskImage: maskImage,
    }"
  />
  <img
    v-else-if="props.icon"
    :src="lobeIconUrl(props.icon)"
    alt=""
    loading="lazy"
    :class="cn('size-5 object-contain', props.class)"
  />
  <Plug v-else :class="cn('size-5', props.class)" />
</template>

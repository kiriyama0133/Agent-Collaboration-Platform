<script setup lang="ts">
import { onBeforeUnmount, ref, watch, type HTMLAttributes } from 'vue'
import { Search, X } from 'lucide-vue-next'
import { cn } from '../../../lib/utils'

interface Props {
  modelValue?: string
  placeholder?: string
  /** 防抖时长（毫秒），默认 250ms；传 0 表示立即触发 */
  debounceMs?: number
  disabled?: boolean
  clearable?: boolean
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  modelValue: '',
  placeholder: '',
  debounceMs: 250,
  disabled: false,
  clearable: true,
})

const emit = defineEmits<{
  'update:modelValue': [value: string]
  search: [value: string]
}>()

const innerValue = ref(props.modelValue)
let timer: ReturnType<typeof setTimeout> | undefined

function cancelTimer() {
  if (timer !== undefined) {
    clearTimeout(timer)
    timer = undefined
  }
}

watch(
  () => props.modelValue,
  (next) => {
    if (next !== innerValue.value) {
      innerValue.value = next
    }
  }
)

function commit(value: string) {
  emit('update:modelValue', value)
  emit('search', value)
}

function handleInput(event: Event) {
  const value = (event.target as HTMLInputElement).value
  innerValue.value = value
  cancelTimer()

  if (props.debounceMs <= 0) {
    commit(value)
    return
  }

  timer = setTimeout(() => {
    timer = undefined
    commit(value)
  }, props.debounceMs)
}

function handleClear() {
  cancelTimer()
  innerValue.value = ''
  commit('')
}

onBeforeUnmount(cancelTimer)
</script>

<template>
  <div :class="cn('relative flex items-center', props.class)">
    <Search class="pointer-events-none absolute left-3 size-4 text-muted-foreground" />
    <input
      :value="innerValue"
      type="search"
      :disabled="props.disabled"
      :placeholder="props.placeholder"
      class="h-9 w-full rounded-lg border border-input bg-background py-1.5 pl-9 pr-8 text-sm text-foreground outline-none transition-colors placeholder:text-muted-foreground focus:border-primary focus:ring-2 focus:ring-ring/30 disabled:cursor-not-allowed disabled:opacity-50"
      @input="handleInput"
    />
    <button
      v-if="props.clearable && innerValue.length > 0 && !props.disabled"
      type="button"
      class="absolute right-2 flex size-5 cursor-pointer items-center justify-center rounded-sm text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
      aria-label="Clear search"
      @click="handleClear"
    >
      <X class="size-3.5" />
    </button>
  </div>
</template>

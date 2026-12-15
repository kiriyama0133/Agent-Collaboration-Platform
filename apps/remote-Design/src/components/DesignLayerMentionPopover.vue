<script setup lang="ts">
import { computed, ref, watch, type Component } from 'vue'
import {
  Circle,
  Component as ComponentIcon,
  Frame,
  Layers,
  Search,
  Square,
  Star,
  Type,
  X,
} from 'lucide-vue-next'
import {
  formatLayerTypeShort,
  isComponentNodeType,
  type CanvasLayerCandidate,
} from '../services/designMentions'

const props = defineProps<{
  open: boolean
  layers: CanvasLayerCandidate[]
  mentionedIds: Set<string>
  inlineQuery: string | null
  activeIndex: number
}>()

const emit = defineEmits<{
  select: [layer: CanvasLayerCandidate]
  'update:activeIndex': [index: number]
  close: []
}>()

const filterScope = ref<'all' | 'component' | 'selected'>('all')
const manualSearch = ref('')

watch(
  () => props.open,
  (isOpen) => {
    if (!isOpen) {
      manualSearch.value = ''
      filterScope.value = 'all'
    }
  }
)

const effectiveQuery = computed(() =>
  (props.inlineQuery !== null ? props.inlineQuery : manualSearch.value).trim().toLowerCase()
)

const filteredLayers = computed(() => {
  const query = effectiveQuery.value
  return props.layers
    .filter((item) => {
      if (filterScope.value === 'component' && !item.isComponent) return false
      if (filterScope.value === 'selected' && !item.selected) return false
      if (!query) return true
      return (
        item.name.toLowerCase().includes(query) ||
        item.type.toLowerCase().includes(query) ||
        formatLayerTypeShort(item.type).toLowerCase().includes(query)
      )
    })
    .toSorted((a, b) => {
      // 画布上当前选中的图层优先排在最前，方便一键 @ 引用
      if (a.selected !== b.selected) return a.selected ? -1 : 1
      if (Boolean(a.isComponent) !== Boolean(b.isComponent)) return a.isComponent ? -1 : 1
      return 0
    })
})

watch(
  () => filteredLayers.value.length,
  (len) => {
    if (props.activeIndex >= len) {
      emit('update:activeIndex', Math.max(0, len - 1))
    }
  }
)

function iconForLayer(type: string): Component {
  if (isComponentNodeType(type)) return ComponentIcon
  if (type === 'FRAME' || type === 'SECTION' || type === 'GROUP') return Frame
  if (type === 'TEXT') return Type
  if (type === 'ELLIPSE') return Circle
  if (type === 'STAR' || type === 'POLYGON' || type === 'VECTOR') return Star
  return Square
}

defineExpose({
  filteredLayers,
})
</script>

<template>
  <div
    v-if="open"
    class="absolute inset-x-0 bottom-full z-30 mb-2 flex max-h-64 flex-col overflow-hidden rounded-xl border border-border bg-card shadow-lg"
  >
    <!-- 顶部过滤栏 + 搜索 -->
    <div class="flex flex-col gap-1.5 border-b border-border/70 bg-muted/35 px-2.5 py-2">
      <div class="flex items-center justify-between gap-1">
        <div class="flex items-center gap-1">
          <button
            type="button"
            class="cursor-pointer rounded-sm px-2 py-0.5 text-[11px] font-medium transition-colors"
            :class="
              filterScope === 'all'
                ? 'border border-border/70 bg-card text-primary'
                : 'text-muted-foreground hover:text-foreground'
            "
            @click="filterScope = 'all'"
          >
            全部 ({{ layers.length }})
          </button>
          <button
            type="button"
            class="cursor-pointer rounded-sm px-2 py-0.5 text-[11px] font-medium transition-colors"
            :class="
              filterScope === 'component'
                ? 'border border-border/70 bg-card text-primary'
                : 'text-muted-foreground hover:text-foreground'
            "
            @click="filterScope = 'component'"
          >
            组件
          </button>
          <button
            type="button"
            class="cursor-pointer rounded-sm px-2 py-0.5 text-[11px] font-medium transition-colors"
            :class="
              filterScope === 'selected'
                ? 'border border-border/70 bg-card text-primary'
                : 'text-muted-foreground hover:text-foreground'
            "
            @click="filterScope = 'selected'"
          >
            已选中
          </button>
        </div>

        <button
          type="button"
          aria-label="关闭图层选择"
          class="flex size-5 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-muted hover:text-foreground"
          @click="emit('close')"
        >
          <X class="size-3.5" />
        </button>
      </div>

      <div
        v-if="inlineQuery === null"
        class="flex h-7 items-center gap-1.5 rounded-md border border-border bg-card px-2"
      >
        <Search class="size-3.5 shrink-0 text-muted-foreground" />
        <input
          v-model="manualSearch"
          type="text"
          placeholder="搜索图层或组件名称..."
          class="min-w-0 flex-1 bg-transparent text-xs text-foreground outline-none placeholder:text-muted-foreground/70"
          @keydown.escape.stop.prevent="emit('close')"
        />
      </div>
    </div>

    <!-- 图层候选列表 -->
    <div v-if="filteredLayers.length === 0" class="flex flex-col items-center gap-1 px-3 py-5 text-center">
      <Layers class="size-4 text-muted-foreground/60" />
      <span class="text-xs text-muted-foreground">未找到匹配的图层或组件</span>
    </div>

    <div v-else class="min-h-0 flex-1 overflow-y-auto p-1">
      <button
        v-for="(item, idx) in filteredLayers"
        :key="item.id"
        type="button"
        class="flex w-full cursor-pointer items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-left text-xs transition-colors"
        :class="
          idx === activeIndex
            ? 'bg-accent text-accent-foreground'
            : 'text-foreground hover:bg-muted/60'
        "
        @mouseenter="emit('update:activeIndex', idx)"
        @mousedown.prevent="emit('select', item)"
      >
        <div class="flex min-w-0 flex-1 items-center gap-1.5">
          <component
            :is="iconForLayer(item.type)"
            class="size-3.5 shrink-0"
            :class="item.isComponent || item.selected ? 'text-primary' : 'text-muted-foreground'"
          />
          <span class="truncate font-medium">{{ item.name }}</span>
          <span
            v-if="item.selected"
            class="shrink-0 rounded-full bg-primary/15 px-1.5 py-0.2 text-[10px] font-medium text-primary"
          >
            已选中
          </span>
          <span
            v-else-if="item.isComponent"
            class="shrink-0 rounded-sm border border-primary/30 bg-accent/50 px-1 py-0.2 text-[10px] text-primary"
          >
            {{ formatLayerTypeShort(item.type) }}
          </span>
          <span
            v-if="mentionedIds.has(item.id)"
            class="shrink-0 text-[10px] text-muted-foreground"
          >
            已引用
          </span>
        </div>

        <span class="shrink-0 font-mono text-[10.5px] text-muted-foreground">
          {{ item.width }}×{{ item.height }}
        </span>
      </button>
    </div>
  </div>
</template>

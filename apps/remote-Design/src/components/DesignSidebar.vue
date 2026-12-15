<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue'
import { Plus, X } from 'lucide-vue-next'
import { toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { useDesignStore } from '../stores/designStore'
import { bindMafRuntime } from '../services/mafRuntime'
import CanvasItem from './CanvasItem.vue'

bindMafRuntime()

/**
 * 宿主「共享容器」里属于 OpenPencil 的实例选择器：
 * 列出本地保存的 .fig 画布实例，支持新建、切换、重命名、置顶/取消置顶与删除。
 */
const { t } = useI18n()
const store = useDesignStore()

const creating = ref(false)
const draftName = ref('')
const draftInput = ref<HTMLInputElement>()

onMounted(() => {
  void store.ensureHydrated()
})

function startCreate() {
  creating.value = true
  draftName.value = ''
  void nextTick(() => draftInput.value?.focus())
}

function cancelCreate() {
  creating.value = false
  draftName.value = ''
}

async function commitCreate() {
  const name = draftName.value.trim()
  if (!name) {
    cancelCreate()
    return
  }
  const created = await store.createCanvas(name)
  cancelCreate()
  toaster.success({ title: t('design.sidebar.created', { name: created.name }) })
}

function handleRename(payload: { id: string; name: string }) {
  store.renameCanvas(payload.id, payload.name)
  toaster.success({ title: t('agent.tree.renamed', { name: payload.name }) })
}

function handlePin(id: string) {
  store.togglePinCanvas(id)
}

async function handleDelete(payload: { id: string; name: string }) {
  await store.deleteCanvas(payload.id)
  toaster.info({ title: t('design.sidebar.deleted', { name: payload.name }) })
}
</script>

<template>
  <div class="flex h-full flex-col">
    <div class="flex h-8 shrink-0 items-center gap-1 px-3">
      <span class="text-[11px] font-medium tracking-wide text-muted-foreground uppercase">
        {{ t('design.sidebar.title') }}
      </span>
      <button
        type="button"
        class="ms-auto flex h-5 w-5 cursor-pointer items-center justify-center rounded text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
        :title="t('design.sidebar.create')"
        @click="startCreate"
      >
        <Plus class="size-3.5" />
      </button>
    </div>

    <div v-if="creating" class="flex shrink-0 items-center gap-1 px-1.5 pb-1.5">
      <input
        ref="draftInput"
        v-model="draftName"
        :placeholder="t('design.sidebar.placeholder')"
        class="h-7 min-w-0 flex-1 rounded border border-input bg-background px-2 text-[13px] text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
        @keydown.enter.prevent="commitCreate"
        @keydown.esc.prevent="cancelCreate"
      />
      <button
        type="button"
        class="flex h-6 w-6 shrink-0 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-accent"
        :title="t('design.actions.cancel')"
        @click="cancelCreate"
      >
        <X class="size-3.5" />
      </button>
    </div>

    <div class="min-h-0 flex-1 space-y-0.5 overflow-auto px-1.5">
      <CanvasItem
        v-for="canvas in store.sortedCanvases"
        :key="canvas.id"
        :canvas="canvas"
        :active="canvas.id === store.activeCanvasId"
        @select="store.selectCanvas"
        @rename="handleRename"
        @pin="handlePin"
        @delete="handleDelete"
      />
    </div>
  </div>
</template>

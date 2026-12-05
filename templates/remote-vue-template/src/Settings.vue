<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { Button, Switch } from '@kiriyama-agent/remote-sdk/ui'
import { useSampleStore } from './store'

const host = useRemoteHost()
const store = useSampleStore()
const saving = ref(false)
const lastSavedText = ref('')

onMounted(async () => {
  if (!host?.ipc.isAvailable || !host.ipc.hasPermission('storage:private')) return
  const saved = await host.ipc.readPrivateFile('note.txt')
  if (saved !== null) {
    store.note = saved
    lastSavedText.value = saved
  }
})

async function saveToPrivateStorage() {
  if (!host?.ipc.isAvailable) {
    host?.notify({ type: 'warning', title: '仅桌面端支持私有沙箱存储' })
    return
  }
  saving.value = true
  try {
    await host.ipc.writePrivateFile('note.txt', store.note)
    lastSavedText.value = store.note
    host.notify({
      type: 'success',
      title: '已保存到微应用私有目录',
      description: '<userData>/app-data/remote-sample/note.txt',
    })
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="space-y-5 p-6">
    <div>
      <h3 class="text-sm font-semibold text-foreground">示例扩展设置</h3>
      <p class="mt-1 text-xs text-muted-foreground">
        该页签由微应用通过 manifest.settingsTab + exposes.settings 注册到宿主 SettingsPanel。
      </p>
    </div>

    <div class="space-y-2">
      <label class="text-xs font-medium text-foreground">欢迎文案（可持久化到受控私有目录）</label>
      <div class="flex items-center gap-2">
        <input
          v-model="store.note"
          type="text"
          class="flex-1 rounded-lg border border-border bg-background px-3 py-1.5 text-xs text-foreground outline-none focus:border-primary"
        />
        <Button size="sm" :disabled="saving" @click="saveToPrivateStorage">
          {{ saving ? '保存中…' : '落盘保存' }}
        </Button>
      </div>
      <p v-if="lastSavedText" class="text-[11px] text-muted-foreground">
        上次落盘内容：{{ lastSavedText }}
      </p>
    </div>

    <div class="flex items-center justify-between rounded-xl border border-border bg-background/60 p-3">
      <div>
        <div class="text-xs font-medium text-foreground">显示顶部扩展栏组件</div>
        <div class="text-[11px] text-muted-foreground">控制 TopBarWidget 在宿主顶部 Dock 栏的挂载</div>
      </div>
      <Switch
        :model-value="store.showTopDock"
        @update:model-value="(v: boolean) => (store.showTopDock = v)"
      />
    </div>

    <div class="flex items-center justify-between rounded-xl border border-border bg-background/60 p-3">
      <div>
        <div class="text-xs font-medium text-foreground">顶部组件全局常驻</div>
        <div class="text-[11px] text-muted-foreground">开启后切换到其他微应用时，顶栏组件依然保持常驻</div>
      </div>
      <Switch
        :model-value="store.pinTopDockGlobally"
        @update:model-value="(v: boolean) => (store.pinTopDockGlobally = v)"
      />
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { ArkAccordion, Drawer } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { ChevronDown, Trash2 } from 'lucide-vue-next'
import { useAgentTerminalStore } from '../stores/agentTerminalStore'
import TerminalSessionItem from './TerminalSessionItem.vue'

/**
 * 模型执行过的命令与它们的实时输出。面板只是 store 的视图：
 * 关掉再打开、切走再回来，记录都还在，命令也不会因此中断。
 */
const open = defineModel<boolean>({ default: false })

const { t } = useI18n()
const terminal = useAgentTerminalStore()

const bottom = ref<HTMLElement>()

const running = computed(() => terminal.sessions.filter((session) => session.status === 'running'))
/** 已完成按新到旧：刚跑完的那条才是要找的 */
const finished = computed(() =>
  terminal.sessions.filter((session) => session.status !== 'running').toReversed()
)

/** 有新输出就贴底；用户往上翻的时候会被拉回来，所以只在面板打开时滚 */
const totalChars = computed(() => terminal.sessions.reduce((sum, session) => sum + session.output.length, 0))

watch([totalChars, open], async () => {
  if (!open.value) return

  await nextTick()
  bottom.value?.scrollIntoView({ block: 'nearest' })
})

const itemTrigger =
  'group flex w-full cursor-pointer items-center gap-2 px-4 py-2 text-xs font-medium text-foreground outline-none transition-colors hover:bg-accent/50'
const chevron = 'size-3.5 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180'
const count = 'shrink-0 rounded-full bg-muted px-1.5 py-0.5 text-[10px] tabular-nums text-muted-foreground'
</script>

<template>
  <Drawer
    v-model:open="open"
    side="right"
    size="xl"
    :title="t('agent.terminal.title')"
    :description="t('agent.terminal.description')"
  >
    <template #actions>
      <button
        v-if="terminal.hasAny"
        type="button"
        class="flex h-7 cursor-pointer items-center gap-1 rounded-md px-2 text-xs text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
        :title="t('agent.terminal.clear')"
        @click="terminal.clear()"
      >
        <Trash2 class="size-3.5" />
      </button>
    </template>

    <div v-if="!terminal.hasAny" class="flex h-full flex-col items-center justify-center gap-2 px-6 py-10 text-center">
      <p class="text-sm text-foreground">{{ t('agent.terminal.empty') }}</p>
      <p class="max-w-xs text-xs leading-relaxed text-muted-foreground">{{ t('agent.terminal.emptyHint') }}</p>
    </div>

    <!-- 两组常驻：一条命令跑完是从上面挪到下面，折叠状态不该因此重置 -->
    <ArkAccordion.Root v-else multiple :default-value="['running', 'finished']" class="divide-y divide-border">
      <ArkAccordion.Item value="running">
        <ArkAccordion.ItemTrigger :class="itemTrigger">
          <ChevronDown :class="chevron" />
          <span class="flex-1 text-left">{{ t('agent.terminal.runningGroup') }}</span>
          <span v-if="running.length" :class="count">{{ running.length }}</span>
        </ArkAccordion.ItemTrigger>

        <ArkAccordion.ItemContent>
          <p v-if="!running.length" class="px-4 pt-1 pb-3 text-[11px] text-muted-foreground">
            {{ t('agent.terminal.noRunning') }}
          </p>
          <div v-else class="divide-y divide-border/60">
            <TerminalSessionItem v-for="session in running" :key="session.id" :session="session" />
          </div>
        </ArkAccordion.ItemContent>
      </ArkAccordion.Item>

      <ArkAccordion.Item value="finished">
        <ArkAccordion.ItemTrigger :class="itemTrigger">
          <ChevronDown :class="chevron" />
          <span class="flex-1 text-left">{{ t('agent.terminal.finishedGroup') }}</span>
          <span v-if="finished.length" :class="count">{{ finished.length }}</span>
        </ArkAccordion.ItemTrigger>

        <ArkAccordion.ItemContent>
          <p v-if="!finished.length" class="px-4 pt-1 pb-3 text-[11px] text-muted-foreground">
            {{ t('agent.terminal.noFinished') }}
          </p>
          <div v-else class="divide-y divide-border/60">
            <TerminalSessionItem v-for="session in finished" :key="session.id" :session="session" />
          </div>
        </ArkAccordion.ItemContent>
      </ArkAccordion.Item>
    </ArkAccordion.Root>

    <div ref="bottom" />
  </Drawer>
</template>

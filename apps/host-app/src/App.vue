<script setup lang="ts">
import { type Component, defineAsyncComponent, defineComponent, h, ref } from 'vue'
import { Avatar, Button, Toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import {
  MessageSquare,
  Bot,
  Workflow,
  BookOpen,
  PanelLeftClose,
  PanelLeftOpen,
  Settings,
} from 'lucide-vue-next'
import { useSidebarLayout } from './composables/useSidebarLayout'
import { hostConfig } from './config'
import { globalStore } from './stores/globalStore'
import SettingsPanel from './components/SettingsPanel.vue'
import SidebarOutlet from './components/SidebarOutlet.vue'

type MicroAppKey = 'chat' | 'studio' | 'workflow' | 'knowledge'

interface NavItem {
  key: MicroAppKey
  labelKey: string
  icon: Component
}

const { t } = useI18n()

const navItems: NavItem[] = [
  { key: 'chat', labelKey: 'nav.chat', icon: MessageSquare },
  { key: 'studio', labelKey: 'nav.studio', icon: Bot },
  { key: 'workflow', labelKey: 'nav.workflow', icon: Workflow },
  { key: 'knowledge', labelKey: 'nav.knowledge', icon: BookOpen },
]

const activeApp = ref<MicroAppKey>('chat')
const remoteRenderKey = ref(0)
const settingsOpen = ref(false)
const { isCollapsed, toggleSidebar } = useSidebarLayout()

/** 各微应用向侧栏容器注入的内容组件；未注册的应用侧栏留空 */
const sidebarLoaders: Partial<Record<MicroAppKey, () => Promise<{ default: Component }>>> = {
  chat: () => import('remote_chat/ChatSidebar'),
}

function navItemClass(active: boolean) {
  return [
    'flex w-full cursor-pointer items-center rounded-lg py-2.5 text-sm font-medium transition-colors',
    isCollapsed.value ? 'justify-center px-0' : 'gap-3 px-3',
    active
      ? 'bg-primary text-primary-foreground'
      : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground',
  ]
}

const RemoteLoadingState = defineComponent({
  name: 'RemoteLoadingState',
  setup() {
    return () =>
      h(
        'div',
        {
          class:
            'flex h-full w-full items-center justify-center rounded-xl border border-border bg-card text-sm text-muted-foreground',
        },
        t('chat.loadingRemote')
      )
  },
})

const RemoteErrorState = defineComponent({
  name: 'RemoteErrorState',
  setup() {
    return () =>
      h(
        'div',
        {
          class:
            'flex h-full w-full flex-col items-center justify-center gap-3 rounded-xl border border-dashed border-border bg-card p-6 text-center',
        },
        [
          h('p', { class: 'text-sm font-medium text-foreground' }, t('chat.errorTitle', { url: hostConfig.remoteChatOrigin })),
          h('p', { class: 'text-xs text-muted-foreground' }, t('chat.errorHint')),
          h(
            Button,
            {
              variant: 'default',
              size: 'sm',
              onClick: () => {
                remoteRenderKey.value += 1
              },
            },
            () => t('chat.retry')
          ),
        ]
      )
  },
})

const RemoteChatApp = defineAsyncComponent({
  loader: () => import('remote_chat/ChatApp'),
  loadingComponent: RemoteLoadingState,
  errorComponent: RemoteErrorState,
  delay: 100,
})
</script>

<template>
  <div class="flex h-screen w-screen overflow-hidden bg-background text-foreground">
    <!-- 左侧分栏：支持手动收缩展开与 768px 响应式断点自动折叠 -->
    <aside
      class="flex shrink-0 flex-col border-r border-border bg-card p-3 transition-[width] duration-200 ease-in-out"
      :class="isCollapsed ? 'w-16' : 'w-56'"
    >
      <div class="space-y-2">
        <!-- 侧边栏收缩/展开按钮 -->
        <div
          class="flex items-center pb-1"
          :class="isCollapsed ? 'justify-center' : 'justify-end'"
        >
          <Button
            variant="ghost"
            size="icon"
            class="h-8 w-8 cursor-pointer text-muted-foreground hover:text-foreground"
            :title="t(isCollapsed ? 'nav.expandSidebar' : 'nav.collapseSidebar')"
            :aria-label="t(isCollapsed ? 'nav.expandSidebar' : 'nav.collapseSidebar')"
            @click="toggleSidebar"
          >
            <PanelLeftOpen v-if="isCollapsed" class="size-4" />
            <PanelLeftClose v-else class="size-4" />
          </Button>
        </div>

        <!-- 微应用导航列表 -->
        <nav class="space-y-1">
          <button
            v-for="item in navItems"
            :key="item.key"
            type="button"
            :title="t(item.labelKey)"
            :class="navItemClass(activeApp === item.key)"
            @click="activeApp = item.key"
          >
            <component :is="item.icon" class="size-4 shrink-0" />
            <span v-if="!isCollapsed" class="truncate">{{ t(item.labelKey) }}</span>
          </button>
        </nav>
      </div>

      <!-- 两条分割线之间：当前微应用的侧栏内容，加载期用骨架屏占位 -->
      <div
        v-show="!isCollapsed"
        class="mt-2 flex min-h-0 flex-1 flex-col overflow-hidden border-t border-border pt-2"
      >
        <SidebarOutlet :loader="sidebarLoaders[activeApp]" />
      </div>

      <!-- 底部导航：设置入口 + 账号占位 -->
      <div class="mt-2 space-y-2 border-t border-border pt-2">
        <button
          type="button"
          :title="t('nav.settings')"
          :aria-label="t('nav.settings')"
          :class="navItemClass(false)"
          @click="settingsOpen = true"
        >
          <Settings class="size-4 shrink-0" />
          <span v-if="!isCollapsed" class="truncate">{{ t('nav.settings') }}</span>
        </button>

        <div class="flex items-center justify-center pb-1">
          <Avatar
            :src="globalStore.user?.avatarUrl"
            :fallback="globalStore.user?.username ?? t('nav.login')"
          />
        </div>
      </div>
    </aside>

    <!-- 右侧分栏：微应用内容页，不再留内边距，避免出现一圈异色边框 -->
    <main class="flex flex-1 flex-col overflow-hidden bg-background">
      <RemoteChatApp v-if="activeApp === 'chat'" :key="remoteRenderKey" class="h-full w-full" />
    </main>

    <SettingsPanel v-model:open="settingsOpen" />

    <Toaster />
  </div>
</template>

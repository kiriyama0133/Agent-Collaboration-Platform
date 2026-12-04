<script setup lang="ts">
import { type Component, defineAsyncComponent, defineComponent, h, ref } from 'vue'
import { Avatar, Button, Skeleton, TitleBar, Toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { hasDesktopBridge, type DesktopWindowControls } from '@agent/platform'
import {
  MessageSquare,
  Bot,
  PenTool,
  Wrench,
  Workflow,
  BookOpen,
  PanelLeftClose,
  PanelLeftOpen,
  Settings,
} from 'lucide-vue-next'
import { globalStore } from '@agent/app-state'
import { useSidebarLayout } from './composables/useSidebarLayout'
import { hostConfig } from './config'
import SettingsPanel from './components/SettingsPanel.vue'
import SidebarOutlet from './components/SidebarOutlet.vue'
import RemoteBoundary from './components/RemoteBoundary.vue'

type MicroAppKey = 'chat' | 'agent' | 'design' | 'tools' | 'workflow' | 'knowledge'

interface NavItem {
  key: MicroAppKey
  labelKey: string
  icon: Component
}

const { t } = useI18n()

const navItems: NavItem[] = [
  { key: 'chat', labelKey: 'nav.chat', icon: MessageSquare },
  { key: 'agent', labelKey: 'nav.agent', icon: Bot },
  { key: 'design', labelKey: 'nav.design', icon: PenTool },
  { key: 'tools', labelKey: 'nav.tools', icon: Wrench },
  { key: 'workflow', labelKey: 'nav.workflow', icon: Workflow },
  { key: 'knowledge', labelKey: 'nav.knowledge', icon: BookOpen },
]

const activeApp = ref<MicroAppKey>('chat')
const remoteRenderKey = ref(0)
const settingsOpen = ref(false)
const { isCollapsed, toggleSidebar } = useSidebarLayout()

/**
 * 桌面壳用无边框窗口，标题栏由前端自绘；浏览器里没有这个通道，整条栏不渲染。
 * 桥的形状在 @agent/fs/bridge 里定义，这里只取 window 这一段。
 */
const windowControls: DesktopWindowControls | undefined = hasDesktopBridge()
  ? (window as { agentBridge?: { window?: DesktopWindowControls } }).agentBridge?.window
  : undefined

/** 各微应用向侧栏容器注入的内容组件；未注册的应用侧栏留空 */
const sidebarLoaders: Partial<Record<MicroAppKey, () => Promise<{ default: Component }>>> = {
  chat: () => import('remote_chat/ChatSidebar'),
  agent: () => import('remote_agent/AgentSidebar'),
  design: () => import('remote_design/DesignSidebar'),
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

const skeletonBar = (width: string) => h(Skeleton, { class: `h-4 ${width}` })

// 远端 chunk 还没到时的预渲染骨架：形状对齐 ChatApp，切换时不会先白一下再变
const RemoteLoadingState = defineComponent({
  name: 'RemoteLoadingState',
  setup() {
    return () =>
      h('div', { class: 'flex h-full w-full flex-col bg-background' }, [
        h('div', { class: 'flex h-12 shrink-0 items-center border-b border-border px-4' }, skeletonBar('w-40')),
        h('div', { class: 'flex-1 px-4 py-6' }, [
          h('div', { class: 'mx-auto flex max-w-3xl flex-col gap-6' }, [
            h('div', { class: 'flex justify-end' }, [
              h(Skeleton, { class: 'h-9 w-40 rounded-2xl' }),
            ]),
            h('div', { class: 'space-y-2.5' }, [
              skeletonBar('w-11/12'),
              skeletonBar('w-4/5'),
              skeletonBar('w-2/3'),
            ]),
            h('div', { class: 'flex justify-end' }, [
              h(Skeleton, { class: 'h-9 w-28 rounded-2xl' }),
            ]),
            h('div', { class: 'space-y-2.5' }, [skeletonBar('w-full'), skeletonBar('w-3/4')]),
          ]),
        ]),
        h('div', { class: 'shrink-0 border-t border-border p-3' }, [
          h(Skeleton, { class: 'mx-auto h-10 w-full max-w-3xl rounded-xl' }),
        ]),
      ])
  },
})

/** 远端加载失败兜底：只有应用名与 origin 不同，骨架和重试按钮共用一份 */
function createRemoteErrorState(name: string, origin: string) {
  return defineComponent({
    name: 'RemoteErrorState',
    setup: () => () =>
      h(
        'div',
        {
          class:
            'flex h-full w-full flex-col items-center justify-center gap-3 rounded-xl border border-dashed border-border bg-card p-6 text-center',
        },
        [
          h('p', { class: 'text-sm font-medium text-foreground' }, t('remote.errorTitle', { name, url: origin })),
          h('p', { class: 'text-xs text-muted-foreground' }, t('remote.errorHint')),
          h(
            Button,
            {
              variant: 'default',
              size: 'sm',
              onClick: () => {
                remoteRenderKey.value += 1
              },
            },
            () => t('remote.retry')
          ),
        ]
      ),
  })
}

// Agent 是左右两栏布局，骨架也照这个形状来，切换时不会先闪一个单栏
const AgentLoadingState = defineComponent({
  name: 'AgentLoadingState',
  setup: () => () =>
    h('div', { class: 'flex h-full w-full flex-col bg-background' }, [
      h('div', { class: 'flex h-12 shrink-0 items-center border-b border-border px-4' }, skeletonBar('w-32')),
      h('div', { class: 'flex min-h-0 flex-1' }, [
        h(
          'div',
          { class: 'w-64 shrink-0 space-y-1.5 border-e border-border p-2' },
          Array.from({ length: 7 }, (_, index) => skeletonBar(index % 3 === 0 ? 'w-2/3' : 'w-full'))
        ),
        h('div', { class: 'flex-1 space-y-2.5 p-4' }, [
          skeletonBar('w-1/2'),
          skeletonBar('w-5/6'),
          skeletonBar('w-2/3'),
          skeletonBar('w-3/4'),
        ]),
      ]),
    ]),
})

const RemoteChatApp = defineAsyncComponent({
  loader: () => import('remote_chat/ChatApp'),
  loadingComponent: RemoteLoadingState,
  errorComponent: createRemoteErrorState(t('nav.chat'), hostConfig.remoteChatOrigin),
  delay: 100,
})

const RemoteAgentApp = defineAsyncComponent({
  loader: () => import('remote_agent/AgentApp'),
  loadingComponent: AgentLoadingState,
  errorComponent: createRemoteErrorState(t('nav.agent'), hostConfig.remoteAgentOrigin),
  delay: 100,
})

const RemoteToolsApp = defineAsyncComponent({
  loader: () => import('remote_tools/ToolsApp'),
  loadingComponent: RemoteLoadingState,
  errorComponent: createRemoteErrorState(t('nav.tools'), hostConfig.remoteToolsOrigin),
  delay: 100,
})

const RemoteDesignApp = defineAsyncComponent({
  loader: () => import('remote_design/DesignApp'),
  loadingComponent: RemoteLoadingState,
  errorComponent: createRemoteErrorState(t('nav.design'), hostConfig.remoteDesignOrigin),
  delay: 100,
})
</script>

<template>
  <div class="flex h-screen w-screen flex-col overflow-hidden bg-background text-foreground">
    <TitleBar
      v-if="windowControls"
      :controls="windowControls"
      title="Agent Workspace"
      icon="/favicon.ico"
    />

    <div class="flex min-h-0 flex-1 overflow-hidden">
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
      <!-- 按 activeApp 重新挂载边界：切走时把上一个远端的错误状态一起丢掉 -->
      <RemoteBoundary :key="`${activeApp}:${remoteRenderKey}`" @retry="remoteRenderKey += 1">
        <RemoteChatApp v-if="activeApp === 'chat'" :key="remoteRenderKey" class="h-full w-full" />
        <RemoteAgentApp v-else-if="activeApp === 'agent'" :key="remoteRenderKey" class="h-full w-full" />
        <RemoteDesignApp v-else-if="activeApp === 'design'" :key="remoteRenderKey" class="h-full w-full" />
        <RemoteToolsApp v-else-if="activeApp === 'tools'" :key="remoteRenderKey" class="h-full w-full" />
      </RemoteBoundary>
    </main>
    </div>

    <SettingsPanel v-model:open="settingsOpen" />

    <Toaster />
  </div>
</template>

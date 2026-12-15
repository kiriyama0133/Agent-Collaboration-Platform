<script setup lang="ts">
import {
  computed,
  type Component,
  defineAsyncComponent,
  defineComponent,
  h,
  ref,
} from 'vue'
import { Badge, Button, Skeleton, TitleBar, Toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { hasDesktopBridge, type DesktopWindowControls, type InstalledRemoteAppDto } from '@agent/platform'
import { resolveRemoteNavLabel, type DockRegion, type RemoteHostContext } from '@kiriyama-agent/remote-sdk'
import {
  Blocks,
  MessageSquare,
  Bot,
  PenTool,
  Wrench,
  Workflow,
  BookOpen,
  PanelLeftClose,
  PanelLeftOpen,
  Settings,
  Puzzle,
  Sparkles,
  Terminal,
  Database,
  Globe,
  Layers,
  Code2,
} from 'lucide-vue-next'
import { useSidebarLayout } from './composables/useSidebarLayout'
import { useDynamicRemotes } from './composables/useDynamicRemotes'
import { useShellSlotRegistry } from './composables/useShellSlotRegistry'
import { hostConfig } from './config'
import SettingsPanel, { type HostSettingsExtensionTab } from './components/SettingsPanel.vue'
import SidebarOutlet from './components/SidebarOutlet.vue'
import RemoteBoundary from './components/RemoteBoundary.vue'
import RemoteHostProvider from './components/RemoteHostProvider.vue'

type BuiltinAppKey = 'tools'

interface ResolvedNavItem {
  key: string
  label: string
  iconComponent?: Component
  iconUrl?: string
  badge: string | number | null
  section: 'primary' | 'bottom'
  order: number
}

const LUCIDE_ICON_MAP: Record<string, Component> = {
  'message-square': MessageSquare,
  bot: Bot,
  'pen-tool': PenTool,
  wrench: Wrench,
  workflow: Workflow,
  'book-open': BookOpen,
  puzzle: Puzzle,
  sparkles: Sparkles,
  terminal: Terminal,
  database: Database,
  globe: Globe,
  layers: Layers,
  'code-2': Code2,
}

const { t, locale } = useI18n()

/** 基座仅保留工具与微应用市场入口；其余业务应用（Chat / Agent / OpenPencil 等）全部由动态微应用提供 */
const builtinNavItems: Array<{ key: BuiltinAppKey; labelKey: string; icon: Component; order: number }> = [
  { key: 'tools', labelKey: 'nav.tools', icon: Wrench, order: 90 },
]

const activeApp = ref<string>('tools')
const remoteRenderKey = ref(0)
const settingsOpen = ref(false)
const settingsTab = ref<string>('preferences')
const { isCollapsed, toggleSidebar } = useSidebarLayout()

let disposeAppRef: ((appId: string) => void) | undefined

const dynamicAsyncCache = new Map<string, Component>()

function appRevisionKey(app: InstalledRemoteAppDto): string {
  return `${app.id}@${app.activeVersion}:${app.manifest.sha256 ?? ''}:${app.updatedAt}`
}

function clearDynamicAsyncCache(appId?: string): void {
  if (!appId) {
    dynamicAsyncCache.clear()
    return
  }
  const prefix = `${appId}@`
  for (const key of Array.from(dynamicAsyncCache.keys())) {
    if (key.startsWith(prefix)) {
      dynamicAsyncCache.delete(key)
    }
  }
}

const {
  installedApps: dynamicApps,
  refresh: refreshDynamicApps,
  loadExposedComponent,
  rollbackApp,
} = useDynamicRemotes((appId) => {
  clearDynamicAsyncCache(appId)
  disposeAppRef?.(appId)
  if (activeApp.value === appId) {
    remoteRenderKey.value += 1
  }
})

async function retryActiveRemote(): Promise<void> {
  clearDynamicAsyncCache(activeApp.value)
  await refreshDynamicApps()
  remoteRenderKey.value += 1
}

const shellSlots = useShellSlotRegistry({
  isSidebarCollapsed: isCollapsed,
  navigate: switchActiveApp,
  openSettings: (section) => {
    if (section) settingsTab.value = section
    settingsOpen.value = true
  },
  getInstalledApp: (appId) => dynamicApps.value.find((item) => item.id === appId),
})

disposeAppRef = shellSlots.disposeApp

async function switchActiveApp(
  targetAppId: string,
  params?: Record<string, unknown>,
  sourceAppId?: string
): Promise<boolean> {
  if (targetAppId === activeApp.value) {
    if (params) {
      await shellSlots.notifyActivate(targetAppId, { params, sourceAppId })
    }
    return true
  }

  const allowed = await shellSlots.canDeactivate(activeApp.value, targetAppId)
  if (!allowed) return false

  activeApp.value = targetAppId
  await shellSlots.notifyActivate(targetAppId, { params, sourceAppId })
  return true
}

const enabledDynamicApps = computed(() =>
  dynamicApps.value.filter((item) => item.enabled)
)

const activeDynamicApp = computed<InstalledRemoteAppDto | undefined>(() =>
  enabledDynamicApps.value.find((item) => item.id === activeApp.value)
)

const activeHostContext = computed(() => shellSlots.getHostContext(activeApp.value))
const activeSidebarSlotComponent = computed(() => shellSlots.getSlotComponent(activeApp.value, 'sidebar'))
const activeNavActionsSlotComponent = computed(() =>
  shellSlots.getSlotComponent(activeApp.value, 'nav-actions')
)

function resolveIcon(rawIcon: string | undefined): { iconComponent?: Component; iconUrl?: string } {
  if (!rawIcon) return { iconComponent: Puzzle }
  if (rawIcon.startsWith('lucide:')) {
    const key = rawIcon.slice('lucide:'.length).trim().toLowerCase()
    return { iconComponent: LUCIDE_ICON_MAP[key] ?? Puzzle }
  }
  if (/^(data:|https?:|\/)/.test(rawIcon)) {
    return { iconUrl: rawIcon }
  }
  return { iconComponent: LUCIDE_ICON_MAP[rawIcon.toLowerCase()] ?? Puzzle }
}

const navItems = computed<ResolvedNavItem[]>(() => {
  const dynamicIds = new Set(enabledDynamicApps.value.map((item) => item.id))
  const list: ResolvedNavItem[] = builtinNavItems
    .filter((item) => !dynamicIds.has(item.key))
    .map((item) => {
      const override = shellSlots.getNavMetaOverride(item.key)
      return {
        key: item.key,
        label: override.label ?? t(item.labelKey),
        iconComponent: override.icon ? resolveIcon(override.icon).iconComponent : item.icon,
        iconUrl: override.icon ? resolveIcon(override.icon).iconUrl : undefined,
        badge: shellSlots.getNavBadge(item.key),
        section: 'primary',
        order: item.order,
      }
    })

  for (const app of enabledDynamicApps.value) {
    const override = shellSlots.getNavMetaOverride(app.id)
    const icon = resolveIcon(override.icon ?? app.manifest.nav.icon)
    list.push({
      key: app.id,
      label:
        override.label ??
        resolveRemoteNavLabel(app.manifest.nav, locale.value, app.manifest.name, (key) => t(key)),
      iconComponent: icon.iconComponent,
      iconUrl: icon.iconUrl,
      badge: shellSlots.getNavBadge(app.id),
      section: app.manifest.nav.section ?? 'primary',
      order: app.manifest.nav.order ?? 100,
    })
  }

  return list.toSorted((a, b) => a.order - b.order)
})

const primaryNavItems = computed(() => navItems.value.filter((item) => item.section !== 'bottom'))
const bottomNavItems = computed(() => navItems.value.filter((item) => item.section === 'bottom'))

/**
 * 桌面壳用无边框窗口，标题栏由前端自绘；浏览器里没有这个通道，整条栏不渲染。
 */
const windowControls: DesktopWindowControls | undefined = hasDesktopBridge()
  ? (window as { agentBridge?: { window?: DesktopWindowControls } }).agentBridge?.window
  : undefined

const activeSidebarLoader = computed<(() => Promise<{ default: Component }>) | undefined>(() => {
  const dynamic = activeDynamicApp.value
  if (!dynamic) return undefined
  const sidebarExpose = dynamic.manifest.exposes.sidebar
  return sidebarExpose ? () => loadExposedComponent(dynamic, sidebarExpose) : undefined
})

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
          ]),
        ]),
      ])
  },
})

function createRemoteErrorState(name: string, origin: string, rollbackTarget?: InstalledRemoteAppDto) {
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
          h('div', { class: 'flex items-center gap-2' }, [
            h(
              Button,
              {
                variant: 'default',
                size: 'sm',
                onClick: () => {
                  void retryActiveRemote()
                },
              },
              () => t('remote.retry')
            ),
            ...(rollbackTarget?.previousVersion
              ? [
                  h(
                    Button,
                    {
                      variant: 'outline',
                      size: 'sm',
                      onClick: async () => {
                        clearDynamicAsyncCache(rollbackTarget.id)
                        const ok = await rollbackApp(rollbackTarget.id)
                        if (ok) remoteRenderKey.value += 1
                      },
                    },
                    () => `回滚到 v${rollbackTarget.previousVersion}`
                  ),
                ]
              : []),
          ]),
        ]
      ),
  })
}

const RemoteToolsApp = defineAsyncComponent({
  loader: () => import('remote_tools/ToolsApp'),
  loadingComponent: RemoteLoadingState,
  errorComponent: createRemoteErrorState(t('nav.tools'), hostConfig.remoteToolsOrigin),
  delay: 100,
})

function getCachedRemoteComponent(
  cacheKey: string,
  app: InstalledRemoteAppDto,
  exposePath: string,
  withFallbackUi: boolean
): Component {
  let comp = dynamicAsyncCache.get(cacheKey)
  if (!comp) {
    comp = defineAsyncComponent({
      // 必须直接返回裸 Vue 组件（不能包一层无 __esModule 标记的 { default }，否则 Vue 会视为空组件选项而白屏）
      loader: async () => {
        try {
          return (await loadExposedComponent(app, exposePath)).default
        } catch (error) {
          dynamicAsyncCache.delete(cacheKey)
          throw error
        }
      },
      ...(withFallbackUi
        ? {
            loadingComponent: RemoteLoadingState,
            errorComponent: createRemoteErrorState(app.manifest.name, app.entryPath, app),
            delay: 100,
          }
        : { delay: 0 }),
    })
    dynamicAsyncCache.set(cacheKey, comp)
  }
  return comp
}

const activeDynamicComponent = computed<Component | null>(() => {
  const app = activeDynamicApp.value
  if (!app) return null
  return getCachedRemoteComponent(appRevisionKey(app), app, app.manifest.exposes.app, true)
})

const settingsExtensions = computed<HostSettingsExtensionTab[]>(() => {
  const result: HostSettingsExtensionTab[] = []
  const seenTabIds = new Set<string>()

  // 动态 registerSettingsSection 注册的设置页签
  for (const entry of shellSlots.registeredSettingsSections.value) {
    seenTabIds.add(entry.tabId)
    result.push({
      tabId: entry.tabId,
      appId: entry.appId,
      label: entry.label,
      icon: resolveIcon(entry.icon).iconComponent,
      component: entry.component,
      hostContext: shellSlots.getHostContext(entry.appId),
    })
  }

  // 清单静态声明了 exposes.settings 的微应用（按需懒加载）
  for (const app of enabledDynamicApps.value) {
    const settingsExpose = app.manifest.exposes.settings
    if (!settingsExpose) continue
    const tabId = `remote:${app.id}:${app.manifest.settingsTab?.id ?? 'settings'}`
    if (seenTabIds.has(tabId)) continue
    seenTabIds.add(tabId)

    const comp = getCachedRemoteComponent(`${appRevisionKey(app)}:settings`, app, settingsExpose, true)

    const label = app.manifest.settingsTab
      ? resolveRemoteNavLabel(
          { label: app.manifest.settingsTab.label },
          locale.value,
          app.manifest.name
        )
      : app.manifest.name

    result.push({
      tabId,
      appId: app.id,
      label,
      icon: resolveIcon(app.manifest.settingsTab?.icon ?? app.manifest.nav.icon).iconComponent,
      component: comp,
      hostContext: shellSlots.getHostContext(app.id),
    })
  }

  return result
})

interface ResolvedDockItem {
  widgetKey: string
  appId: string
  region: DockRegion
  order: number
  component: Component
  hostContext: RemoteHostContext
}

const allDockItems = computed<ResolvedDockItem[]>(() => {
  const result: ResolvedDockItem[] = []
  const seenKeys = new Set<string>()

  // 1. 运行时动态 registerDockWidget 注册的组件（含常驻 global 与应用级 active-app）
  for (const w of shellSlots.registeredDockWidgets.value) {
    if ((w.scope ?? 'global') !== 'global' && w.appId !== activeApp.value) continue
    seenKeys.add(w.widgetKey)
    result.push({
      widgetKey: w.widgetKey,
      appId: w.appId,
      region: w.region,
      order: w.order ?? 100,
      component: w.component,
      hostContext: shellSlots.getHostContext(w.appId),
    })
  }

  // 2. 清单静态声明的常驻/应用级 dockWidgets（启动即可挂载，无需先点开微应用）
  for (const app of enabledDynamicApps.value) {
    for (const w of app.manifest.dockWidgets ?? []) {
      if (w.scope !== 'global' && app.id !== activeApp.value) continue
      const logicalKey = `dock:${app.id}:${w.id}`
      if (seenKeys.has(logicalKey)) continue
      seenKeys.add(logicalKey)

      const revKey = appRevisionKey(app)
      const comp = getCachedRemoteComponent(`${revKey}:dock:${w.id}`, app, w.expose, false)
      result.push({
        widgetKey: `dock:${revKey}:${w.id}`,
        appId: app.id,
        region: w.region,
        order: w.order ?? 100,
        component: comp,
        hostContext: shellSlots.getHostContext(app.id),
      })
    }
  }

  return result.toSorted((a, b) => a.order - b.order)
})

const topLeftWidgets = computed(() => allDockItems.value.filter((i) => i.region === 'top-left'))
const topCenterWidgets = computed(() => allDockItems.value.filter((i) => i.region === 'top-center'))
const topRightWidgets = computed(() => allDockItems.value.filter((i) => i.region === 'top-right'))
const bottomLeftWidgets = computed(() => allDockItems.value.filter((i) => i.region === 'bottom-left'))
const bottomRightWidgets = computed(() => allDockItems.value.filter((i) => i.region === 'bottom-right'))

const activeNavLabel = computed(
  () => navItems.value.find((item) => item.key === activeApp.value)?.label ?? activeApp.value
)
</script>

<template>
  <div class="flex h-screen w-screen flex-col overflow-hidden bg-background text-foreground">
    <!-- 统一顶部标题与 Dock 栏（左：品牌 + 面包屑；中：快速搜索等；右：全局快捷动作 + 窗口控制） -->
    <TitleBar
      :controls="windowControls"
      title="Agent Workspace"
      icon="/favicon.ico"
    >
      <template v-if="topLeftWidgets.length > 0" #left>
        <RemoteHostProvider v-for="w in topLeftWidgets" :key="w.widgetKey" :context="w.hostContext">
          <component :is="w.component" />
        </RemoteHostProvider>
      </template>

      <template v-if="topCenterWidgets.length > 0" #center>
        <RemoteHostProvider v-for="w in topCenterWidgets" :key="w.widgetKey" :context="w.hostContext">
          <component :is="w.component" />
        </RemoteHostProvider>
      </template>

      <template v-if="topRightWidgets.length > 0" #right>
        <RemoteHostProvider v-for="w in topRightWidgets" :key="w.widgetKey" :context="w.hostContext">
          <component :is="w.component" />
        </RemoteHostProvider>
      </template>
    </TitleBar>

    <div class="flex min-h-0 flex-1 overflow-hidden">
      <aside
        class="flex shrink-0 flex-col border-r border-border bg-card p-3 transition-[width] duration-200 ease-in-out"
        :class="isCollapsed ? 'w-16' : 'w-56'"
      >
        <div class="space-y-2">
          <!-- 侧边栏头部：微应用动态注册的 nav-actions 插槽 + 收缩按钮 -->
          <div
            class="flex items-center gap-1 pb-1"
            :class="isCollapsed ? 'justify-center' : 'justify-between'"
          >
            <div v-if="!isCollapsed" class="flex min-w-0 flex-1 items-center gap-1">
              <RemoteHostProvider :key="`nav-actions:${activeApp}`" :context="activeHostContext">
                <component :is="activeNavActionsSlotComponent" v-if="activeNavActionsSlotComponent" />
              </RemoteHostProvider>
            </div>
            <Button
              variant="ghost"
              size="icon"
              class="h-8 w-8 shrink-0 cursor-pointer text-muted-foreground hover:text-foreground"
              :title="t(isCollapsed ? 'nav.expandSidebar' : 'nav.collapseSidebar')"
              :aria-label="t(isCollapsed ? 'nav.expandSidebar' : 'nav.collapseSidebar')"
              @click="toggleSidebar"
            >
              <PanelLeftOpen v-if="isCollapsed" class="size-4" />
              <PanelLeftClose v-else class="size-4" />
            </Button>
          </div>

          <!-- 微应用主导航列表 -->
          <nav class="space-y-1">
            <button
              v-for="item in primaryNavItems"
              :key="item.key"
              type="button"
              :title="item.label"
              :class="navItemClass(activeApp === item.key)"
              @click="void switchActiveApp(item.key)"
            >
              <img
                v-if="item.iconUrl"
                :src="item.iconUrl"
                :alt="item.label"
                class="size-4 shrink-0 object-contain"
              />
              <component :is="item.iconComponent" v-else class="size-4 shrink-0" />
              <span v-if="!isCollapsed" class="min-w-0 flex-1 truncate text-left">{{ item.label }}</span>
              <Badge
                v-if="!isCollapsed && item.badge !== null"
                variant="secondary"
                class="h-4 px-1.5 text-[10px]"
              >
                {{ item.badge }}
              </Badge>
            </button>
          </nav>
        </div>

        <!-- 当前微应用的侧栏共享容器：优先渲染动态 registerSlotComponent('sidebar')，回退到 manifest.exposes.sidebar -->
        <div
          v-show="!isCollapsed"
          class="mt-2 flex min-h-0 flex-1 flex-col overflow-hidden border-t border-border pt-2"
        >
          <RemoteHostProvider :key="`sidebar:${activeApp}`" :context="activeHostContext">
            <component :is="activeSidebarSlotComponent" v-if="activeSidebarSlotComponent" class="h-full" />
            <SidebarOutlet v-else :loader="activeSidebarLoader" />
          </RemoteHostProvider>
        </div>

        <!-- 底部导航：动态 bottom 区微应用 + 设置入口 + 账号占位 -->
        <div class="mt-2 space-y-2 border-t border-border pt-2">
          <button
            v-for="item in bottomNavItems"
            :key="item.key"
            type="button"
            :title="item.label"
            :class="navItemClass(activeApp === item.key)"
            @click="void switchActiveApp(item.key)"
          >
            <img
              v-if="item.iconUrl"
              :src="item.iconUrl"
              :alt="item.label"
              class="size-4 shrink-0 object-contain"
            />
            <component :is="item.iconComponent" v-else class="size-4 shrink-0" />
            <span v-if="!isCollapsed" class="min-w-0 flex-1 truncate text-left">{{ item.label }}</span>
          </button>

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
        </div>
      </aside>

      <!-- 右侧内容页：通过 RemoteHostProvider 注入宿主上下文，通过 RemoteBoundary 隔离渲染错误 -->
      <main class="flex flex-1 flex-col overflow-hidden bg-background">
        <RemoteHostProvider :key="`host:${activeApp}:${remoteRenderKey}`" :context="activeHostContext">
          <RemoteBoundary :key="`${activeApp}:${remoteRenderKey}`" @retry="void retryActiveRemote()">
            <component
              :is="activeDynamicComponent"
              v-if="activeDynamicComponent && activeDynamicApp"
              :key="`${appRevisionKey(activeDynamicApp)}:${remoteRenderKey}`"
              class="h-full w-full"
            />
            <RemoteToolsApp v-else-if="activeApp === 'tools'" :key="remoteRenderKey" class="h-full w-full" />
          </RemoteBoundary>
        </RemoteHostProvider>
      </main>
    </div>

    <!-- 底部固定高度状态栏（h-7 / 28px，显示当前微应用、已就绪微应用数量及微应用常驻组件） -->
    <footer
      class="flex h-7 shrink-0 items-center justify-between gap-3 border-t border-border bg-card px-3 text-[11px] text-muted-foreground select-none"
    >
      <div class="flex min-w-0 items-center gap-2.5 overflow-hidden">
        <span class="inline-flex shrink-0 items-baseline gap-1.5">
          <span class="truncate font-medium text-foreground/85">{{ activeNavLabel }}</span>
          <span v-if="activeDynamicApp" class="font-mono text-[10px] text-muted-foreground">
            v{{ activeDynamicApp.activeVersion }}
          </span>
        </span>

        <span class="h-3 w-px shrink-0 bg-border" aria-hidden="true" />

        <span class="inline-flex shrink-0 items-center gap-1 text-muted-foreground">
          <Blocks class="size-3 shrink-0 opacity-80" />
          <span>{{ t('statusBar.readyMicroApps', { count: enabledDynamicApps.length }) }}</span>
        </span>

        <template v-if="bottomLeftWidgets.length > 0">
          <span class="h-3 w-px shrink-0 bg-border" aria-hidden="true" />
          <RemoteHostProvider v-for="w in bottomLeftWidgets" :key="w.widgetKey" :context="w.hostContext">
            <component :is="w.component" />
          </RemoteHostProvider>
        </template>
      </div>
      <div class="flex min-w-0 items-center gap-3 overflow-hidden">
        <RemoteHostProvider v-for="w in bottomRightWidgets" :key="w.widgetKey" :context="w.hostContext">
          <component :is="w.component" />
        </RemoteHostProvider>
      </div>
    </footer>

    <SettingsPanel
      v-model:open="settingsOpen"
      v-model:tab="settingsTab"
      :extensions="settingsExtensions"
    />

    <Toaster />
  </div>
</template>

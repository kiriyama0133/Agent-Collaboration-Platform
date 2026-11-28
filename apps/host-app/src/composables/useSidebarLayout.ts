import { onBeforeUnmount, onMounted, ref } from 'vue'

const MOBILE_BREAKPOINT_QUERY = '(max-width: 768px)'

/**
 * 宿主侧边栏响应式折叠与手动收缩/展开 Composable
 * - 监听 768px (md) 响应式断点自动折叠/展开
 * - 支持通过收缩展开按钮手动切换
 */
export function useSidebarLayout() {
  const isCollapsed = ref(false)
  const isBelowBreakpoint = ref(false)
  let mediaQueryList: MediaQueryList | null = null

  function handleBreakpointChange(event: MediaQueryListEvent | MediaQueryList) {
    isBelowBreakpoint.value = event.matches
    isCollapsed.value = event.matches
  }

  function toggleSidebar() {
    isCollapsed.value = !isCollapsed.value
  }

  onMounted(() => {
    if (typeof window !== 'undefined' && typeof window.matchMedia === 'function') {
      mediaQueryList = window.matchMedia(MOBILE_BREAKPOINT_QUERY)
      handleBreakpointChange(mediaQueryList)
      mediaQueryList.addEventListener('change', handleBreakpointChange)
    }
  })

  onBeforeUnmount(() => {
    if (mediaQueryList) {
      mediaQueryList.removeEventListener('change', handleBreakpointChange)
    }
  })

  return {
    isCollapsed,
    isBelowBreakpoint,
    toggleSidebar,
  }
}

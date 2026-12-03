import { createToaster } from '@ark-ui/vue/toast'

const TOASTER_KEY = Symbol.for('@agent/design-system/toaster')
const globalScope = globalThis as Record<PropertyKey, unknown>

function createSharedToaster() {
  return createToaster({
    placement: 'bottom-end',
    overlap: true,
    gap: 16,
    offsets: '16px',
  })
}

type SharedToaster = ReturnType<typeof createSharedToaster>

function getOrCreateToaster(): SharedToaster {
  const existing = globalScope[TOASTER_KEY] as SharedToaster | undefined
  if (existing) return existing

  const instance = createSharedToaster()
  globalScope[TOASTER_KEY] = instance
  return instance
}

/**
 * 全局共享的 toast 队列，任意微应用调用 `toaster.create / toaster.success / toaster.error` 即可。
 * 挂在 globalThis 上确保宿主与各远程微前端（不同 origin 各自加载 design-system 时）
 * 共用同一个队列，由宿主挂载的 `<Toaster />` 统一渲染。
 */
export const toaster: SharedToaster = getOrCreateToaster()

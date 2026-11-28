import { createToaster } from '@ark-ui/vue/toast'

/** 全局共享的 toast 队列，任意模块调用 `toaster.create({ type: 'error', title })` 即可 */
export const toaster = createToaster({
  placement: 'bottom-end',
  overlap: true,
  gap: 12,
})

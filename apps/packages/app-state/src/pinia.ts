import { createPinia } from 'pinia'

/**
 * 全应用唯一的 Pinia 实例。各应用以单例方式共享本包，
 * 因此宿主与远程拿到的是同一个 runtime，store 实例天然是同一个。
 */
export const pinia = createPinia()

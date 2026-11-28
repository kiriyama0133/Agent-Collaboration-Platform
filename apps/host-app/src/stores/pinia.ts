import { createPinia } from 'pinia'

/**
 * 宿主应用全局唯一的 Pinia 运行时实例
 * 通过 @module-federation/vite 的 shared.pinia.singleton = true 与所有微应用共享运行时
 */
export const pinia = createPinia()

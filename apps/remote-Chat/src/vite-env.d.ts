/// <reference types="vite/client" />

declare module '*.vue' {
  import type { DefineComponent } from 'vue'
  const component: DefineComponent<{}, {}, any>
  export default component
}

declare module 'host_app/globalStore' {
  export type ThemeMode = 'light' | 'dark'
  export type LocaleCode = 'zh-CN' | 'en-US'
  export type UserStatus = 'active' | 'inactive' | 'unactivated'

  export interface GlobalUserProfile {
    userId: string
    username: string
    email: string
    tenantId: string
    companyName: string
    status: UserStatus
    avatarUrl?: string
  }

  export interface HostGlobalStoreInstance {
    user: GlobalUserProfile | null
    theme: ThemeMode
    locale: LocaleCode
    readonly isAuthenticated: boolean
    setTheme: (nextTheme: ThemeMode) => void
    toggleTheme: () => void
    setLocale: (nextLocale: LocaleCode) => void
    toggleLocale: () => void
    setUser: (nextUser: GlobalUserProfile | null) => void
  }

  export const globalStore: HostGlobalStoreInstance
  export default globalStore
}

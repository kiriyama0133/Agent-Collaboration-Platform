/// <reference types="vite/client" />

interface ImportMetaEnv {
  readonly VITE_REMOTE_AGENT_URL?: string
}

declare module '*.vue' {
  import type { DefineComponent } from 'vue'
  const component: DefineComponent<{}, {}, any>
  export default component
}

declare module 'monaco-editor/language/*/monaco.contribution' {}

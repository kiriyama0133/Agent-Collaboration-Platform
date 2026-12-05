import { resolve } from 'path'
import { defineConfig } from 'electron-vite'
import vue from '@vitejs/plugin-vue'

/**
 * workspace 包是 TS 源码，没有可 require 的构建产物。
 * 它们必须打进主进程产物——一旦留在 external，Electron 运行时会去 require 一个 .ts。
 */
const WORKSPACE_PACKAGES = [
  '@agent/fs',
  '@agent/fs-node',
  '@agent/platform',
  '@kiriyama-agent/tool-sdk',
  '@kiriyama-agent/remote-sdk',
]

export default defineConfig({
  main: {
    build: {
      externalizeDeps: { exclude: WORKSPACE_PACKAGES },
      rollupOptions: {
        // node:sqlite 是 Electron 内置模块，rollup 不知道该 resolve 到哪，显式 external
        external: ['node:sqlite'],
      },
    },
  },
  preload: {},
  renderer: {
    resolve: {
      alias: {
        '@renderer': resolve('src/renderer/src'),
      },
    },
    plugins: [vue()],
  },
})

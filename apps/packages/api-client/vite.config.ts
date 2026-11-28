import { defineConfig } from 'vite'

export default defineConfig({
  build: {
    lib: {
      entry: 'src/index.ts',
      formats: ['es'],
      fileName: 'index',
    },
    rollupOptions: {
      // SignalR 由宿主应用统一安装，避免打包出第二份运行时
      external: ['@microsoft/signalr'],
    },
  },
})

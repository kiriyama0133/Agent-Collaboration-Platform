import { FileSystemError, registerFileSystem } from '@agent/fs'
import { createOpfsBackend } from '@agent/fs/opfs'
import { hasDesktopBridge } from '@agent/platform'

/**
 * 组合根。联邦加载时 main.ts 不会执行，所以被 expose 的入口组件也要 import 这里；
 * ES module 只求值一次，重复 import 不会重复注册。
 *
 * 桌面壳的 IPC 后端还没写：这里显式失败，而不是悄悄退回 OPFS——
 * 那会让用户在桌面端编辑的文件落进浏览器存储，看着能用，回头在磁盘上找不到。
 */
registerFileSystem(async () => {
  if (hasDesktopBridge()) {
    throw new FileSystemError('storage_unavailable', '桌面端文件后端（IPC）尚未接入')
  }

  return createOpfsBackend()
})

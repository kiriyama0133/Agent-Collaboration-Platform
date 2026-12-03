import { createBridgeProjectStore, createJsonProjectStore, FileSystemError, getAppFileSystem, registerFileSystem, registerProjectStore } from '@agent/fs'
import { createBridgeBackend } from '@agent/fs/bridge'
import { createOpfsBackend } from '@agent/fs/opfs'
import { hasDesktopBridge } from '@agent/platform'

/**
 * 组合根。联邦加载时 main.ts 不会执行，所以被 expose 的入口组件也要 import 这里；
 * ES module 只求值一次，重复 import 不会重复注册。
 *
 * 平台差异只在这里分一次：有桌面桥就走主进程的 node 后端，否则走 OPFS。
 * 桥存在但没提供通道时必须显式失败——悄悄退回浏览器存储会让用户在桌面端编辑的文件
 * 落进 OPFS，看着能用，回头在磁盘上找不到。
 */
registerFileSystem(async () => {
  if (!hasDesktopBridge()) return createOpfsBackend()

  const transport = window.agentBridge?.fs
  if (!transport) {
    throw new FileSystemError('storage_unavailable', '桌面桥已注入，但没有提供 fs 通道')
  }

  return createBridgeBackend(transport)
})

const bridgeStore = hasDesktopBridge() ? window.agentBridge?.projects : undefined

registerProjectStore(
  bridgeStore ? createBridgeProjectStore(bridgeStore) : createJsonProjectStore(getAppFileSystem)
)

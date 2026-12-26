import {
  createBridgeBackend,
  createBridgeProjectStore,
  FileSystemError,
  registerFileSystem,
  registerProjectStore,
} from '@agent/fs-node/client'
import { hasDesktopBridge } from '@agent/platform'

/**
 * 桌面端文件系统与项目清单组合根：统一通过 Electron preload 桥接 `@agent/fs-node` 主进程后端。
 */
registerFileSystem(async () => {
  if (!hasDesktopBridge() || !window.agentBridge?.fs) {
    throw new FileSystemError('storage_unavailable', '当前环境未提供桌面端文件系统通道')
  }

  return createBridgeBackend(window.agentBridge.fs)
})

const bridgeStore = hasDesktopBridge() ? window.agentBridge?.projects : undefined
if (bridgeStore) {
  registerProjectStore(createBridgeProjectStore(bridgeStore))
}

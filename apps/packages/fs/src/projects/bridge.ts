import { FileSystemError } from '../errors'
import type { AgentProject, ProjectStore } from './contract'
import { isFileSystemErrorCode, type ProjectRequest, type ProjectResult, type ProjectTransport } from '../bridge/protocol'

/** 桌面端清单：所有操作都过桥，主进程负责 sqlite 与目录选择框 */
export function createBridgeProjectStore(transport: ProjectTransport): ProjectStore {
  async function call<T>(request: ProjectRequest): Promise<T> {
    const result: ProjectResult = await transport(request)

    if (!result.ok) {
      const { code, message } = result.error
      throw new FileSystemError(isFileSystemErrorCode(code) ? code : 'unknown', message)
    }

    return result.value as T
  }

  return {
    list: () => call<AgentProject[]>({ method: 'list' }),
    create: (name) => call<AgentProject | null>({ method: 'create', name }),
    rename: (id, name) => call<void>({ method: 'rename', id, name }),
    remove: (id) => call<void>({ method: 'remove', id }),
  }
}

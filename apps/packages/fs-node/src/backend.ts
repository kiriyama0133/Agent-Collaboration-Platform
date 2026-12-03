import { mkdir } from 'node:fs/promises'
import { FileSystemError, type FileSystemBackend } from '@agent/fs'
import { createNodeFileSystem } from './file-system'
import { rootPath } from './paths'

/** 项目 id → 本地绝对目录。查不到（记录被删、磁盘上目录被移走）必须返回 null，不能猜路径 */
export type ProjectDirectoryResolver = (projectId: string) => Promise<string | null> | string | null

export interface NodeBackendOptions {
  /** 应用数据根，只放应用级数据（导出临时文件等），不是项目文件的位置 */
  appRoot: string
  /**
   * 项目目录来源。desktop 从 sqlite 查，测试里直接给内存映射。
   * 每个项目是用户自己选的文件夹，所以后端不能再假设 `root/projects/<id>` 这种布局。
   */
  resolveProject: ProjectDirectoryResolver
}

/**
 * 桌面后端：应用根固定在 appRoot，项目根由 `resolveProject` 决定。
 * 两者都经过 `resolveInside` 的越界检查，虚拟路径永远出不了对应目录。
 */
export async function createNodeBackend(options: NodeBackendOptions): Promise<FileSystemBackend> {
  const appRoot = rootPath(options.appRoot)
  await mkdir(appRoot, { recursive: true })

  const app = createNodeFileSystem(appRoot)

  return {
    app: async () => app,
    project: async (projectId) => {
      const directory = await options.resolveProject(projectId)
      if (!directory) {
        throw new FileSystemError('not_found', `项目不存在或目录已被移除：${projectId}`)
      }

      return createNodeFileSystem(rootPath(directory))
    },
  }
}

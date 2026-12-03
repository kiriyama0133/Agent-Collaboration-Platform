import { MountMode, OPFSResource, Workspace } from '@cogineai/mafs-browser'
import type { FileEntry, FileSystem } from '../contract'
import type { FileSystemBackend } from '../provider'
import { toFileSystemError } from '../errors'
import { scopeFileSystem } from '../scope'
import { PROJECTS_DIR } from '../layout'
import { baseName } from '../paths'

/** OPFS 里的应用根。换名字等于换一片干净的存储。 */
const APP_ROOT = 'agent-workspace'

let workspace: Promise<Workspace> | null = null

function openWorkspace(): Promise<Workspace> {
  workspace ??= Promise.resolve(
    new Workspace({ '/': new OPFSResource({ root: APP_ROOT }) }, { mode: MountMode.WRITE })
  )
  return workspace
}

async function guard<T>(task: () => Promise<T>): Promise<T> {
  try {
    return await task()
  } catch (error) {
    throw toFileSystemError(error)
  }
}

/**
 * 浏览器后端：应用根映射到 OPFS 的 agent-workspace，每个项目是它下面 projects/<id> 的子树。
 * DOMException 在这一层翻译成 FileSystemError，端口以外看不到浏览器错误名。
 */
export async function createOpfsBackend(): Promise<FileSystemBackend> {
  const { fs } = await openWorkspace()

  const app: FileSystem = {
    // mafs 的 readdir 返回的是**完整虚拟路径**（`/projects/p_x/a.md`），不是名字。
    // 契约要求名字，这里必须裁掉目录部分：上层所有拼路径的代码都拿它当名字用，
    // 不裁就会二次拼接出一个永远不存在的路径，而 isDir 返回 false 会让它看着"能用"
    readdir: (path) => guard(async () => (await fs.readdir(path)).map((entry) => baseName(entry))),
    // mafs 的 stat 读 OPFS 句柄元数据，没有跨进程开销，逐个问类型比 IPC 便宜得多
    readdirEntries: (path) =>
      guard(async () =>
        Promise.all(
          (await fs.readdir(path)).map(async (entry): Promise<FileEntry> => {
            const stat = await fs.stat(entry)
            return { name: baseName(entry), type: stat.type === 'directory' ? 'directory' : 'file' }
          })
        )
      ),
    isDir: (path) => guard(() => fs.isDir(path)),
    exists: (path) => guard(() => fs.exists(path)),
    readText: (path) => guard(() => fs.readFileText(path)),
    writeText: (path, content) => guard(() => fs.writeFile(path, content)),
    mkdir: (path) => guard(() => fs.mkdir(path)),
    rename: (from, to) => guard(() => fs.rename(from, to)),
    unlink: (path) => guard(() => fs.unlink(path)),
    rmdir: (path) => guard(() => fs.rmdir(path)),
  }

  return {
    app: async () => app,
    project: async (projectId) => scopeFileSystem(app, `${PROJECTS_DIR}/${projectId}`),
  }
}

/** 只在整页卸载或调试时调用；正常流程不需要手动关 */
export async function closeOpfsFileSystem(): Promise<void> {
  if (!workspace) return
  const opened = await workspace
  workspace = null
  await opened.close()
}

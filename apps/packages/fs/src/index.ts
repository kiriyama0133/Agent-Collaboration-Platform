export type { FileSystem } from './contract'
export {
  activeProject,
  activateProject,
  getAppFileSystem,
  getFileSystem,
  registerFileSystem,
  type FileSystemBackend,
} from './provider'
export { readTree, ancestorPaths, type FileNode } from './tree'
export {
  createDirectory,
  createFile,
  entryExists,
  readTextFile,
  removeEntry,
  renameEntry,
  writeTextFile,
} from './operations'
export { baseName, isRootPath, joinPath, normalizePath, parentPath } from './paths'
export { FileSystemError, toFileSystemError, type FileSystemErrorCode } from './errors'
export { scopeFileSystem } from './scope'
export { createJsonProjectStore, type AgentProject, type ProjectStore } from './projects'

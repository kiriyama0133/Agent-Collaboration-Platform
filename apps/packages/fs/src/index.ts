export type { FileEntry, FileEntryType, FileSystem } from './contract'
export {
  activeProject,
  activateProject,
  getAppFileSystem,
  getFileSystem,
  registerFileSystem,
  type FileSystemBackend,
} from './provider'
export { readDirectoryChildren, readTree, ancestorPaths, type FileNode } from './tree'
export {
  copyEntry,
  createDirectory,
  createFile,
  entryExists,
  readTextFile,
  removeEntry,
  renameEntry,
  writeTextFile,
} from './operations'
export { baseName, isRootPath, joinPath, normalizePath, parentPath } from './paths'
export { isIgnoredName } from './ignore'
export { MANIFEST_PATH, PROJECTS_DIR } from './layout'
export { FileSystemError, toFileSystemError, type FileSystemErrorCode } from './errors'
export { scopeFileSystem } from './scope'
export { createJsonProjectStore, createBridgeProjectStore, getProjectStore, registerProjectStore, type AgentProject, type ProjectStore } from './projects'

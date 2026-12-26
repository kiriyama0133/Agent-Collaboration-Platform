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
export { FileSystemError, toFileSystemError, type FileSystemErrorCode } from './errors'
export { createBridgeProjectStore } from './projects-bridge'
export { getProjectStore, registerProjectStore } from './projects-provider'
export type { AgentProject, ProjectStore } from './projects-contract'
export {
  createBridgeBackend,
  type AgentBridge,
  type DesktopWindowControls,
  type FsFailure,
  type FsRequest,
  type FsResult,
  type FsScope,
  type FsTransport,
  type ProjectRequest,
  type ProjectResult,
} from './bridge'
export type { ProjectTransport } from './protocol'

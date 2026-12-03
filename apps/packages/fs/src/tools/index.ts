import { createStaticToolProvider, type ToolProvider } from '@agent/tools'
import { createFileSystemTools, type ToolAccess } from './files'

export type {
  AgentFileChange,
  AgentImage,
  AgentTool,
  AgentToolDefinition,
  AgentToolOutcome,
  ToolProvider,
} from '@agent/tools'
export { toOutcome } from '@agent/tools'
export { createFileSystemTools, type ToolAccess } from './files'

export function createFileSystemToolProvider(
  access: ToolAccess = 'readonly',
  id = 'fs'
): ToolProvider {
  return createStaticToolProvider(id, createFileSystemTools(access))
}

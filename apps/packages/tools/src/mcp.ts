import { z } from 'zod'

export const mcpTransportSchema = z.enum(['sse', 'streamable-http', 'stdio', 'plugin'])
export type McpTransportType = z.infer<typeof mcpTransportSchema>

/**
 * 随对话请求透传给后端的临时 MCP 配置（不落后端库）
 */
export const mcpServerConfigDtoSchema = z.object({
  name: z.string().trim().min(1, 'MCP 名称不能为空').max(64),
  transportType: mcpTransportSchema,
  endpointOrCommand: z.string().trim().min(1, '端点地址或启动命令不能为空'),
  configValues: z.record(z.string(), z.string()).default({}),
})

export type McpServerConfigDto = z.infer<typeof mcpServerConfigDtoSchema>

/**
 * 前端/桌面端本地维护的 MCP 安装记录（含启停状态与关联插件 ID）
 */
export const mcpServerRecordSchema = mcpServerConfigDtoSchema.extend({
  id: z.string().min(1),
  pluginId: z.string().optional(),
  enabled: z.boolean().default(true),
  description: z.string().optional(),
  updatedAt: z.number().int().nonnegative(),
})

export type McpServerRecord = z.infer<typeof mcpServerRecordSchema>

export const mcpServerListSchema = z.array(mcpServerRecordSchema)

export function validateMcpServerConfig(raw: unknown) {
  return mcpServerConfigDtoSchema.safeParse(raw)
}

export function parseMcpServerList(raw: unknown): McpServerRecord[] {
  const parsed = mcpServerListSchema.safeParse(raw)
  return parsed.success ? parsed.data : []
}

export function toWireMcpConfig(record: McpServerRecord): McpServerConfigDto {
  const configValues: Record<string, string> = { ...record.configValues }
  if (record.pluginId) {
    configValues.pluginId = record.pluginId
  }

  return {
    name: record.name,
    transportType: record.transportType,
    endpointOrCommand: record.endpointOrCommand,
    configValues,
  }
}

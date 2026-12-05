import { integer, sqliteTable, text } from 'drizzle-orm/sqlite-core'

/**
 * 项目 = 用户自己选的一个本地文件夹。
 * `path` 唯一：同一个文件夹重复选择时直接打开已有记录，不会建出两个指向同一处的项目。
 */
export const projects = sqliteTable('projects', {
  id: text('id').primaryKey(),
  name: text('name').notNull(),
  path: text('path').notNull().unique(),
  createdAt: integer('created_at', { mode: 'timestamp_ms' }).notNull(),
  updatedAt: integer('updated_at', { mode: 'timestamp_ms' }).notNull(),
})

/**
 * 本机设置：`key` 是分组名（`@agent/platform` 的 `SETTINGS_GROUPS`），`value` 是 JSON。
 * 分组存而不是一组字段一列——新增一类配置是新增一个分组，不用改表。
 * 本地文件只有这台机器能读，所以偏好、以及将来的凭据都可以放这里。
 */
export const settings = sqliteTable('settings', {
  key: text('key').primaryKey(),
  value: text('value').notNull(),
  updatedAt: integer('updated_at', { mode: 'timestamp_ms' }).notNull(),
})

/**
 * 本地 MCP 工具配置表（后端不落库，仅在客户端本地持久化，发起对话时作为临时配置透传给后端）。
 */
export const mcpServers = sqliteTable('mcp_servers', {
  id: text('id').primaryKey(),
  name: text('name').notNull(),
  pluginId: text('plugin_id'),
  transportType: text('transport_type').notNull(),
  endpointOrCommand: text('endpoint_or_command').notNull(),
  configValuesJson: text('config_values_json').notNull(),
  enabled: integer('enabled', { mode: 'boolean' }).notNull().default(true),
  createdAt: integer('created_at', { mode: 'timestamp_ms' }).notNull(),
  updatedAt: integer('updated_at', { mode: 'timestamp_ms' }).notNull(),
})

/**
 * 本地自有工具插件清单表（文件落地在 userData/plugins/<id>，元数据与用户配置由 SQLite + Drizzle 管理）。
 */
export const toolPlugins = sqliteTable('tool_plugins', {
  id: text('id').primaryKey(),
  name: text('name').notNull(),
  version: text('version').notNull(),
  runtime: text('runtime').notNull(),
  installDir: text('install_dir').notNull(),
  manifestJson: text('manifest_json').notNull(),
  configJson: text('config_json').notNull(),
  enabled: integer('enabled', { mode: 'boolean' }).notNull().default(true),
  installedAt: integer('installed_at', { mode: 'timestamp_ms' }).notNull(),
  updatedAt: integer('updated_at', { mode: 'timestamp_ms' }).notNull(),
})

/**
 * 动态安装的扩展微应用表（文件落在 userData/apps/<id>/<version>/，支持原子升级与一键回滚）。
 */
export const remoteApps = sqliteTable('remote_apps', {
  id: text('id').primaryKey(),
  federationName: text('federation_name').notNull(),
  guid: text('guid').notNull(),
  name: text('name').notNull(),
  activeVersion: text('active_version').notNull(),
  previousVersion: text('previous_version'),
  installRoot: text('install_root').notNull(),
  manifestJson: text('manifest_json').notNull(),
  enabled: integer('enabled', { mode: 'boolean' }).notNull().default(true),
  installedAt: integer('installed_at', { mode: 'timestamp_ms' }).notNull(),
  updatedAt: integer('updated_at', { mode: 'timestamp_ms' }).notNull(),
})

export type ProjectRow = typeof projects.$inferSelect
export type SettingRow = typeof settings.$inferSelect
export type McpServerRow = typeof mcpServers.$inferSelect
export type ToolPluginRow = typeof toolPlugins.$inferSelect
export type RemoteAppRow = typeof remoteApps.$inferSelect

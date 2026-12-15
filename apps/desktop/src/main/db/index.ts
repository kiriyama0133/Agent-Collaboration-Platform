import { DatabaseSync } from 'node:sqlite'
import { join } from 'node:path'
import { app } from 'electron'
import { drizzle } from 'drizzle-orm/node-sqlite'

/**
 * 用 Electron 内置的 `node:sqlite`（Electron 44 → Node 24），不引 better-sqlite3：
 * 原生模块要为 Electron ABI 重新编译、打包时还要 unpack，换来的只是同一份 SQLite。
 */

/**
 * 建表语句与 `schema.ts` 必须同步。这里不用 drizzle-kit 的迁移文件：
 * 桌面端只有几张表，迁移链带来的路径与打包问题比收益大。
 *
 * 只放宿主自己固定要用的表。maf 的会话表与微应用的表都不在这里——它们各自
 * 持有 schema，落在 `<userData>/stores/<appId>.db`（见 `main/store.ts`）。
 */
const SCHEMA_SQL = `
CREATE TABLE IF NOT EXISTS projects (
  id TEXT PRIMARY KEY NOT NULL,
  name TEXT NOT NULL,
  path TEXT NOT NULL UNIQUE,
  created_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS settings (
  key TEXT PRIMARY KEY NOT NULL,
  value TEXT NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS mcp_servers (
  id TEXT PRIMARY KEY NOT NULL,
  name TEXT NOT NULL,
  plugin_id TEXT,
  transport_type TEXT NOT NULL,
  endpoint_or_command TEXT NOT NULL,
  config_values_json TEXT NOT NULL,
  enabled INTEGER NOT NULL DEFAULT 1,
  created_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS tool_plugins (
  id TEXT PRIMARY KEY NOT NULL,
  name TEXT NOT NULL,
  version TEXT NOT NULL,
  runtime TEXT NOT NULL,
  install_dir TEXT NOT NULL,
  manifest_json TEXT NOT NULL,
  config_json TEXT NOT NULL,
  enabled INTEGER NOT NULL DEFAULT 1,
  installed_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS remote_apps (
  id TEXT PRIMARY KEY NOT NULL,
  federation_name TEXT NOT NULL,
  guid TEXT NOT NULL,
  name TEXT NOT NULL,
  active_version TEXT NOT NULL,
  previous_version TEXT,
  active_dir TEXT,
  previous_dir TEXT,
  install_root TEXT NOT NULL,
  manifest_json TEXT NOT NULL,
  enabled INTEGER NOT NULL DEFAULT 1,
  installed_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);
`

function ensureRemoteAppColumns(sqlite: DatabaseSync): void {
  const cols = sqlite.prepare('PRAGMA table_info(remote_apps)').all() as Array<{ name?: string }>
  const names = new Set(cols.map((col) => col.name))
  if (!names.has('active_dir')) {
    sqlite.exec('ALTER TABLE remote_apps ADD COLUMN active_dir TEXT')
  }
  if (!names.has('previous_dir')) {
    sqlite.exec('ALTER TABLE remote_apps ADD COLUMN previous_dir TEXT')
  }
}

function createClient() {
  const sqlite = new DatabaseSync(join(app.getPath('userData'), 'agent.db'))

  // WAL：文件树读取与 agent 写入会并发命中同一份库
  sqlite.exec('PRAGMA journal_mode = WAL')
  sqlite.exec(SCHEMA_SQL)
  ensureRemoteAppColumns(sqlite)

  // 不传 schema：只有一张表，`db.select().from(projects)` 已经拿到完整类型，
  // 传 schema 只是为了 db.query.* 的关系查询，这里用不到
  return drizzle({ client: sqlite })
}

export type AppDatabase = ReturnType<typeof createClient>

export function openDatabase(): AppDatabase {
  return createClient()
}

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// 表结构归模块自己：库文件是本进程打开的，DDL 也由自己跑。全部幂等，初始化时执行一遍。
/// </summary>
internal static class StorageSchema
{
    public static string[] Ddl { get; } =
    [
        """
        CREATE TABLE IF NOT EXISTS conversations (
          id TEXT PRIMARY KEY NOT NULL,
          title TEXT NOT NULL,
          agent_id TEXT NOT NULL,
          user_id TEXT,
          tenant_id TEXT,
          model_id TEXT NOT NULL,
          last_sequence INTEGER NOT NULL DEFAULT 0,
          metadata_json TEXT NOT NULL DEFAULT '{}',
          status INTEGER NOT NULL DEFAULT 0,
          is_pinned INTEGER NOT NULL DEFAULT 0,
          created_at INTEGER NOT NULL,
          updated_at INTEGER NOT NULL
        )
        """,

        "CREATE INDEX IF NOT EXISTS ix_conversations_agent ON conversations (agent_id)",

        "CREATE INDEX IF NOT EXISTS ix_conversations_pin ON conversations (is_pinned DESC, updated_at DESC)",

        """
        CREATE TABLE IF NOT EXISTS conversation_items (
          id TEXT PRIMARY KEY NOT NULL,
          conversation_id TEXT NOT NULL,
          seq INTEGER NOT NULL,
          role TEXT NOT NULL,
          content_json TEXT NOT NULL,
          created_at INTEGER NOT NULL,
          input_tokens INTEGER,
          output_tokens INTEGER,
          cached_input_tokens INTEGER,
          reasoning_tokens INTEGER
        )
        """,

        "CREATE UNIQUE INDEX IF NOT EXISTS ix_conversation_items_seq ON conversation_items (conversation_id, seq)"
    ];
}

using Maf.Infrastructure.PersistenceLayer.Storage;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Native;

/// <summary>排障入口：日志、版本。前端把结果折叠在「诊断」里，比让用户翻 DevTools 现实。</summary>
[JSExport]
public static class Diagnostics
{
    public static string TakeLogs(string requestJson)
    {
        var request = Json.Deserialize<TakeLogsRequest>(requestJson);
        var entries = MafLog.Since(request?.Since ?? 0);

        return Json.Ok(new
        {
            version = MafHost.Version,
            // 库由本模块自己打开，路径跟着宿主给的 userData 走
            storage = SqliteStore.Path,
            lastSequence = entries.Count > 0 ? entries[^1].Seq : request?.Since ?? 0,
            entries
        });
    }
}

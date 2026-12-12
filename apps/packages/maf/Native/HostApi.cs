using Maf.Application.Agent;
using Maf.Infrastructure.PersistenceLayer.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Native;

/// <summary>
/// 模块生命周期。宿主加载模块后调 <c>init</c>（给出数据目录），
/// 某个窗口销毁时调 <c>release</c>。两件事都与业务无关，宿主不需要认识会话和回合。
/// </summary>
[JSExport]
public static class Host
{
    public static string Init(string contextJson)
    {
        try
        {
            var context = Json.Deserialize<HostContextEnvelope>(contextJson)?.Context;
            MafHost.Initialize(context?.DataDir ?? string.Empty);

            return Json.Ok(new { version = MafHost.Version, database = SqliteStore.Path });
        }
        catch (Exception exception)
        {
            MafLog.Write(LogLevel.Error, "Host", $"init failed: {exception.GetType().Name}: {exception.Message}", exception);

            var payload = ChatErrorTranslator.Translate(exception);
            return Json.Fail(payload.Code, payload.Message);
        }
    }

    public static string Release(string contextJson)
    {
        var connectionId = Json.Deserialize<HostContextEnvelope>(contextJson)?.Context?.ConnectionId;
        if (string.IsNullOrWhiteSpace(connectionId)) return Json.Ok(new { released = 0 });

        var released = Chat.ReleaseConnection(connectionId);

        if (MafHost.IsInitialized)
        {
            // 断连后前端工具声明不再有人回填，留着只会让下一轮拿到空结果
            MafHost.Services.GetRequiredService<IClientToolBroker>().Unregister(connectionId);
        }

        return Json.Ok(new { released });
    }
}

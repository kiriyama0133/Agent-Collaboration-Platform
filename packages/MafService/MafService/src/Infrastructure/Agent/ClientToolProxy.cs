using System.Text.Json;
using MafService.Application.Agent;
using Microsoft.Extensions.AI;

namespace MafService.Infrastructure.Agent;

/// <summary>
/// 前端工具在后端的替身：Schema 来自前端上报，调用转发回发起这一轮的连接。
/// 它自己不认识 OPFS，也不做任何文件操作——所有副作用都发生在浏览器里。
/// </summary>
internal sealed class ClientToolProxy : IClientTool
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    private readonly IClientToolBroker _broker;
    private readonly string _connectionId;

    public ClientToolProxy(IClientToolBroker broker, string connectionId, ClientToolDeclaration declaration)
    {
        _broker = broker;
        _connectionId = connectionId;
        Definition = AIFunctionFactory.CreateDeclaration(
            declaration.Name,
            declaration.Description,
            declaration.Parameters,
            returnJsonSchema: null);
    }

    // 放行条件由 broker 在注册时把关（名字字符集、描述长度、Schema 必须是 object），这里不再重复
    public AITool Definition { get; }

    public Task<ClientToolResult> InvokeAsync(
        string callId,
        IDictionary<string, object?>? arguments,
        CancellationToken cancellationToken)
    {
        JsonElement? payload = arguments is null || arguments.Count == 0
            ? null
            : JsonSerializer.SerializeToElement(arguments, WireOptions);

        return _broker.RequestAsync(_connectionId, callId, Definition.Name, payload, cancellationToken);
    }
}

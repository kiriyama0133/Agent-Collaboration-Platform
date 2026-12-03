using System.Text.Json;
using MafService.Application.Agent;
using Microsoft.Extensions.AI;

namespace MafService.Mcp.AlibabaBailian;

/// <summary>
/// 将百炼 / One Key MCP 远端工具包装为 <see cref="AIFunction"/> + <see cref="IChatTool"/>，
/// 直接无缝接入 <c>ChatTurnRunner</c> 的工具调用与 Trace 管线。
/// </summary>
internal sealed class BailianMcpTool : AIFunction, IChatTool, IDisposable
{
    private readonly BailianMcpClient _client;
    private readonly string _remoteToolName;
    private readonly bool _ownsClient;

    public BailianMcpTool(
        BailianMcpClient client,
        string exposedName,
        string remoteToolName,
        string description,
        JsonElement jsonSchema,
        bool ownsClient)
    {
        _client = client;
        _remoteToolName = remoteToolName;
        _ownsClient = ownsClient;
        Name = exposedName;
        Description = description;
        JsonSchema = jsonSchema;
    }

    public override string Name { get; }

    public override string Description { get; }

    public override JsonElement JsonSchema { get; }

    public AITool Definition => this;

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var pair in arguments)
        {
            dict[pair.Key] = pair.Value;
        }

        return await _client.CallToolAsync(_remoteToolName, dict, cancellationToken);
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }
}

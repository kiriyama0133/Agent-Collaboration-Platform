using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MafService.Mcp.AlibabaBailian;

internal sealed record RemoteMcpToolInfo(
    string Name,
    string Description,
    JsonElement InputSchema);

/// <summary>
/// 轻量级 MCP JSON-RPC 2.0 客户端，适配阿里 One Key MCP 与百炼通用工具集（Streamable HTTP / SSE 响应均可解析）。
/// </summary>
internal sealed class BailianMcpClient : IDisposable
{
    private static readonly JsonElement DefaultObjectSchema =
        JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone();

    private readonly HttpClient _httpClient;
    private readonly Uri _endpoint;
    private int _requestId;
    private string? _sessionId;
    private bool _initialized;

    public BailianMcpClient(string endpoint, string? apiKey, string? workspaceId)
    {
        _endpoint = new Uri(endpoint, UriKind.Absolute);
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(45)
        };

        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }

        if (!string.IsNullOrWhiteSpace(workspaceId))
        {
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-DashScope-WorkSpace", workspaceId.Trim());
        }
    }

    public async Task<IReadOnlyList<RemoteMcpToolInfo>> ListToolsAsync(CancellationToken cancellationToken)
    {
        await EnsureInitializedAsync(cancellationToken);

        var result = await SendRpcAsync("tools/list", new { }, cancellationToken);
        if (!result.TryGetProperty("tools", out var toolsElement) || toolsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<RemoteMcpToolInfo>();

        foreach (var item in toolsElement.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var description = item.TryGetProperty("description", out var d) ? d.GetString() ?? string.Empty : string.Empty;
            var schema = item.TryGetProperty("inputSchema", out var s) && s.ValueKind == JsonValueKind.Object
                ? s.Clone()
                : DefaultObjectSchema;

            list.Add(new RemoteMcpToolInfo(name, description, schema));
        }

        return list;
    }

    public async Task<string> CallToolAsync(
        string toolName,
        IDictionary<string, object?>? arguments,
        CancellationToken cancellationToken)
    {
        await EnsureInitializedAsync(cancellationToken);

        var payload = new
        {
            name = toolName,
            arguments = arguments ?? new Dictionary<string, object?>()
        };

        var result = await SendRpcAsync("tools/call", payload, cancellationToken);
        return ExtractToolText(result);
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return;
        }

        await SendRpcAsync(
            "initialize",
            new
            {
                protocolVersion = "2024-11-05",
                capabilities = new { },
                clientInfo = new { name = "MafService.Mcp.AlibabaBailian", version = "1.0.0" }
            },
            cancellationToken);

        _initialized = true;
    }

    private async Task<JsonElement> SendRpcAsync(string method, object parameters, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _requestId);
        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            method,
            @params = parameters
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(_sessionId))
        {
            request.Headers.TryAddWithoutValidation("Mcp-Session-Id", _sessionId);
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        if (response.Headers.TryGetValues("Mcp-Session-Id", out var sessionValues))
        {
            _sessionId = sessionValues.FirstOrDefault() ?? _sessionId;
        }

        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        var jsonText = UnwrapSseIfNeeded(raw);

        using var doc = JsonDocument.Parse(jsonText);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var errorElement))
        {
            var message = errorElement.TryGetProperty("message", out var msg) ? msg.GetString() : errorElement.GetRawText();
            throw new InvalidOperationException($"MCP RPC '{method}' failed: {message}");
        }

        return root.TryGetProperty("result", out var resultElement)
            ? resultElement.Clone()
            : DefaultObjectSchema;
    }

    private static string UnwrapSseIfNeeded(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith('{'))
        {
            return trimmed;
        }

        // 兼容 SSE 格式：提取最后一条 data: {...} 载荷
        string? lastData = null;
        foreach (var line in trimmed.Split('\n'))
        {
            var clean = line.Trim();
            if (clean.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var data = clean[5..].Trim();
                if (data.StartsWith('{'))
                {
                    lastData = data;
                }
            }
        }

        return lastData ?? trimmed;
    }

    private static string ExtractToolText(JsonElement result)
    {
        if (result.TryGetProperty("content", out var contentElement) && contentElement.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var part in contentElement.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
                {
                    if (sb.Length > 0)
                    {
                        sb.AppendLine();
                    }

                    sb.Append(textProp.GetString());
                }
                else
                {
                    if (sb.Length > 0)
                    {
                        sb.AppendLine();
                    }

                    sb.Append(part.GetRawText());
                }
            }

            if (sb.Length > 0)
            {
                return sb.ToString();
            }
        }

        return result.GetRawText();
    }

    public void Dispose()
        => _httpClient.Dispose();
}

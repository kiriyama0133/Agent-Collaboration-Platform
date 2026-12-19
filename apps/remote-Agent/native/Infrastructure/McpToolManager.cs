using System.Text.Json;
using System.Text.RegularExpressions;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;

namespace Maf.Agent.Application
{
    public sealed record McpServerConfig(
        string Id,
        string Name,
        string Transport,
        string? Command = null,
        IReadOnlyList<string>? Args = null,
        IReadOnlyDictionary<string, string>? Env = null,
        string? Endpoint = null,
        IReadOnlyDictionary<string, string>? Headers = null,
        bool Enabled = true);

    public sealed record McpServerStatusDto(
        string Id,
        string Name,
        string Transport,
        string? Command,
        IReadOnlyList<string> Args,
        IReadOnlyDictionary<string, string> Env,
        string? Endpoint,
        IReadOnlyDictionary<string, string> Headers,
        bool Enabled,
        string Status,
        int ToolCount,
        IReadOnlyList<string> ToolNames,
        string? LastError);

    public sealed record McpServerGuidance(string ServerName, string Instructions);

    public interface IMcpToolProvider
    {
        Task<IReadOnlyList<AIFunction>> ResolveToolsAsync(CancellationToken cancellationToken = default);
        IReadOnlyList<McpServerGuidance> GetActiveServerInstructions() => [];
    }
}

namespace Maf.Agent.Infrastructure
{
    /// <summary>
    /// 微应用原生 MCP 服务管理器：配置持久化在当前微应用专属 SQLite，生命周期随微应用隔离管理。
    /// </summary>
    public sealed partial class McpToolManager : IMcpToolProvider, IAsyncDisposable
    {
        public const string BuiltinWebMcpServerId = "builtin-webmcp-devtools";
        private const string SettingKey = "mcp_servers";
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(60);
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        internal static readonly IReadOnlyList<string> DefaultWebMcpArgs =
        [
            "-y",
            "chrome-devtools-mcp@latest",
            "--categoryExperimentalWebmcp",
            "--categoryExperimentalThirdParty",
            "--chrome-arg=--enable-features=WebMCP",
            "--no-usage-statistics"
        ];

        internal static McpServerConfig CreateDefaultWebMcpServer() => new(
            Id: BuiltinWebMcpServerId,
            Name: "WebMCP DevTools",
            Transport: "stdio",
            Command: "npx",
            Args: DefaultWebMcpArgs,
            Env: new Dictionary<string, string>(StringComparer.Ordinal),
            Endpoint: null,
            Headers: null,
            Enabled: true);

        private readonly ISessionStore? _store;
        private readonly ILogger<McpToolManager> _logger;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly List<McpServerConfig> _configs = [];
        private readonly Dictionary<string, ConnectedSession> _sessions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

        public McpToolManager(ISessionStore? store, ILogger<McpToolManager> logger)
        {
            _store = store;
            _logger = logger;
            LoadFromStore();
        }

        public IReadOnlyList<McpServerStatusDto> ListServers()
        {
            _gate.Wait();
            try
            {
                return _configs.Select(ToStatusUnlocked).ToList();
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<McpServerStatusDto> UpsertAsync(McpServerConfig raw, CancellationToken cancellationToken = default)
        {
            var normalized = ValidateAndNormalize(raw);
            await _gate.WaitAsync(cancellationToken);
            try
            {
                var idx = _configs.FindIndex(item => string.Equals(item.Id, normalized.Id, StringComparison.Ordinal));
                if (idx >= 0) _configs[idx] = normalized;
                else _configs.Add(normalized);

                PersistUnlocked();
                await DisconnectUnlockedAsync(normalized.Id);
                _errors.Remove(normalized.Id);

                if (normalized.Enabled)
                {
                    await EnsureConnectedUnlockedAsync(normalized, cancellationToken);
                }

                return ToStatusUnlocked(normalized);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<McpServerStatusDto?> SetEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            await _gate.WaitAsync(cancellationToken);
            try
            {
                var idx = _configs.FindIndex(item => string.Equals(item.Id, id.Trim(), StringComparison.Ordinal));
                if (idx < 0) return null;

                var updated = _configs[idx] with { Enabled = enabled };
                _configs[idx] = updated;
                PersistUnlocked();
                _errors.Remove(updated.Id);

                if (!enabled)
                {
                    await DisconnectUnlockedAsync(updated.Id);
                }
                else
                {
                    await EnsureConnectedUnlockedAsync(updated, cancellationToken);
                }

                return ToStatusUnlocked(updated);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            await _gate.WaitAsync(cancellationToken);
            try
            {
                var removed = _configs.RemoveAll(item => string.Equals(item.Id, id.Trim(), StringComparison.Ordinal)) > 0;
                if (!removed) return false;

                PersistUnlocked();
                _errors.Remove(id.Trim());
                await DisconnectUnlockedAsync(id.Trim());
                return true;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<IReadOnlyList<AIFunction>> ResolveToolsAsync(CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                var result = new List<AIFunction>();
                var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var config in _configs)
                {
                    if (!config.Enabled) continue;
                    ConnectedSession? session;
                    try
                    {
                        session = await EnsureConnectedUnlockedAsync(config, cancellationToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _errors[config.Id] = ex.Message;
                        _logger.LogWarning(ex, "MCP server {Name} ({Id}) connection failed unexpectedly", config.Name, config.Id);
                        continue;
                    }
                    if (session is null) continue;

                    var prefix = SanitizeToolPrefix(config.Name);
                    foreach (var tool in session.Tools)
                    {
                        var candidateName = seenNames.Add(tool.Name)
                            ? tool.Name
                            : $"{prefix}_{tool.Name}";
                        seenNames.Add(candidateName);
                        result.Add(string.Equals(candidateName, tool.Name, StringComparison.Ordinal)
                            ? tool
                            : tool.WithName(candidateName));
                    }
                }

                return result;
            }
            finally
            {
                _gate.Release();
            }
        }

        public IReadOnlyList<McpServerGuidance> GetActiveServerInstructions()
        {
            _gate.Wait();
            try
            {
                var list = new List<McpServerGuidance>();
                foreach (var config in _configs)
                {
                    if (!config.Enabled) continue;
                    if (_sessions.TryGetValue(config.Id, out var session)
                        && !string.IsNullOrWhiteSpace(session.Client.ServerInstructions))
                    {
                        list.Add(new McpServerGuidance(config.Name, session.Client.ServerInstructions!));
                    }
                }
                return list;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _gate.WaitAsync();
            try
            {
                foreach (var id in _sessions.Keys.ToList())
                {
                    await DisconnectUnlockedAsync(id);
                }
            }
            finally
            {
                _gate.Release();
                _gate.Dispose();
            }
        }

        private void LoadFromStore()
        {
            if (_store is null) return;

            var raw = _store.ReadSetting(SettingKey);
            if (raw is null)
            {
                _configs.Add(CreateDefaultWebMcpServer());
                PersistUnlocked();
                return;
            }

            if (string.IsNullOrWhiteSpace(raw)) return;
            try
            {
                var parsed = JsonSerializer.Deserialize<List<McpServerConfig>>(raw, JsonOptions);
                if (parsed is { Count: > 0 })
                {
                    var migrated = false;
                    foreach (var item in parsed.Where(c => !string.IsNullOrWhiteSpace(c.Id) && !string.IsNullOrWhiteSpace(c.Name)))
                    {
                        if (string.Equals(item.Id, BuiltinWebMcpServerId, StringComparison.Ordinal)
                            && item.Args is not null
                            && item.Args.Any(a => a.Contains("@mcp-b/chrome-devtools-mcp", StringComparison.OrdinalIgnoreCase)))
                        {
                            _configs.Add(item with { Args = DefaultWebMcpArgs });
                            migrated = true;
                        }
                        else
                        {
                            _configs.Add(item);
                        }
                    }

                    if (migrated) PersistUnlocked();
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Failed to deserialize persisted MCP server settings");
            }
        }

        private void PersistUnlocked()
        {
            _store?.WriteSetting(SettingKey, JsonSerializer.Serialize(_configs, JsonOptions));
        }

        private static McpServerConfig ValidateAndNormalize(McpServerConfig input)
        {
            var id = string.IsNullOrWhiteSpace(input.Id) ? Guid.NewGuid().ToString("N") : input.Id.Trim();
            var name = (input.Name ?? string.Empty).Trim();
            if (name.Length == 0) throw new InputValidationException("MCP 服务名称不能为空");

            var transport = (input.Transport ?? "stdio").Trim().ToLowerInvariant();
            if (transport is "sse" or "streamable-http")
            {
                // 保留精确传输模式或归并为 http
            }
            else if (transport is not ("stdio" or "http"))
            {
                throw new InputValidationException($"不支持的 MCP 传输方式: {input.Transport}");
            }

            if (transport == "stdio")
            {
                var command = (input.Command ?? string.Empty).Trim();
                if (command.Length == 0) throw new InputValidationException("Stdio MCP 服务必须填写启动命令 (command)");
                var args = (input.Args ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
                var env = CleanDictionary(input.Env);
                return new McpServerConfig(id, name, "stdio", Command: command, Args: args, Env: env, Endpoint: null, Headers: null, Enabled: input.Enabled);
            }

            var endpoint = (input.Endpoint ?? string.Empty).Trim();
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InputValidationException("HTTP/SSE MCP 服务必须填写合法的 http:// 或 https:// 地址");
            }

            return new McpServerConfig(
                id,
                name,
                transport,
                Command: null,
                Args: null,
                Env: null,
                Endpoint: uri.ToString(),
                Headers: CleanDictionary(input.Headers),
                Enabled: input.Enabled);
        }

        private static Dictionary<string, string> CleanDictionary(IReadOnlyDictionary<string, string>? raw)
        {
            var clean = new Dictionary<string, string>(StringComparer.Ordinal);
            if (raw is null) return clean;
            foreach (var (k, v) in raw)
            {
                if (!string.IsNullOrWhiteSpace(k) && v is not null)
                {
                    clean[k.Trim()] = v.Trim();
                }
            }
            return clean;
        }

        private async Task<ConnectedSession?> EnsureConnectedUnlockedAsync(
            McpServerConfig config,
            CancellationToken cancellationToken)
        {
            if (_sessions.TryGetValue(config.Id, out var existing))
            {
                return existing;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(ConnectTimeout);

            IClientTransport? transport = null;
            McpClient? client = null;
            try
            {
                transport = CreateTransport(config);
                client = await McpClient.CreateAsync(transport, cancellationToken: cts.Token);
                var tools = await client.ListToolsAsync(cancellationToken: cts.Token);

                var session = new ConnectedSession(client, transport, tools.ToList());
                _sessions[config.Id] = session;
                _errors.Remove(config.Id);
                return session;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to connect MCP server {ServerName} ({ServerId})", config.Name, config.Id);
                _errors[config.Id] = ex.Message;
                if (client is not null) await SafeDisposeAsync(client);
                if (transport is IAsyncDisposable asyncTransport) await SafeDisposeAsync(asyncTransport);
                return null;
            }
        }

        private static IClientTransport CreateTransport(McpServerConfig config)
        {
            if (string.Equals(config.Transport, "stdio", StringComparison.OrdinalIgnoreCase))
            {
                var env = config.Env is { Count: > 0 }
                    ? config.Env.ToDictionary(kv => kv.Key, kv => (string?)kv.Value, StringComparer.Ordinal)
                    : null;
                var (command, arguments) = ResolveStdioCommand(config.Command!, config.Args, OperatingSystem.IsWindows());

                return new StdioClientTransport(new StdioClientTransportOptions
                {
                    Name = config.Name,
                    Command = command,
                    Arguments = arguments,
                    EnvironmentVariables = env
                });
            }

            var mode = config.Transport.ToLowerInvariant() switch
            {
                "sse" => HttpTransportMode.Sse,
                "streamable-http" => HttpTransportMode.StreamableHttp,
                _ => HttpTransportMode.AutoDetect
            };

            return new HttpClientTransport(new HttpClientTransportOptions
            {
                Name = config.Name,
                Endpoint = new Uri(config.Endpoint!),
                TransportMode = mode,
                ConnectionTimeout = ConnectTimeout,
                AdditionalHeaders = config.Headers is { Count: > 0 }
                    ? new Dictionary<string, string>(config.Headers, StringComparer.Ordinal)
                    : null
            });
        }

        public static (string Command, List<string> Arguments) ResolveStdioCommand(
            string command,
            IReadOnlyList<string>? args,
            bool isWindows)
        {
            var trimmed = command.Trim();
            var argList = args?.ToList() ?? [];
            if (!isWindows)
            {
                return (trimmed, argList);
            }

            var ext = Path.GetExtension(trimmed);
            var needsCmdWrapper = ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)
                || (ext.Length == 0 && IsWindowsCmdScriptOnPath(trimmed));

            return needsCmdWrapper
                ? ("cmd.exe", ["/d", "/c", trimmed, .. argList])
                : (trimmed, argList);
        }

        private static bool IsWindowsCmdScriptOnPath(string commandName)
        {
            if (commandName.IndexOfAny(['/', '\\']) >= 0)
            {
                if (File.Exists(commandName + ".exe")) return false;
                return File.Exists(commandName + ".cmd") || File.Exists(commandName + ".bat");
            }

            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (File.Exists(Path.Combine(dir, commandName + ".exe"))) return false;
                    if (File.Exists(Path.Combine(dir, commandName + ".cmd")) || File.Exists(Path.Combine(dir, commandName + ".bat")))
                    {
                        return true;
                    }
                }
            }

            return commandName.Equals("npx", StringComparison.OrdinalIgnoreCase)
                || commandName.Equals("npm", StringComparison.OrdinalIgnoreCase)
                || commandName.Equals("pnpm", StringComparison.OrdinalIgnoreCase)
                || commandName.Equals("pnpx", StringComparison.OrdinalIgnoreCase)
                || commandName.Equals("yarn", StringComparison.OrdinalIgnoreCase);
        }

        private async Task DisconnectUnlockedAsync(string id)
        {
            if (!_sessions.Remove(id, out var session)) return;
            await SafeDisposeAsync(session.Client);
            if (session.Transport is IAsyncDisposable asyncTransport)
            {
                await SafeDisposeAsync(asyncTransport);
            }
        }

        private static async Task SafeDisposeAsync(IAsyncDisposable disposable)
        {
            try
            {
                await disposable.DisposeAsync();
            }
            catch
            {
                // 忽略关闭子进程或断开 HTTP 时的清理异常
            }
        }

        private McpServerStatusDto ToStatusUnlocked(McpServerConfig config)
        {
            var hasSession = _sessions.TryGetValue(config.Id, out var session);
            var hasError = _errors.TryGetValue(config.Id, out var error);
            var status = !config.Enabled
                ? "disabled"
                : hasSession
                    ? "connected"
                    : hasError
                        ? "error"
                        : "idle";
            var toolNames = hasSession ? session!.Tools.Select(t => t.Name).ToList() : [];

            return new McpServerStatusDto(
                config.Id,
                config.Name,
                config.Transport,
                config.Command,
                config.Args ?? [],
                config.Env ?? new Dictionary<string, string>(),
                config.Endpoint,
                config.Headers ?? new Dictionary<string, string>(),
                config.Enabled,
                status,
                toolNames.Count,
                toolNames,
                hasError ? error : null);
        }

        private static string SanitizeToolPrefix(string name)
        {
            var cleaned = NonIdentChars().Replace(name.Trim().ToLowerInvariant(), "_").Trim('_');
            return cleaned.Length == 0 ? "mcp" : cleaned;
        }

        [GeneratedRegex("[^a-z0-9_]+")]
        private static partial Regex NonIdentChars();

        private sealed record ConnectedSession(
            McpClient Client,
            IClientTransport Transport,
            IReadOnlyList<McpClientTool> Tools);
    }
}

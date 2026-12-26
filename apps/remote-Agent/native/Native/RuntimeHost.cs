using System.ClientModel;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.RegularExpressions;
using Maf.Agent.Application;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Services;
using Maf.Agent.Domain;
using Maf.Agent.Infrastructure;
using Maf.Agent.Infrastructure.Workflows.Maf;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Native;

public sealed record ErrorPayload(string Code, string Message);

internal static class Json
{
    public static readonly JsonSerializerOptions ReadOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new(JsonSerializerDefaults.Web);

    public static T? Deserialize<T>(string? raw)
        => string.IsNullOrWhiteSpace(raw) ? default : JsonSerializer.Deserialize<T>(raw, ReadOptions);

    public static string Ok(object? value)
        => JsonSerializer.Serialize(new OkEnvelope(true, value), WriteOptions);

    public static string Fail(string code, string message)
        => JsonSerializer.Serialize(new FailEnvelope(false, new ErrorPayload(code, message)), WriteOptions);

    private sealed record OkEnvelope(bool Ok, object? Value);
    private sealed record FailEnvelope(bool Ok, ErrorPayload Error);
}

internal static class RingLog
{
    private const int Capacity = 500;
    private static readonly ConcurrentQueue<Entry> Entries = new();
    private static long _seq;

    public static ILogger<T> CreateLogger<T>() => new Logger<T>();

    public static void Write(LogLevel level, string category, string message, Exception? ex = null)
    {
        var id = Interlocked.Increment(ref _seq);
        Entries.Enqueue(new Entry(id, DateTimeOffset.UtcNow, level.ToString(), category, message, ex?.Message));
        while (Entries.Count > Capacity && Entries.TryDequeue(out _)) { }
    }

    public static IReadOnlyList<Entry> Since(long seq) => Entries.Where(e => e.Seq > seq).ToList();

    internal sealed record Entry(long Seq, DateTimeOffset At, string Level, string Category, string Message, string? Error);

    private sealed class Logger<T> : ILogger<T>
    {
        private readonly string _category = typeof(T).Name;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Write(logLevel, _category, formatter(state, exception), exception);
        }
    }
}

public static partial class ErrorTranslator
{
    public static ErrorPayload Translate(Exception exception)
    {
        var ex = Unwrap(exception);
        var text = ex.Message;
        var status = StatusOf(ex, text);

        if (ex is NotFoundException) return new("not_found", text);
        if (ex is AiProviderNotConfiguredException) return new("ai_not_configured", text);
        if (ex is SearchNotConfiguredException) return new("search_not_configured", text);
        if (ex is InputValidationException or DomainException) return new("invalid_input", text);

        if (ContainsAny(text, "insufficient_balance", "insufficient balance", "insufficient_quota", "exceeded your current quota") || status == 402)
            return new("ai_insufficient_balance", "模型服务账户余额不足，请充值或更换 API Key");
        if (ContainsAny(text, "rate_limit", "rate limit", "too many requests") || status == 429)
            return new("ai_rate_limited", "请求过于频繁或已达配额上限，请稍后再试");
        if (ContainsAny(text, "invalid api key", "incorrect api key", "invalid_api_key", "unauthorized") || status == 401)
            return new("ai_invalid_api_key", "API Key 无效或已失效，请在设置里重新填写");
        if (status == 403)
            return new("ai_forbidden", "该 API Key 无权访问所选模型");
        if (ContainsAny(text, "model_not_found", "no such model", "unknown model", "does not exist") || status == 404)
            return new("ai_model_not_found", "模型不存在或接口地址不正确，请检查模型 ID 与 Base URL");
        if (ContainsAny(text, "context_length_exceeded", "maximum context length"))
            return new("ai_context_too_long", "对话已超出模型上下文上限，请新建会话继续");
        if (ContainsAny(text, "invalid_request_error") || status == 400)
            return new("ai_bad_request", "模型服务拒绝了本次请求，请检查模型设置或输入内容");
        if (status is 408 or 504 || ex is TimeoutException or TaskCanceledException)
            return new("ai_timeout", "模型服务响应超时，请稍后重试");
        if (ex is DbException)
            return new("database_error", "本地数据库读写失败，请稍后重试");
        if (ex is HttpRequestException or SocketException)
            return new("network_unreachable", "无法连接模型服务，请检查网络与 Base URL");

        return new("unknown", "服务暂时不可用，请稍后重试");
    }

    private static Exception Unwrap(Exception ex)
        => ex is AggregateException { InnerExceptions.Count: 1, InnerException: { } inner } ? Unwrap(inner) : ex;

    private static int? StatusOf(Exception ex, string text)
    {
        if (ex is ClientResultException clientResult) return clientResult.Status;
        var match = HttpStatusPattern().Match(text);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static bool ContainsAny(string text, params string[] keywords)
        => keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"HTTP\s+(\d{3})", RegexOptions.IgnoreCase)]
    private static partial Regex HttpStatusPattern();
}

/// <summary>Agent 模块进程内单例组合根。</summary>
internal static class RuntimeHost
{
    private static readonly Lock Gate = new();
    private static RuntimeServices? _current;

    public static bool IsInitialized => _current is not null;

    public static RuntimeServices Current
        => _current ?? throw new InvalidOperationException("Maf.Agent 尚未初始化，请先调用 Host.init");

    public static string Version => typeof(RuntimeHost).Assembly.GetName().Version?.ToString() ?? "1.0.0";

    public static RuntimeServices Initialize(string dataDir)
    {
        lock (Gate)
        {
            if (_current is not null) return _current;

            PreloadManagedAssemblies();

            var store = new SqliteSessionStore();
            store.Initialize(dataDir);

            var aiSettings = new AiSettings(store);
            var summaryAiSettings = new SummaryAiSettings(store);
            var searchSettings = new SearchSettings(store);
            var searchClient = new HttpSearchClient(searchSettings);
            var clientProvider = new AiClientProvider();
            var broker = new ClientToolBroker(RingLog.CreateLogger<ClientToolBroker>());
            var mcp = new McpToolManager(store, RingLog.CreateLogger<McpToolManager>());
            IAgentTool[] serverTools = [new GetCurrentTimeTool(), new WebSearchTool(searchClient, searchSettings)];

            IConversationSummaryRepository summaryRepository = new SqliteConversationSummaryRepository(store);
            var sessions = new SessionService(store, aiSettings, DataUrlAttachmentCodec.ExtractFromContentJson, summaryRepository);
            ITokenEstimator tokenEstimator = new HeuristicTokenEstimator();
            var defaultTrimmer = new SlidingGroupContextTrimmer(tokenEstimator);
            var interviewTrimmer = new InterviewContextTrimmer(defaultTrimmer, maxTrailingMessages: 4);
            IConversationSummarizer conversationSummarizer = new MafConversationSummarizer(
                clientProvider,
                aiSettings,
                summaryAiSettings,
                tokenEstimator,
                RingLog.CreateLogger<MafConversationSummarizer>());
            var contextManager = new ConversationContextManager(
                store,
                summaryRepository,
                conversationSummarizer,
                RingLog.CreateLogger<ConversationContextManager>(),
                DataUrlAttachmentCodec.ExtractFromContentJson);
            ILlmStructuredOutputParser outputParser = new LlmStructuredOutputParser();
            IStudyStateRepository studyStateRepo = new SessionStudyStateRepository(store);
            IInterviewStateRepository interviewStateRepo = new SessionInterviewStateRepository(store);
            ILearningStateTransitionService studyTransitions = new LearningStateTransitionService();
            var planValidator = new PlanProposalValidator();
            var curriculumValidator = new CurriculumValidator();
            var interviewValidator = new InterviewValidator();
            IMafExecutorAdapter executorAdapter = new MafExecutorAdapter();
            IAgentWorkflowStrategy[] workflows =
            [
                new DirectAgentWorkflowStrategy(),
                new AgentPlanWorkflow(outputParser, planValidator, executorAdapter),
                new AgentStudyWorkflow(studyStateRepo, outputParser, studyTransitions, curriculumValidator, executorAdapter),
                new AgentInterviewWorkflow(interviewStateRepo, interviewTrimmer, outputParser, interviewValidator, executorAdapter)
            ];
            var runtimeFactory = new MafTurnRuntimeFactory(
                clientProvider,
                aiSettings,
                serverTools,
                broker,
                defaultTrimmer,
                tokenEstimator,
                RingLog.CreateLogger<MafTurnRuntimeFactory>(),
                mcp);
            var runner = new AgentTurnRunner(
                store,
                runtimeFactory,
                defaultTrimmer,
                workflows,
                writer => new ChannelChatEventPublisher(writer),
                RingLog.CreateLogger<AgentTurnRunner>(),
                contextManager);

            _current = new RuntimeServices(
                store,
                aiSettings,
                summaryAiSettings,
                searchSettings,
                broker,
                mcp,
                sessions,
                studyStateRepo,
                interviewStateRepo,
                summaryRepository,
                runner);
            return _current;
        }
    }

    private static void PreloadManagedAssemblies()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var directory = Path.GetDirectoryName(assembly.Location);
        if (string.IsNullOrEmpty(directory)) return;

        var alc = AssemblyLoadContext.GetLoadContext(assembly) ?? AssemblyLoadContext.Default;
        var loadedNames = alc.Assemblies
            .Select(a => a.GetName().Name)
            .Where(n => !string.IsNullOrEmpty(n))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(directory, "*.dll"))
        {
            var simpleName = Path.GetFileNameWithoutExtension(path);
            if (loadedNames.Contains(simpleName)) continue;
            if (simpleName.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)) continue;
            if (simpleName.StartsWith("Microsoft.JavaScript.NodeApi", StringComparison.OrdinalIgnoreCase)) continue;

            try
            {
                alc.LoadFromAssemblyPath(path);
                loadedNames.Add(simpleName);
            }
            catch (BadImageFormatException) { }
            catch (FileLoadException) { }
        }
    }
}

internal sealed record RuntimeServices(
    SqliteSessionStore Store,
    AiSettings AiSettings,
    SummaryAiSettings SummaryAiSettings,
    SearchSettings SearchSettings,
    ClientToolBroker ToolBroker,
    McpToolManager Mcp,
    SessionService Sessions,
    IStudyStateRepository StudyStates,
    IInterviewStateRepository InterviewStates,
    IConversationSummaryRepository SummaryRepository,
    AgentTurnRunner Runner);

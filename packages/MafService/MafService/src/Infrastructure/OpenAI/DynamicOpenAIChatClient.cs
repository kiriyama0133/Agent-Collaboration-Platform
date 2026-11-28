using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Contracts.OpenAI;
using MafService.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MafService.Infrastructure.OpenAI;

/// <summary>
/// Hot-swappable <see cref="IDynamicChatClient"/> backed by <see cref="IAPIProviderFactory"/>.
/// Also automatically persists DevUI / MAF conversation turns into PostgreSQL (<c>Conversations</c> and <c>ConversationItems</c> JSONB).
/// </summary>
public sealed class DynamicOpenAIChatClient : IDynamicChatClient
{
    private readonly IAPIProviderFactory _providerFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DynamicOpenAIChatClient> _logger;
    private readonly Lock _lock = new();
    private CustomOpenAIConfig _currentConfig;
    private IChatClient _innerClient;

    public DynamicOpenAIChatClient(
        IAPIProviderFactory providerFactory,
        IConfiguration configuration,
        IServiceScopeFactory scopeFactory,
        ILogger<DynamicOpenAIChatClient> logger)
    {
        _providerFactory = providerFactory ?? throw new ArgumentNullException(nameof(providerFactory));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _currentConfig = new CustomOpenAIConfig
        {
            Endpoint = configuration["OpenAI:Endpoint"] ?? "https://api.openai.com/v1",
            ApiKey = configuration["OpenAI:ApiKey"] ?? "sk-dev-placeholder",
            ModelId = configuration["OpenAI:ModelId"] ?? "gpt-4o-mini"
        };

        _innerClient = _providerFactory.CreateCustomOpenAICompatibleClient(_currentConfig);
    }

    public CustomOpenAIConfig CurrentConfig
    {
        get
        {
            lock (_lock)
            {
                return _currentConfig;
            }
        }
    }

    public void UpdateConfig(CustomOpenAIConfig newConfig)
    {
        ArgumentNullException.ThrowIfNull(newConfig);

        var newClient = _providerFactory.CreateCustomOpenAICompatibleClient(newConfig);

        lock (_lock)
        {
            _currentConfig = newConfig;
            _innerClient = newClient;
        }
    }

    private IChatClient ActiveClient
    {
        get
        {
            lock (_lock)
            {
                return _innerClient;
            }
        }
    }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var messageList = messages as IList<ChatMessage> ?? messages.ToList();
        var response = await ActiveClient.GetResponseAsync(messageList, options, cancellationToken);

        await TryPersistChatTurnAsync(
            messageList,
            response.Text ?? string.Empty,
            options,
            cancellationToken);

        return response;
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var messageList = messages as IList<ChatMessage> ?? messages.ToList();
        var assistantTextBuilder = new StringBuilder();

        await foreach (var update in ActiveClient.GetStreamingResponseAsync(messageList, options, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                assistantTextBuilder.Append(update.Text);
            }

            yield return update;
        }

        await TryPersistChatTurnAsync(
            messageList,
            assistantTextBuilder.ToString(),
            options,
            cancellationToken);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => ActiveClient.GetService(serviceType, serviceKey);

    public void Dispose()
    {
        lock (_lock)
        {
            _innerClient.Dispose();
        }
    }

    private async Task TryPersistChatTurnAsync(
        IList<ChatMessage> inputMessages,
        string assistantText,
        ChatOptions? options,
        CancellationToken cancellationToken)
    {
        try
        {
            var lastUserMessage = inputMessages.LastOrDefault(m => m.Role == ChatRole.User);
            if (lastUserMessage == null && string.IsNullOrWhiteSpace(assistantText))
            {
                return;
            }

            Guid conversationId = ResolveDeterministicConversationId(inputMessages, options);
            var activeConfig = CurrentConfig;
            string firstUserPreview = inputMessages.FirstOrDefault(m => m.Role == ChatRole.User)?.Text ?? "DevUI Session";
            string title = firstUserPreview.Length > 60 ? string.Concat(firstUserPreview.AsSpan(0, 60), "...") : firstUserPreview;

            using var scope = _scopeFactory.CreateScope();
            var entityFactory = scope.ServiceProvider.GetRequiredService<IEntityFactory>();
            var conversationRepo = scope.ServiceProvider.GetRequiredService<IConversationRepository>();
            var itemRepo = scope.ServiceProvider.GetRequiredService<IConversationItemRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var conversation = await conversationRepo.GetAsync(conversationId, cancellationToken);
            if (conversation == null)
            {
                conversation = entityFactory.NewConversation(
                    title,
                    "maf-assistant",
                    activeConfig.ModelId,
                    null,
                    null,
                    JsonSerializer.Serialize(new { endpoint = activeConfig.Endpoint, source = "devui" }),
                    conversationId);

                await conversationRepo.AddAsync(conversation, cancellationToken);
            }
            else
            {
                conversation.SwitchModel(activeConfig.ModelId);
                await conversationRepo.UpdateAsync(conversation, cancellationToken);
            }

            if (lastUserMessage != null)
            {
                int userSeq = conversation.NextSequence();
                string userJson = JsonSerializer.Serialize(new
                {
                    type = "message",
                    role = "user",
                    text = lastUserMessage.Text ?? string.Empty,
                    contents = lastUserMessage.Contents.Select(c => new { kind = c.GetType().Name, text = (c as TextContent)?.Text })
                });

                var userItem = entityFactory.NewConversationItem(conversation.Id, userSeq, "user", userJson);
                await itemRepo.AddAsync(userItem, cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(assistantText))
            {
                int assistantSeq = conversation.NextSequence();
                string assistantJson = JsonSerializer.Serialize(new
                {
                    type = "message",
                    role = "assistant",
                    model = activeConfig.ModelId,
                    text = assistantText
                });

                var assistantItem = entityFactory.NewConversationItem(conversation.Id, assistantSeq, "assistant", assistantJson);
                await itemRepo.AddAsync(assistantItem, cancellationToken);
            }

            await unitOfWork.SaveAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist DevUI chat turn to PostgreSQL Conversations/ConversationItems.");
        }
    }

    private static Guid ResolveDeterministicConversationId(IList<ChatMessage> messages, ChatOptions? options)
    {
        if (!string.IsNullOrWhiteSpace(options?.ConversationId))
        {
            if (Guid.TryParse(options.ConversationId, out var parsedGuid))
            {
                return parsedGuid;
            }

            return DeterministicGuidFromString(options.ConversationId);
        }

        // Derive a stable Guid from the first user message in the thread so multi-turn DevUI chats group under one ConversationId
        var firstUserMsg = messages.FirstOrDefault(m => m.Role == ChatRole.User)?.Text;
        if (!string.IsNullOrWhiteSpace(firstUserMsg))
        {
            return DeterministicGuidFromString($"devui-thread:{firstUserMsg}");
        }

        return Guid.NewGuid();
    }

    private static Guid DeterministicGuidFromString(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        Span<byte> guidBytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(guidBytes);
        return new Guid(guidBytes);
    }
}

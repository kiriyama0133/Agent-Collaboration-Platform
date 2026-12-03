using FluentValidation;
using MafService.Application.Agent;
using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Boundaries.ConfigureSearchProvider;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Mcp;
using MafService.Application.Repositories;
using MafService.Application.Search;
using MafService.Application.Services;
using MafService.Application.UseCases;
using MafService.Infrastructure.Agent;
using MafService.Infrastructure.Mcp;
using MafService.Infrastructure.OpenAI;
using MafService.Infrastructure.PersistenceLayer;
using MafService.Infrastructure.Search;

namespace MafService.WebApi.Extensions;

public static class ApplicationExtensions
{
    public static IServiceCollection AddUseCases(this IServiceCollection services)
    {
        services.AddSingleton<IAPIProviderFactory, AIProviderFactory>();
        services.AddSingleton<IAiProviderSettings, AiProviderSettings>();
        services.AddSingleton<IChatProviderAdapterResolver, ChatProviderAdapterResolver>();
        services.AddSingleton<ISearchProviderSettings, SearchProviderSettings>();
        services.AddSingleton<ISearchProviderFactory, SearchProviderFactory>();

        // 一轮对话的写入都走这里，trace 步骤一并落库
        services.AddSingleton<IConversationTurnWriter, ConversationTurnWriter>();
        services.AddSingleton<IChatTool, GetCurrentTimeTool>();
        services.AddSingleton<IChatTool, WebSearchTool>();

        // 单例：前端工具声明按连接存活，跟 Hub 实例的生命周期无关
        services.AddSingleton<IClientToolBroker, ClientToolBroker>();

        // MCP 插件注册中心（启动时扫描 plugins/mcp/*.dll）与内存缓存复用器
        services.AddMemoryCache();
        services.AddSingleton<IMcpPluginRegistry>(sp =>
        {
            var registry = new McpPluginRegistry();
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("McpPluginLoader");
            var config = sp.GetService<IConfiguration>();
            var pluginDir = config?["Mcp:PluginDirectory"];
            McpPluginLoader.LoadFromDirectory(registry, pluginDir, logger);
            return registry;
        });
        services.AddSingleton<IMcpToolResolver, CachedMcpToolResolver>();

        services.AddScoped<IChatTurnRunner, ChatTurnRunner>();

        services.AddScoped<IUseCase<ConfigureAIProviderInput>, ConfigureAIProvider>();
        services.AddScoped<IUseCase<ConfigureSearchProviderInput>, ConfigureSearchProvider>();
        services.AddScoped<IUseCase<CreateConversationInput>, CreateConversation>();
        services.AddScoped<IUseCase<RenameConversationInput>, RenameConversation>();
        services.AddScoped<IUseCase<PinConversationInput>, PinConversation>();
        services.AddScoped<IUseCase<DeleteConversationInput>, DeleteConversation>();
        services.AddScoped<IUseCase<StartChatTurnInput>, StartChatTurn>();

        services.AddScoped<IValidator<ConfigureAIProviderInput>, ConfigureAIProviderInputValidator>();
        services.AddScoped<IValidator<CreateConversationInput>, CreateConversationInputValidator>();
        services.AddScoped<IValidator<RenameConversationInput>, RenameConversationInputValidator>();
        services.AddScoped<IValidator<DeleteConversationInput>, DeleteConversationInputValidator>();
        services.AddScoped<IValidator<StartChatTurnInput>, StartChatTurnInputValidator>();

        return services;
    }
}

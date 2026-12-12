using Maf.Application.Agent;
using Maf.Application.Boundaries.ConfigureAIProvider;
using Maf.Application.Boundaries.ConfigureSearchProvider;
using Maf.Application.Boundaries.Conversations;
using Maf.Application.Interfaces;
using Maf.Application.Repositories;
using Maf.Application.Search;
using Maf.Application.Services;
using Maf.Application.UseCases;
using Maf.Domain;
using Maf.Infrastructure.Agent;
using Maf.Infrastructure.OpenAI;
using Maf.Infrastructure.PersistenceLayer;
using Maf.Infrastructure.PersistenceLayer.Storage;
using Maf.Infrastructure.Search;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// 用例类与它所在的 Boundaries 命名空间同名，端口类型只能起别名，否则 ConfigureAIProvider 指代不清
using ConfigureAiPort = Maf.Application.Boundaries.ConfigureAIProvider.IOutputPort;
using ConfigureSearchPort = Maf.Application.Boundaries.ConfigureSearchProvider.IOutputPort;

namespace Maf.Native;

/// <summary>
/// 进程级单例容器。同一 Node 进程只允许初始化一次——.NET 运行时只能加载一份，
/// 第二个容器会和第一个抢同一个 HTTP 连接池。
/// </summary>
internal static class MafHost
{
    private static readonly Lock Gate = new();

    private static ServiceProvider? _services;

    public static bool IsInitialized => _services is not null;

    public static ServiceProvider Services
        => _services ?? throw new InvalidOperationException("Maf 未初始化，请先调用 Settings.initialize()");

    public static string Version
        => typeof(MafHost).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    /// <summary>
    /// node 宿主的程序集解析要回到 JS 线程：任何未加载的依赖若在后台线程首次触达，
    /// 抛的是 <c>FileLoadException: An operation is not legal in the current state</c>，
    /// 而且错在真正要用它的那一行，极难定位。这里趁还在 JS 线程上，把模块目录里的托管 dll 全部加载一遍。
    /// </summary>
    private static void PreloadManagedAssemblies()
    {
        // AppContext.BaseDirectory 在 node 宿主里是空的，只能从本程序集的位置推目录
        var assembly = Assembly.GetExecutingAssembly();
        var directory = Path.GetDirectoryName(assembly.Location);
        if (string.IsNullOrEmpty(directory)) return;

        var self = assembly.GetName().Name + ".dll";
        var loaded = 0;

        foreach (var path in Directory.EnumerateFiles(directory, "*.dll"))
        {
            var fileName = Path.GetFileName(path);
            if (fileName.Equals(self, StringComparison.OrdinalIgnoreCase)) continue;
            if (fileName.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)) continue;
            if (fileName.StartsWith("Microsoft.JavaScript.NodeApi", StringComparison.OrdinalIgnoreCase)) continue;

            try
            {
                AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
                loaded++;
            }
            catch (BadImageFormatException)
            {
                // 原生库（e_sqlite3.dll 之类），跳过
            }
            catch (FileLoadException)
            {
                // 已加载或版本已存在，跳过
            }
        }

        MafLog.Write(LogLevel.Debug, "Maf", $"preloaded {loaded} managed assemblies", null);
    }

    /// <summary>
    /// 建容器并打开自己的库。数据目录由宿主在 <c>Host.init</c> 里给出，
    /// 之后的表结构与读写都不再经过宿主。重复调用返回已有容器。
    /// </summary>
    public static void Initialize(string dataDir)
    {
        lock (Gate)
        {
            if (_services is not null) return;

            if (string.IsNullOrWhiteSpace(dataDir))
            {
                throw new ArgumentException("缺少数据目录：宿主必须在 Host.init 的 __context.dataDir 里给出");
            }

            var services = new ServiceCollection();
            services.AddLogging(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Information);
                builder.AddProvider(new MafLog.Provider());
            });

            services.AddScoped<IEntityFactory, EntityFactory>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<IConversationRepository, ConversationRepository>();
            services.AddScoped<IConversationItemRepository, ConversationItemRepository>();
            services.AddScoped<IConversationReadRepository, ConversationReadRepository>();

            services.AddSingleton<IAPIProviderFactory, AIProviderFactory>();
            services.AddSingleton<IAiProviderSettings, AiProviderSettings>();
            services.AddSingleton<IChatProviderAdapterResolver, ChatProviderAdapterResolver>();
            services.AddSingleton<ISearchProviderSettings, SearchProviderSettings>();
            services.AddSingleton<ISearchProviderFactory, SearchProviderFactory>();

            services.AddSingleton<IConversationTurnWriter, ConversationTurnWriter>();
            services.AddSingleton<IChatTool, GetCurrentTimeTool>();
            services.AddSingleton<IChatTool, WebSearchTool>();

            // 单例：前端工具声明按「连接」存活，和某一次回合的生命周期无关
            services.AddSingleton<IClientToolBroker, ClientToolBroker>();

            services.AddScoped<IChatTurnRunner, ChatTurnRunner>();

            services.AddScoped<ConversationPresenter>();
            services.AddScoped<ICreateConversationOutputPort>(sp => sp.GetRequiredService<ConversationPresenter>());
            services.AddScoped<IRenameConversationOutputPort>(sp => sp.GetRequiredService<ConversationPresenter>());
            services.AddScoped<IPinConversationOutputPort>(sp => sp.GetRequiredService<ConversationPresenter>());
            services.AddScoped<IDeleteConversationOutputPort>(sp => sp.GetRequiredService<ConversationPresenter>());
            services.AddScoped<IStartChatTurnOutputPort>(sp => sp.GetRequiredService<ConversationPresenter>());

            services.AddScoped<SettingsPresenter>();
            services.AddScoped<ConfigureAiPort>(sp => sp.GetRequiredService<SettingsPresenter>());
            services.AddScoped<ConfigureSearchPort>(sp => sp.GetRequiredService<SettingsPresenter>());

            services.AddScoped<IUseCase<CreateConversationInput>, CreateConversation>();
            services.AddScoped<IUseCase<RenameConversationInput>, RenameConversation>();
            services.AddScoped<IUseCase<PinConversationInput>, PinConversation>();
            services.AddScoped<IUseCase<DeleteConversationInput>, DeleteConversation>();
            services.AddScoped<IUseCase<StartChatTurnInput>, StartChatTurn>();
            services.AddScoped<IUseCase<ConfigureAIProviderInput>, ConfigureAIProvider>();
            services.AddScoped<IUseCase<ConfigureSearchProviderInput>, ConfigureSearchProvider>();

            // 容器先建：预载会把 Microsoft.Extensions.* 从目录里逐个加载，
            // 抢在 DI 自己的解析之前加载同名程序集会绑到错误的版本
            var provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });

            PreloadManagedAssemblies();
            SqliteStore.Initialize(dataDir);

            _services = provider;
        }
    }
}

using MafService.Application.Boundaries.Conversations;
using MafService.WebApi.Hubs;

namespace MafService.WebApi.Extensions;

public static class PresenterExtensions
{
    // 所有结果的出口都挂在 hub 上：同一个 presenter 实例实现用例的 OutputPort，hub 读取后下发给客户端
    public static IServiceCollection AddPresenters(this IServiceCollection services)
    {
        services.AddScoped<ConversationHubPresenter>();
        services.AddScoped<ICreateConversationOutputPort>(x => x.GetRequiredService<ConversationHubPresenter>());
        services.AddScoped<IRenameConversationOutputPort>(x => x.GetRequiredService<ConversationHubPresenter>());
        services.AddScoped<IPinConversationOutputPort>(x => x.GetRequiredService<ConversationHubPresenter>());
        services.AddScoped<IDeleteConversationOutputPort>(x => x.GetRequiredService<ConversationHubPresenter>());
        services.AddScoped<IStartChatTurnOutputPort>(x => x.GetRequiredService<ConversationHubPresenter>());

        services.AddScoped<AiProviderHubPresenter>();
        services.AddScoped<Application.Boundaries.ConfigureAIProvider.IOutputPort>(x => x.GetRequiredService<AiProviderHubPresenter>());

        services.AddScoped<SearchProviderHubPresenter>();
        services.AddScoped<Application.Boundaries.ConfigureSearchProvider.IOutputPort>(x => x.GetRequiredService<SearchProviderHubPresenter>());

        return services;
    }
}

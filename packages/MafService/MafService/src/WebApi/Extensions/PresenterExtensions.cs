using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Infrastructure.PersistenceLayer.Presenters;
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

        // 模板自带的客户示例用例仍在 AddUseCases / MassTransit 扫描范围内，缺了结果出口整个 DI 校验就会失败
        services.AddScoped<GetCustomerDetailsPresenter>();
        services.AddScoped<Application.Boundaries.GetCustomerDetails.IOutputPort>(x => x.GetRequiredService<GetCustomerDetailsPresenter>());
        services.AddScoped<RegisterPresenter>();
        services.AddScoped<Application.Boundaries.Registers.IOutputPort>(x => x.GetRequiredService<RegisterPresenter>());

        return services;
    }
}

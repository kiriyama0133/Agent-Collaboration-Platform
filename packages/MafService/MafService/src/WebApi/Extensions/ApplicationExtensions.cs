using FluentValidation;
using MafService.Application.Agent;
using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Boundaries.GetCustomerDetails;
using MafService.Application.Boundaries.Registers;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Application.UseCases;
using MafService.Infrastructure.Agent;
using MafService.Infrastructure.OpenAI;
using MafService.Infrastructure.PersistenceLayer;

namespace MafService.WebApi.Extensions;

public static class ApplicationExtensions
{
    public static IServiceCollection AddUseCases(this IServiceCollection services)
    {
        services.AddSingleton<IAPIProviderFactory, AIProviderFactory>();
        services.AddSingleton<IDynamicChatClient, DynamicOpenAIChatClient>();
        services.AddSingleton<IChatProviderAdapterResolver, ChatProviderAdapterResolver>();

        // 一轮对话的写入都走这里，trace 步骤一并落库
        services.AddSingleton<IConversationTurnWriter, ConversationTurnWriter>();
        services.AddSingleton<IChatTool, GetCurrentTimeTool>();
        services.AddScoped<IChatTurnRunner, ChatTurnRunner>();

        services.AddScoped<IUseCase<GetCustomerDetailsInput>, GetCustomerDetails>();
        services.AddScoped<IUseCase<RegisterInput>, Register>();
        services.AddScoped<IUseCase<ConfigureAIProviderInput>, ConfigureAIProvider>();
        services.AddScoped<IUseCase<CreateConversationInput>, CreateConversation>();
        services.AddScoped<IUseCase<RenameConversationInput>, RenameConversation>();
        services.AddScoped<IUseCase<DeleteConversationInput>, DeleteConversation>();
        services.AddScoped<IUseCase<StartChatTurnInput>, StartChatTurn>();

        services.AddScoped<IValidator<RegisterInput>, RegisterInputValidator>();
        services.AddScoped<IValidator<GetCustomerDetailsInput>, GetCustomerDetailsInputValidator>();
        services.AddScoped<IValidator<ConfigureAIProviderInput>, ConfigureAIProviderInputValidator>();
        services.AddScoped<IValidator<CreateConversationInput>, CreateConversationInputValidator>();
        services.AddScoped<IValidator<RenameConversationInput>, RenameConversationInputValidator>();
        services.AddScoped<IValidator<DeleteConversationInput>, DeleteConversationInputValidator>();
        services.AddScoped<IValidator<StartChatTurnInput>, StartChatTurnInputValidator>();

        return services;
    }
}

using MafService.Application.Repositories;
using MafService.WebApi.UseCases.V2.GetAccountDetails;

namespace MafService.WebApi.Extensions;

public static class UserInterfaceV2Extensions
{
    public static IServiceCollection AddPresentersV2(this IServiceCollection services)
    {
        services.AddScoped<GetAccountDetailsPresenterV2, GetAccountDetailsPresenterV2>();

        services.AddTransient(ctx =>
            new AccountsV2Controller(
                new Application.UseCases.GetAccountDetails(
                    ctx.GetRequiredService<GetAccountDetailsPresenterV2>(),
                    ctx.GetRequiredService<IAccountRepository>()),
                ctx.GetRequiredService<GetAccountDetailsPresenterV2>()));
        return services;
    }
}

using MafService.Contracts.ReadModels;

namespace MafService.Application.Services;

public interface IAuthApiClient : IApiClient
{
    Task<SimpleResult> GetSimpleAuthModelAsync(string id, CancellationToken cancellationToken = default);
}

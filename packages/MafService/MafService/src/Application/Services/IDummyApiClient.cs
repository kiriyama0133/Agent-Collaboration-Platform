using MafService.Contracts.ReadModels;

namespace MafService.Application.Services;

public interface IDummyApiClient : IApiClient
{
    Task<SimpleResult> GetSimpleModelAsync(string id, CancellationToken cancellationToken = default);
}

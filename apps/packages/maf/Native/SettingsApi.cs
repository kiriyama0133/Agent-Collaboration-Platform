using Maf.Application.Boundaries.ConfigureAIProvider;
using Maf.Application.Boundaries.ConfigureSearchProvider;
using Maf.Application.Interfaces;
using Maf.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Native;

/// <summary>
/// 启动与模型配置。API Key 只进内存，不落库也不回传——
/// 桌面端自己的设置库里已经有一份，这里再存一遍只会多一处泄露面。
/// </summary>
[JSExport]
public static class Settings
{
    public static string Snapshot()
    {
        if (!MafHost.IsInitialized) return NotInitialized();

        var ai = MafHost.Services.GetRequiredService<IAiProviderSettings>().Current;
        var search = MafHost.Services.GetRequiredService<ISearchProviderSettings>().Current;

        return Json.Ok(new
        {
            ai = new
            {
                endpoint = ai.Endpoint,
                modelId = ai.ModelId,
                networkTimeoutMs = ai.NetworkTimeout?.TotalMilliseconds,
                hasApiKey = !string.IsNullOrWhiteSpace(ai.ApiKey)
            },
            search = new
            {
                providerId = search.ProviderId,
                endpoint = search.Endpoint,
                maxResults = search.MaxResults,
                hasApiKey = !string.IsNullOrWhiteSpace(search.ApiKey)
            }
        });
    }

    public static async Task<string> ConfigureAi(string requestJson)
    {
        if (!MafHost.IsInitialized) return NotInitialized();

        try
        {
            var request = Json.Deserialize<ConfigureAiRequest>(requestJson)
                ?? throw new ArgumentException("configureAi 缺少请求体");

            using var scope = MafHost.Services.CreateScope();
            var presenter = scope.ServiceProvider.GetRequiredService<SettingsPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<ConfigureAIProviderInput>>();

            await useCase.ExecuteAsync(new ConfigureAIProviderInput(
                request.Endpoint,
                request.ApiKey,
                request.ModelId,
                request.NetworkTimeoutMs is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null));

            return presenter.Ai is { } output
                ? Json.Ok(new { endpoint = output.Endpoint, modelId = output.ModelId })
                : Json.Fail("invalid_input", presenter.ErrorMessage ?? "模型配置保存失败");
        }
        catch (Exception exception)
        {
            var payload = ChatErrorTranslator.Translate(exception);
            return Json.Fail(payload.Code, payload.Message);
        }
    }

    public static async Task<string> ConfigureSearch(string requestJson)
    {
        if (!MafHost.IsInitialized) return NotInitialized();

        try
        {
            var request = Json.Deserialize<ConfigureSearchRequest>(requestJson)
                ?? throw new ArgumentException("configureSearch 缺少请求体");

            using var scope = MafHost.Services.CreateScope();
            var presenter = scope.ServiceProvider.GetRequiredService<SettingsPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<ConfigureSearchProviderInput>>();

            await useCase.ExecuteAsync(new ConfigureSearchProviderInput(
                request.ProviderId,
                request.ApiKey,
                request.Endpoint,
                request.MaxResults));

            return presenter.Search is { } output
                ? Json.Ok(new { providerId = output.ProviderId, endpoint = output.Endpoint, maxResults = output.MaxResults, hasApiKey = output.HasApiKey })
                : Json.Fail("invalid_input", presenter.ErrorMessage ?? "搜索配置保存失败");
        }
        catch (Exception exception)
        {
            var payload = ChatErrorTranslator.Translate(exception);
            return Json.Fail(payload.Code, payload.Message);
        }
    }

    internal static string NotInitialized() => Json.Fail("not_initialized", "Maf 尚未初始化，请先调用 Settings.initialize()");
}

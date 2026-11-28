using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DevUI.Pages;

public sealed class IndexModel(IHttpClientFactory httpClientFactory, IConfiguration configuration) : PageModel
{
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;

    [BindProperty]
    public string Endpoint { get; set; } = string.Empty;

    [BindProperty]
    public string ApiKey { get; set; } = string.Empty;

    [BindProperty]
    public string ModelId { get; set; } = string.Empty;

    public string MafApiBrowserUrl { get; private set; } = "https://localhost:15101";

    public string? StatusMessage { get; set; }

    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ResolveMafApiBrowserUrl();

        // Load defaults from appsettings.json ("OpenAI" section)
        string defaultEndpoint = _configuration["OpenAI:Endpoint"] ?? "https://api.openai.com/v1";
        string defaultApiKey = _configuration["OpenAI:ApiKey"] ?? string.Empty;
        string defaultModelId = _configuration["OpenAI:ModelId"] ?? "gpt-4o-mini";

        Endpoint = defaultEndpoint;
        ApiKey = defaultApiKey;
        ModelId = defaultModelId;

        try
        {
            var client = _httpClientFactory.CreateClient("MafApi");

            // If appsettings.json has a default configuration, sync it to MafService V1 UseCase automatically
            if (!string.IsNullOrWhiteSpace(defaultEndpoint) &&
                !string.IsNullOrWhiteSpace(defaultApiKey) &&
                !string.IsNullOrWhiteSpace(defaultModelId))
            {
                await client.PostAsJsonAsync(
                    "/api/v1/AIProviders?api-version=1",
                    new
                    {
                        endpoint = defaultEndpoint.Trim(),
                        apiKey = defaultApiKey.Trim(),
                        modelId = defaultModelId.Trim()
                    },
                    cancellationToken);
            }
            else
            {
                using var response = await client.GetAsync("/api/v1/AIProviders?api-version=1", cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    using var doc = await JsonDocument.ParseAsync(
                        await response.Content.ReadAsStreamAsync(cancellationToken),
                        cancellationToken: cancellationToken);

                    if (doc.RootElement.TryGetProperty("endpoint", out var ep))
                    {
                        Endpoint = ep.GetString() ?? Endpoint;
                    }

                    if (doc.RootElement.TryGetProperty("modelId", out var mid))
                    {
                        ModelId = mid.GetString() ?? ModelId;
                    }
                }
            }
        }
        catch
        {
            // Keep appsettings.json defaults if MafService.WebApi is not reachable yet
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ResolveMafApiBrowserUrl();

        if (string.IsNullOrWhiteSpace(Endpoint) ||
            string.IsNullOrWhiteSpace(ApiKey) ||
            string.IsNullOrWhiteSpace(ModelId))
        {
            ErrorMessage = "BaseUrl、ApiKey 和 Model 均不能为空。";
            return Page();
        }

        try
        {
            var client = _httpClientFactory.CreateClient("MafApi");
            var response = await client.PostAsJsonAsync(
                "/api/v1/AIProviders?api-version=1",
                new
                {
                    endpoint = Endpoint.Trim(),
                    apiKey = ApiKey.Trim(),
                    modelId = ModelId.Trim()
                },
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                string detail = await response.Content.ReadAsStringAsync(cancellationToken);
                ErrorMessage = $"调用 MafService V1 UseCase 失败: {detail}";
                return Page();
            }

            StatusMessage = $"已通过 MafService V1 UseCase 切换至 {ModelId.Trim()} ({Endpoint.Trim()})";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"连接 MafService 异常: {ex.Message}";
        }

        return Page();
    }

    private void ResolveMafApiBrowserUrl()
    {
        MafApiBrowserUrl = (_configuration["services:maf-api:https:0"]
            ?? _configuration["services:maf-api:http:0"]
            ?? _configuration["MafApi:BaseUrl"]
            ?? "https://localhost:15101").TrimEnd('/');
    }
}

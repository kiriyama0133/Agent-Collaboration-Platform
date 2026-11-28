using System.Net.Http.Json;
using MafService.Contracts.OpenAI;

var builder = WebApplication.CreateBuilder(args);

// Add Aspire ServiceDefaults (OpenTelemetry, Service Discovery, HealthChecks)
builder.AddServiceDefaults();

// Add Razor Pages
builder.Services.AddRazorPages();

// Register HttpClient pointing to MafService.WebApi via Aspire Service Discovery ("maf-api")
string fallbackMafUrl = builder.Configuration["MafApi:BaseUrl"] ?? "https://localhost:15101";
builder.Services.AddHttpClient("MafApi", client =>
{
    string baseUri = builder.Configuration["services:maf-api:https:0"]
        ?? builder.Configuration["services:maf-api:http:0"]
        ?? fallbackMafUrl;
    client.BaseAddress = new Uri(baseUri);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapRazorPages();

// 1. Proxy endpoint that calls MafService.WebApi's V1 ConfigureAIProvider UseCase (POST /api/v1/AIProviders?api-version=1)
app.MapPost("/api/devui/config", async (CustomOpenAIConfig config, IHttpClientFactory httpClientFactory, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(config.Endpoint) ||
        string.IsNullOrWhiteSpace(config.ApiKey) ||
        string.IsNullOrWhiteSpace(config.ModelId))
    {
        return Results.BadRequest(new { error = "BaseUrl (Endpoint), ApiKey, and ModelId are required." });
    }

    if (!Uri.TryCreate(config.Endpoint, UriKind.Absolute, out _))
    {
        return Results.BadRequest(new { error = "BaseUrl (Endpoint) must be a valid absolute URL (e.g. https://api.openai.com/v1)." });
    }

    var client = httpClientFactory.CreateClient("MafApi");
    var response = await client.PostAsJsonAsync(
        "/api/v1/AIProviders?api-version=1",
        new
        {
            endpoint = config.Endpoint.Trim(),
            apiKey = config.ApiKey.Trim(),
            modelId = config.ModelId.Trim()
        },
        cancellationToken);

    if (!response.IsSuccessStatusCode)
    {
        string detail = await response.Content.ReadAsStringAsync(cancellationToken);
        return Results.BadRequest(new { error = $"MafService 返回错误 ({(int)response.StatusCode}): {detail}" });
    }

    return Results.Ok(new
    {
        message = $"已通过 MafService V1 UseCase 切换至 {config.ModelId} ({config.Endpoint}) 并创建新会话",
        endpoint = config.Endpoint,
        modelId = config.ModelId
    });
});

// 2. Proxy endpoint to list persisted Conversations from MafService (Dapper Read Model: GET /api/v1/Conversations)
app.MapGet("/api/devui/conversations", async (
    string? agentId,
    int? limit,
    IHttpClientFactory httpClientFactory,
    CancellationToken cancellationToken) =>
{
    var client = httpClientFactory.CreateClient("MafApi");
    int take = limit ?? 50;
    string query = $"/api/v1/Conversations?limit={take}&api-version=1";
    if (!string.IsNullOrWhiteSpace(agentId))
    {
        query += $"&agentId={Uri.EscapeDataString(agentId)}";
    }

    var response = await client.GetAsync(query, cancellationToken);
    string json = await response.Content.ReadAsStringAsync(cancellationToken);
    return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
});

// 3. Proxy endpoint to get a single Conversation and its sliding-window ConversationItems (Dapper Read Model: GET /api/v1/Conversations/{id})
app.MapGet("/api/devui/conversations/{conversationId:guid}", async (
    Guid conversationId,
    int? limit,
    int? beforeSequence,
    string? searchKeyword,
    IHttpClientFactory httpClientFactory,
    CancellationToken cancellationToken) =>
{
    var client = httpClientFactory.CreateClient("MafApi");
    int take = limit ?? 50;
    string query = $"/api/v1/Conversations/{conversationId}?limit={take}&api-version=1";
    if (beforeSequence.HasValue)
    {
        query += $"&beforeSequence={beforeSequence.Value}";
    }

    if (!string.IsNullOrWhiteSpace(searchKeyword))
    {
        query += $"&searchKeyword={Uri.EscapeDataString(searchKeyword)}";
    }

    var response = await client.GetAsync(query, cancellationToken);
    string json = await response.Content.ReadAsStringAsync(cancellationToken);
    return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
});

// 4. Proxy endpoint to append a ConversationItem JSONB record (EF Core Write Model: POST /api/v1/Conversations/{id}/items)
app.MapPost("/api/devui/conversations/{conversationId:guid}/items", async (
    Guid conversationId,
    HttpRequest request,
    IHttpClientFactory httpClientFactory,
    CancellationToken cancellationToken) =>
{
    using var reader = new StreamReader(request.Body);
    string rawBody = await reader.ReadToEndAsync(cancellationToken);

    var client = httpClientFactory.CreateClient("MafApi");
    using var content = new StringContent(rawBody, System.Text.Encoding.UTF8, "application/json");
    var response = await client.PostAsync($"/api/v1/Conversations/{conversationId}/items?api-version=1", content, cancellationToken);
    string json = await response.Content.ReadAsStringAsync(cancellationToken);
    return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
});

await app.RunAsync();

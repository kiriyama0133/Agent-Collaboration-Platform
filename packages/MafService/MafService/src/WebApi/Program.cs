using Genocs.Core.Builders;
using Genocs.Logging;
using Genocs.Telemetry;
using Genocs.WebApi;
using Genocs.WebApi.OpenApi;
using MafService.Application.Services;
using MafService.Infrastructure.HealthChecks;
using MafService.WebApi.Extensions;
using MafService.WebApi.Extensions.MassTransitSB;
using MafService.WebApi.Extensions.PostgreSQL;
using MafService.WebApi.Hubs;
using Microsoft.Agents.AI.DevUI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;

StaticLogger.EnsureInitialized();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseLogging();

IGenocsBuilder genocsBuilder = builder
    .AddGenocs()
    .AddTelemetry()
    .AddWebApi()
    .AddOpenApiDocs();

// Add Aspire ServiceDefaults (OpenTelemetry tracing/metrics, service discovery, resilience, default health checks)
builder.AddServiceDefaults();

var services = builder.Services;

services.AddCustomHealthChecks(builder.Configuration);

services.Configure<HealthCheckPublisherOptions>(options =>
{
    options.Delay = TimeSpan.FromSeconds(2);
    options.Predicate = check => check.Tags.Contains("ready");
});

// Setup CORS
services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials();
    });
});

// Setup PostgreSQL Database + Aspire Npgsql OpenTelemetry Tracing & Enrichment
builder.AddPostgreSQLPersistence();

// Setup In-Process Communication (MassTransit Mediator: IScopedMediator)
services.AddInProcessMediator();

// Setup SignalR (conversation hub consumed by the web frontend)
// 开发期把服务端异常原文回传给客户端，否则客户端只会看到 "Failed to invoke 'X' due to an error on the server."
services.AddSignalR(options => options.EnableDetailedErrors = builder.Environment.IsDevelopment());

// Setup Cross-Process Communication (MassTransit v8 + RabbitMQ + PostgreSQL EF Core Outbox)
services.AddCrossProcessMassTransit(builder.Configuration);

// Setup UseCases & Presenters (including IAPIProviderFactory & IDynamicChatClient)
services.AddUseCases();
services.AddPresenters();

// Register Microsoft Agent Framework (MAF) Dynamic IChatClient, Agent, and DevUI
services.AddChatClient(sp => sp.GetRequiredService<IDynamicChatClient>());
builder.AddAIAgent(
    "maf-assistant",
    "You are the MafService AI development assistant. Help developers test and debug agent workflows and tools.");
builder.AddOpenAIResponses();
builder.AddOpenAIConversations();
builder.AddDevUI(options => options.AllowRemoteAccess = true);

var app = builder.Build();

// Apply PostgreSQL Migrations
app.Services.UsePostgreSQLPersistence();

genocsBuilder.Build(app.Services);

app.UseGenocs()
    .UseOpenApiDocs();

// HTTPS 重定向会让 SignalR 的 ws:// 握手失败（开发环境前端直连 http 端口）
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCookiePolicy();

app.UseRouting();
app.UseCors("AllowAll");
app.UseAuthorization();

Microsoft.Extensions.Hosting.Extensions.MapDefaultEndpoints(app);
app.MapHub<ConversationHub>("/hubs/conversations");
app.MapHub<AiProviderHub>("/hubs/ai");

// Map MAF OpenAI Responses/Conversations & DevUI endpoints (/devui) on MafService.WebApi
app.MapOpenAIResponses();
app.MapOpenAIConversations();
if (app.Environment.IsDevelopment())
{
    app.MapDevUI();
}

StartupHealthCheck.MarkStartupComplete();

await app.RunAsync();

await Log.CloseAndFlushAsync();

// Make the implicit Program class public so test projects can access it
public partial class Program;

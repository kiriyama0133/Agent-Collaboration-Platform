using Genocs.Core.Builders;
using Genocs.Logging;
using Genocs.Telemetry;
using Genocs.WebApi;
using Genocs.WebApi.OpenApi;
using MafService.Infrastructure.HealthChecks;
using MafService.WebApi.Extensions;
using MafService.WebApi.Extensions.MassTransitSB;
using MafService.WebApi.Extensions.PostgreSQL;
using MafService.WebApi.Hubs;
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
// 默认 32 KB 会直接截断图片附件或前端截图工具回传的 base64 消息；
// 按业务上限（4 张 × 4 MB × base64 4/3 膨胀 + 文本余量）放宽到 24 MB，由业务层 ChatAttachments.Accept 做精细校验。
// 开发期把服务端异常原文回传给客户端，否则客户端只会看到 "Failed to invoke 'X' due to an error on the server."
services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.MaximumReceiveMessageSize = 24 * 1024 * 1024;
});

// Setup Cross-Process Communication (MassTransit v8 + RabbitMQ + PostgreSQL EF Core Outbox)
services.AddCrossProcessMassTransit(builder.Configuration);

// Setup UseCases & Presenters (including IAPIProviderFactory & IAiProviderSettings)
services.AddUseCases();
services.AddPresenters();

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

StartupHealthCheck.MarkStartupComplete();

await app.RunAsync();

await Log.CloseAndFlushAsync();

// Make the implicit Program class public so test projects can access it
public partial class Program;

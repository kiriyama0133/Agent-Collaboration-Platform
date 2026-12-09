using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using Kiriyama.AgentDesktop.Bridge;
using Kiriyama.AgentDesktop.Bridge.Handlers;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Install;
using Kiriyama.AgentDesktop.Install.Validation;
using Kiriyama.AgentDesktop.Permissions;
using Kiriyama.AgentDesktop.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kiriyama.AgentDesktop.Composition;

/// <summary>
/// 组合根：整个宿主唯一知道「谁依赖谁」的地方。
///
/// 生命周期只有两种：
/// - **Singleton**：有状态且必须共享的东西（路径、账本、安装器、权限、窗口）。
///   安装器做成单例是因为它们背后是同一份 JSON 账本，多实例只会让写入互相踩。
/// - **Transient**：无状态的纯校验器（FluentValidation validator）。
///
/// 刻意不用 <c>AddHostedService</c> 或 ASP.NET 那套 Host：这是桌面应用，
/// 没有请求管道、没有优雅停机窗口，引入 Generic Host 只会多一层需要理解的抽象。
/// </summary>
public static class ServiceRegistration
{
    public static ServiceProvider Build()
    {
        var services = new ServiceCollection();

        services.AddLogging(builder => builder
            .AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            })
            .SetMinimumLevel(LogLevel.Information));

        // ── 基础设施 ────────────────────────────────────────────────
        services.AddSingleton(_ =>
        {
            var paths = new AppPaths();
            paths.EnsureCreated();
            return paths;
        });

        services.AddSingleton<WindowBridge>();
        services.AddSingleton<WindowHost>();
        services.AddSingleton<InstallStateStore>();

        // ── 校验器 ──────────────────────────────────────────────────
        services.AddTransient<IValidator<RemoteAppManifestView>, RemoteAppManifestValidator>();
        services.AddTransient<IValidator<PluginManifestView>, PluginManifestValidator>();

        // ── 权限 ────────────────────────────────────────────────────
        services.AddSingleton(provider =>
            new PermissionStore(provider.GetRequiredService<AppPaths>().PermissionStateFile));

        services.AddSingleton<IPermissionPrompt>(provider =>
            new DialogPermissionPrompt(() => provider.GetRequiredService<WindowBridge>().Window));

        services.AddSingleton<PermissionService>();

        // ── 安装领域 ────────────────────────────────────────────────
        services.AddSingleton<AppPrivateStorage>();
        services.AddSingleton<PackageDownloader>();
        services.AddSingleton<RemoteAppInstaller>();
        services.AddSingleton<PluginInstaller>();

        // ── 宿主能力 ────────────────────────────────────────────────
        services.AddSingleton<ProjectStore>();
        services.AddSingleton<FileSystemHost>();
        services.AddSingleton<SettingsStore>();
        services.AddSingleton<ShellHost>();

        // ── 桥接 ────────────────────────────────────────────────────
        // 注册顺序 = 分派优先级，见 BridgeServer 的说明
        services.AddSingleton<IBridgeHandler, WindowBridgeHandler>();
        services.AddSingleton<IBridgeHandler, RemoteAppBridgeHandler>();
        services.AddSingleton<IBridgeHandler, PluginBridgeHandler>();
        services.AddSingleton<IBridgeHandler, PermissionBridgeHandler>();

        services.AddSingleton<BridgeServer>();

        services.AddSingleton(provider => new HostServices
        {
            Paths = provider.GetRequiredService<AppPaths>(),
            WindowHost = provider.GetRequiredService<WindowHost>(),
            WindowBridge = provider.GetRequiredService<WindowBridge>(),
            FileSystem = provider.GetRequiredService<FileSystemHost>(),
            Projects = provider.GetRequiredService<ProjectStore>(),
            Settings = provider.GetRequiredService<SettingsStore>(),
            Shell = provider.GetRequiredService<ShellHost>(),
            Handlers = provider.GetServices<IBridgeHandler>().ToArray(),
            Bridge = provider.GetRequiredService<BridgeServer>(),
        });

        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            // 开发期就把「某个服务注册漏了」变成启动失败，而不是运行到一半才返回 null
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
    }
}

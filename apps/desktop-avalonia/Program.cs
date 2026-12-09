using System;
using Avalonia;
using Kiriyama.AgentDesktop.Composition;

namespace Kiriyama.AgentDesktop;

internal static class Program
{
    private static ServiceProviderHolder? _holder;

    /// <summary>
    /// 服务容器在 Avalonia 启动**之前**构建：窗口、桥接分派、安装器都要用它，
    /// 而 <see cref="App.OnFrameworkInitializationCompleted"/> 拿到的就是一个现成的实例。
    /// </summary>
    public static IServiceProvider Services =>
        _holder?.Provider ?? throw new InvalidOperationException("服务容器尚未初始化");

    [STAThread]
    public static void Main(string[] args)
    {
        _holder = new ServiceProviderHolder(ServiceRegistration.Build());

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            // WebView 停掉之后才释放：桥接层在关闭瞬间还可能回报最后一条消息
            _holder.Dispose();
            _holder = null;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    /// <summary>
    /// 包一层是为了让容器在退出时确定被释放，同时不把 <c>ServiceProvider</c> 暴露成可变的静态字段。
    /// </summary>
    private sealed class ServiceProviderHolder : IDisposable
    {
        public ServiceProviderHolder(IServiceProvider provider) => Provider = provider;

        public IServiceProvider Provider { get; }

        public void Dispose()
        {
            if (Provider is IDisposable disposable) disposable.Dispose();
        }
    }
}

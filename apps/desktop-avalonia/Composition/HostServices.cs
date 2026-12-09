using System.Collections.Generic;
using Kiriyama.AgentDesktop.Bridge;
using Kiriyama.AgentDesktop.Bridge.Handlers;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Shell;

namespace Kiriyama.AgentDesktop.Composition;

/// <summary>
/// 窗口所需的全部宿主服务的聚合。
///
/// 为什么不直接把八个依赖写进 <c>MainWindow</c> 的构造函数：
/// 窗口是 View，它的构造参数一旦超过三四个，就说明「接线」本身变成了一门业务。
/// 把它收敛成一个对象，窗口只需要说「给我宿主」，而不需要知道安装器和权限服务谁先谁后。
///
/// 这是一个**纯数据**的容器，没有行为——所有行为都在它指向的服务里。
/// </summary>
public sealed class HostServices
{
    public required AppPaths Paths { get; init; }

    public required WindowHost WindowHost { get; init; }

    public required WindowBridge WindowBridge { get; init; }

    public required FileSystemHost FileSystem { get; init; }

    public required ProjectStore Projects { get; init; }

    public required SettingsStore Settings { get; init; }

    public required ShellHost Shell { get; init; }

    public required IReadOnlyList<IBridgeHandler> Handlers { get; init; }

    public required BridgeServer Bridge { get; init; }
}

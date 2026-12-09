using System;
using System.Text.Json.Serialization;

namespace Kiriyama.AgentDesktop.Bridge;

/// <summary>
/// 文件系统请求的镜像 DTO。
///
/// 刻意不做成 10 个 C# 子类的多态联合：System.Text.Json 的多态反序列化要求判别字段写进
/// 基类特性里，而 TS 侧那份 <c>FsRequest</c> 是一行一个变体的扁平联合，两边一旦对不上
/// 只会在运行时炸。这里退化成「所有字段可选 + 按 method 分派」，与 TS 的判别方式一致。
/// </summary>
public sealed class FsRequestDto
{
    public FsScopeDto? Scope { get; set; }

    public string? Method { get; set; }

    [JsonPropertyName("path")]
    public string? TargetPath { get; set; }

    [JsonPropertyName("from")]
    public string? FromPath { get; set; }

    [JsonPropertyName("to")]
    public string? ToPath { get; set; }

    public string? Content { get; set; }
}

public sealed class FsScopeDto
{
    /// <summary><c>app</c> 或 <c>project</c>。</summary>
    public string? Kind { get; set; }

    /// <summary><c>kind === "project"</c> 时的项目 ID。</summary>
    public string? Id { get; set; }
}

/// <summary>项目清单请求（与 <c>ProjectRequest</c> 一一对应）。</summary>
public sealed class ProjectRequestDto
{
    public string? Method { get; set; }

    public string? Id { get; set; }

    public string? Name { get; set; }
}

/// <summary>命令执行请求。</summary>
public sealed class ShellRequestDto
{
    public string? Method { get; set; }

    public string? ProjectId { get; set; }

    public ShellRunDto? Request { get; set; }
}

public sealed class ShellRunDto
{
    public string? Shell { get; set; }

    public string? Command { get; set; }

    public string? Cwd { get; set; }

    public int? TimeoutMs { get; set; }

    public string? SessionId { get; set; }
}

/// <summary>
/// 前端上报的当前主题（<c>window.setTheme</c>）。
///
/// 颜色由前端从自己的 CSS 变量里读出来——设计系统的所有者是 WebView 里的界面，
/// 宿主不复制一份 MD3 常量。这样 WebView 里换主题、换配色方案，原生顶栏自动跟上。
/// </summary>
public sealed class ThemeDto
{
    /// <summary>是否深色。决定原生控件（滚动条、对话框）用哪套 Fluent 变体。</summary>
    public bool? Dark { get; set; }

    /// <summary>页面底色，同时用作窗口底色。</summary>
    public string? Surface { get; set; }

    /// <summary>正文色，顶栏文字与图标从它派生。</summary>
    public string? OnSurface { get; set; }

    /// <summary>卡片色，顶栏背景用它和 WebView 内容区分层次。</summary>
    public string? Card { get; set; }

    /// <summary>描边色，顶栏底部分隔线。</summary>
    public string? Outline { get; set; }
}

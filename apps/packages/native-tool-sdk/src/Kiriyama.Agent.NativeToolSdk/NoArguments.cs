namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 「这个工具不收参数」的占位类型。
///
/// 存在的理由只有一个：让无参工具也走同一套绑定与 Schema 生成流程。
/// 用 <c>object</c> 或 <c>JsonElement</c> 当参数会让导出的 Schema 变成空对象或 <c>true</c>，
/// 模型侧看到的就是「这个函数没有参数」和「这个函数的参数未知」两种不同的信号。
/// </summary>
public sealed record NoArguments;

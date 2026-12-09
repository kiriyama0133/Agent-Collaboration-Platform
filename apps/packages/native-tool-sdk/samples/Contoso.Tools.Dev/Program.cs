using System.IO.Compression;
using System.Text.Json.Nodes;
using Kiriyama.Agent.NativeToolSdk;

// SDK 的端到端自检：装配 → 清单 → 参数校验 → 执行 → MAF 适配 → 打包。
// 这不是单元测试框架，是一个能直接跑、直接看输出的脚本：改 SDK 之后先跑它。

var failures = new List<string>();

void Check(string label, bool ok, string? detail = null)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {label}{(detail is null ? "" : $"  → {detail}")}");
    if (!ok) failures.Add(label);
}

var workspace = Path.Combine(AppContext.BaseDirectory, "workspace");
if (Directory.Exists(workspace)) Directory.Delete(workspace, true);
Directory.CreateDirectory(workspace);

var plugin = new Contoso.Tools.FileTools();
var context = new AgentToolContext
{
    WorkspaceDir = workspace,
    Logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
    Config = new JsonObject { ["maxBytes"] = 32 },
};

// 1) 特性扫描
Check("工具数量为 2", plugin.Tools.Count == 2, string.Join(",", plugin.Tools.Select(t => t.Name)));
Check("工具名与顺序", plugin.Tools.Select(t => t.Name).SequenceEqual(["read_text", "write_text"]));

// 2) Schema
var readTool = plugin.Tools.Single(t => t.Name == "read_text");
var readSchema = (JsonObject)readTool.ParametersSchema;
var required = (JsonArray)readSchema["required"]!;
Check("read_text 的 required 含 path", required.Any(n => n!.GetValue<string>() == "path"));
Check("read_text 的 parameters 是 object", readSchema["type"]?.GetValue<string>() == "object");
Check("无 $schema 元字段", readSchema["$schema"] is null, readSchema.ToJsonString());

// 3) 清单
var manifest = plugin.Manifest("lib/Contoso.Tools.dll");
Check("runtime=native", manifest.Runtime == "native");
Check("guid 与 id@version 对应", manifest.PluginId == PluginGuid.For(manifest.Id, manifest.Version), manifest.PluginId);
Check("清单里工具带 file", manifest.Tools.All(t => t.File == "lib/Contoso.Tools.dll"));
Check("清单序列化含中文原文", manifest.ToJson().Contains("示例文件工具"));
Check("config/skills 已带入", manifest.Config.Count == 1 && manifest.Skills.Count == 1);

// 清单的嵌套对象必须是 camelCase：宿主的 zod 契约只认小写键，
// 大写开头会被判成「字段为空」而不是「字段名错了」，极难查
var rawManifest = manifest.ToJson();
Check("config 键为 camelCase", rawManifest.Contains("\"defaultValue\"") && !rawManifest.Contains("\"DefaultValue\""));
Check("skills 键为 camelCase", rawManifest.Contains("\"mode\": \"always\"") && !rawManifest.Contains("\"Mode\""));

// 4) 参数校验：缺必填
try
{
    await readTool.InvokeAsync(new JsonObject(), context);
    Check("缺参数应抛异常", false);
}
catch (AgentToolException ex)
{
    Check("缺参数抛 AgentToolException", ex.Message.Contains("path"), ex.Message);
}

// 5) 参数校验：类型不对
try
{
    await readTool.InvokeAsync(JsonNode.Parse("""{"path": 42}"""), context);
    Check("类型错误应抛异常", false);
}
catch (AgentToolException ex)
{
    Check("类型错误抛 AgentToolException", ex.Message.Contains("read_text"), ex.Message);
}

// 6) 执行：写入 → 读取
var writeTool = plugin.Tools.Single(t => t.Name == "write_text");
var write = await writeTool.InvokeAsync(
    JsonNode.Parse("""{"path":"notes/hello.txt","content":"第一行\n第二行"}"""), context);
Check("write_text 成功", !write.IsError && write.Change is not null, write.Content);
Check("write_text 返回改动前内容", write.Change?.Before == string.Empty);

var read = await readTool.InvokeAsync(JsonNode.Parse("""{"path":"notes/hello.txt"}"""), context);
Check("read_text 读回写入内容", read.Content.StartsWith("第一行", StringComparison.Ordinal), read.Content.Replace("\n", "\\n"));

// 7) 越界与缺文件
foreach (var bad in new[] { """{"path":"../escape.txt"}""", """{"path":"nope.txt"}""" })
{
    try
    {
        await readTool.InvokeAsync(JsonNode.Parse(bad), context);
        Check($"应拒绝 {bad}", false);
    }
    catch (AgentToolException ex)
    {
        Check($"拒绝 {bad}", true, ex.Message);
    }
}

// 8) MAF 适配
var functions = plugin.AsAIFunctions(context);
Check("导出 2 个 AIFunction", functions.Count == 2);
var fn = functions.Single(f => f.Name == "read_text");
Check("AIFunction 声明带 schema", fn.JsonSchema.ValueKind == System.Text.Json.JsonValueKind.Object);
var mafResult = await fn.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments
{
    ["path"] = "notes/hello.txt",
});
Check("AIFunction 调用返回正文", mafResult is string text && text.StartsWith("第一行", StringComparison.Ordinal),
    mafResult?.ToString()?.Replace("\n", "\\n"));

// 9) 委托式构建 + 无参工具
var built = NativePluginBuilder
    .Create("com.kiriyama.example.echo", "回声工具", "0.1.0", "演示委托式工具与无参工具。")
    .Author("kiriyama")
    .Platforms(PluginPlatforms.Desktop)
    .Tool<EchoArgs>("echo", "原样返回 text。", args => Task.FromResult(AgentToolResult.Text(args.Text)))
    .Tool<NoArguments>("now", "返回当前时间（ISO 8601）。",
        (_, ctx, _) => Task.FromResult(AgentToolResult.Text(DateTimeOffset.UtcNow.ToString("O"))))
    .Build();

Check("委托式插件有 2 个工具", built.Tools.Count == 2);
var echo = built.Tools.Single(t => t.Name == "echo");
var echoResult = await echo.InvokeAsync(JsonNode.Parse("""{"text":"hi"}"""), context);
Check("委托工具执行", echoResult.Content == "hi");

var now = built.Tools.Single(t => t.Name == "now");
var nowSchema = (JsonObject)now.ParametersSchema;
Check("无参工具 schema 为空对象", nowSchema["properties"] is JsonObject { Count: 0 });
Check("无参工具可执行", (await now.InvokeAsync(null, context)).Content.Length > 0);

// 10) 打包
var output = Path.Combine(AppContext.BaseDirectory, "packages");
var assembly = Path.Combine(AppContext.BaseDirectory, "Contoso.Tools.dll");
var result = await NativePluginPackager.PackAsync(plugin, new NativePackageOptions
{
    AssemblyPath = assembly,
    OutputDirectory = output,
    // 程序集由打包器自己放（lib/...），Files 只用于 Skills、图标这类附加文件；
    // 重复登记会被拒绝——包内同名条目解包时互相覆盖，问题极难复现
});

Check("生成了 zip", File.Exists(result.PackagePath), Path.GetFileName(result.PackagePath));

using (var archive = ZipFile.OpenRead(result.PackagePath))
{
    var names = archive.Entries.Select(e => e.FullName).Order().ToArray();
    Console.WriteLine("      包内：" + string.Join(", ", names));

    Check("包含 manifest.json", names.Contains("manifest.json"));
    Check("包含程序集", names.Contains("lib/Contoso.Tools.dll"));

    var entry = archive.GetEntry("manifest.json")!;
    using var reader = new StreamReader(entry.Open());
    var json = JsonNode.Parse(await reader.ReadToEndAsync())!;
    Check("包内清单 guid 一致", json["guid"]!.GetValue<string>() == manifest.PluginId);
    Check("包内清单 runtime=native", json["runtime"]!.GetValue<string>() == "native");
    Check("包内清单 tools[0].file 正确", json["tools"]![0]!["file"]!.GetValue<string>() == "lib/Contoso.Tools.dll");
}

// 11) 自检拦截：非法 id + 无工具
try
{
    var broken = NativePluginBuilder.Create("Bad Id", "坏插件", "1.0", "用来验证自检。").Build();
    await NativePluginPackager.PackAsync(broken, new NativePackageOptions
    {
        AssemblyPath = assembly,
        OutputDirectory = output,
    });
    Check("非法清单应被拦截", false);
}
catch (InvalidOperationException ex)
{
    Check("非法清单被拦截", ex.Message.Contains("id") && ex.Message.Contains("version"),
        ex.Message.Split(Environment.NewLine).Length + " 条问题");
}

Console.WriteLine();
Console.WriteLine(failures.Count == 0
    ? "全部通过。"
    : $"失败 {failures.Count} 项：{string.Join("; ", failures)}");

return failures.Count == 0 ? 0 : 1;

internal sealed record EchoArgs
{
    public required string Text { get; init; }
}

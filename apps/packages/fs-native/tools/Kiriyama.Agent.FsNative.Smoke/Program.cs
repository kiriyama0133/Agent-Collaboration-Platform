using System.Text.Json.Nodes;
using Kiriyama.Agent.FsNative;
using Kiriyama.Agent.NativeToolSdk;
using Microsoft.Extensions.Logging.Abstractions;

// fs-native 的端到端自检：清单 → 参数校验 → 六个工具执行 → 边界拒绝。
// 每个断言只关心「模型会看到什么」，不测内部实现——那才是有契约意义的部分。

var failures = new List<string>();

void Check(string label, bool ok, string? detail = null)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {label}{(detail is null ? "" : $"  → {detail}")}");
    if (!ok) failures.Add(label);
}

var root = Path.Combine(Path.GetTempPath(), "fs-native-smoke");
if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
Directory.CreateDirectory(Path.Combine(root, "src"));
Directory.CreateDirectory(Path.Combine(root, "node_modules", "left-pad"));
await File.WriteAllTextAsync(Path.Combine(root, "README.md"), "# demo\n\n第一行\n");
await File.WriteAllTextAsync(Path.Combine(root, "src", "main.cs"), "class A {}\nclass B {}\nclass B {}\n");

var plugin = new FsNativePlugin();
var context = new AgentToolContext
{
    WorkspaceDir = root,
    Logger = NullLogger.Instance,
    Config = new JsonObject { ["maxReadChars"] = 8, ["maxListedEntries"] = 50 },
};

var tools = plugin.Tools;
Task<AgentToolResult> Call(string name, string? json = null) =>
    tools.Single(tool => tool.Name == name)
        .InvokeAsync(json is null ? null : JsonNode.Parse(json), context);

async Task<string> Failure(string name, string json)
{
    try
    {
        return $"未拒绝：{(await Call(name, json)).Content}";
    }
    catch (AgentToolException ex)
    {
        return ex.Message;
    }
}

// 1) 清单
var manifest = plugin.Manifest("lib/Kiriyama.Agent.FsNative.dll");
Check("工具数量为 6", tools.Count == 6, string.Join(",", tools.Select(tool => tool.Name)));
Check("工具名按名字排序", tools.Select(tool => tool.Name).SequenceEqual(tools.Select(tool => tool.Name).Order()));
Check("runtime=native", manifest.Runtime == "native");
Check("guid 与 id@version 对应", manifest.PluginId == PluginGuid.For(manifest.Id, manifest.Version), manifest.PluginId);
Check("每个工具都指向程序集", manifest.Tools.All(entry => entry.File == "lib/Kiriyama.Agent.FsNative.dll"));
// 工作区路径由宿主调用时传入，本插件不读任何别的插件。
// 声明依赖会让宿主在安装/启用时弹「缺少 com.kiriyama.fs」的假警告，所以必须是空的。
Check("没有前置依赖", manifest.Dependencies.Count == 0, string.Join(",", manifest.Dependencies.Select(dependency => dependency.Id)));

// 2) Schema：可选参数不能带 null 分支，否则严格模式端点会拒掉整个函数声明
var listSchema = (JsonObject)tools.Single(tool => tool.Name == "fs_native_list_dir").ParametersSchema;
var listPath = (JsonObject)listSchema["properties"]!["path"]!;
Check("可选参数不带 null 类型", listPath["type"]?.GetValue<string>() == "string", listPath.ToJsonString());
Check("参数说明来自 [Description]", listPath["description"]?.GetValue<string>().Length > 0);

// 3) 列目录：隐藏依赖目录，目录带 / 后缀
var listing = await Call("fs_native_list_dir");
Check("列根目录", listing.Content.Contains("src/", StringComparison.Ordinal), listing.Content.Replace("\n", " | "));
Check("隐藏 node_modules", !listing.Content.Contains("node_modules", StringComparison.Ordinal));
Check("标注被隐藏的条目", listing.Content.Contains("dependency/build entries hidden", StringComparison.Ordinal));

// 4) 读文件：头部带行数，超限截断并标注
var read = await Call("fs_native_read_file", """{"path":"/README.md"}""");
Check("读文件带头部", read.Content.StartsWith("/README.md · 4 lines", StringComparison.Ordinal), read.Content.Replace("\n", "\\n"));
Check("超限截断有标记", read.Content.Contains("more chars]", StringComparison.Ordinal), read.Content.Replace("\n", "\\n"));

// 5) 写入：父目录不存在要拒，成功要带 change
Check("父目录不存在被拒", (await Failure("fs_native_write_file", """{"path":"/nope/a.txt","content":"x"}"""))
    .Contains("父目录不存在", StringComparison.Ordinal));
var write = await Call("fs_native_write_file", """{"path":"/src/new.txt","content":"a\nb"}""");
Check("写入成功并带 diff", write.Change is { Before: "" } && write.Content.StartsWith("Created", StringComparison.Ordinal), write.Content);

// 6) 编辑：唯一匹配 / 多处匹配 / 找不到 / replace_all
var edit = await Call("fs_native_edit_file", """{"path":"/src/new.txt","old_string":"b","new_string":"c"}""");
Check("唯一匹配替换", edit.Change?.After == "a\nc" && edit.Content.StartsWith("Replaced 1", StringComparison.Ordinal), edit.Content);
Check("多处匹配被拒", (await Failure("fs_native_edit_file",
    """{"path":"/src/main.cs","old_string":"class B {}","new_string":"class C {}"}"""))
    .Contains("出现了 2 次", StringComparison.Ordinal));
var editAll = await Call("fs_native_edit_file",
    """{"path":"/src/main.cs","old_string":"class B {}","new_string":"class C {}","replace_all":true}""");
Check("replace_all 全替换", editAll.Content.StartsWith("Replaced 2", StringComparison.Ordinal), editAll.Content);
Check("找不到 old_string 被拒", (await Failure("fs_native_edit_file",
    """{"path":"/src/main.cs","old_string":"不存在","new_string":"x"}"""))
    .Contains("先用 fs_native_read_file", StringComparison.Ordinal));

// 7) 路径边界：.. 不是「解析后仍在根内」，而是直接拒绝
Check("拒绝 ..", (await Failure("fs_native_read_file", """{"path":"/../../etc/passwd"}"""))
    .Contains("路径不能包含", StringComparison.Ordinal));
Check("拒绝反斜杠", (await Failure("fs_native_read_file", """{"path":"/src\\main.cs"}"""))
    .Contains("非法字符", StringComparison.Ordinal));
Check("目录当文件读被拒", (await Failure("fs_native_read_file", """{"path":"/src"}"""))
    .Contains("这是个目录", StringComparison.Ordinal));

// 8) 建目录与删除
var created = await Call("fs_native_create_dir", """{"path":"/deep/nested/dir"}""");
Check("递归建目录", Directory.Exists(Path.Combine(root, "deep", "nested", "dir")), created.Content);
var deleted = await Call("fs_native_delete_entry", """{"path":"/src/new.txt"}""");
Check("删文件带改动前内容", deleted.Change?.Before == "a\nc" && !File.Exists(Path.Combine(root, "src", "new.txt")), deleted.Content);
Check("删根被拒", (await Failure("fs_native_delete_entry", """{"path":"/"}"""))
    .Contains("不能删除根目录", StringComparison.Ordinal));
Check("删不存在的条目被拒", (await Failure("fs_native_delete_entry", """{"path":"/ghost"}"""))
    .Contains("不存在", StringComparison.Ordinal));

Console.WriteLine();
Console.WriteLine(failures.Count == 0
    ? $"全部通过（工作区 {root}）。"
    : $"失败 {failures.Count} 项：{string.Join("; ", failures)}");

return failures.Count == 0 ? 0 : 1;

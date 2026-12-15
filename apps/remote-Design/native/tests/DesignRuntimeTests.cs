using System.Text.Json;
using Maf.Design.Application;
using Maf.Design.Domain;
using Maf.Design.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Maf.Design.Tests;

public sealed class DesignRuntimeTests
{
    [Fact]
    public void ClientToolBroker_IsolatesToolsPerCanvasOnSameConnection()
    {
        var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
        broker.Register("wc:1", "openpencil:canvas-a", [Decl("pencil_draw_frame"), Decl("9invalid")]);
        broker.Register("wc:1", "openpencil:canvas-b", [Decl("pencil_export_svg")]);

        var toolsA = broker.Resolve("wc:1", "openpencil:canvas-a");
        var toolsB = broker.Resolve("wc:1", "openpencil:canvas-b");

        Assert.Single(toolsA);
        Assert.Equal("pencil_draw_frame", toolsA[0].Definition.Name);
        Assert.Single(toolsB);
        Assert.Equal("pencil_export_svg", toolsB[0].Definition.Name);
        Assert.Empty(broker.Resolve("wc:1", "openpencil:canvas-c"));
    }

    [Fact]
    public void DeriveTitle_StripsOpenPencilCanvasContextSuffix()
    {
        var raw = "画一个登录页卡片\n\n[当前 OpenPencil 画布：首页 (c1)，开始绘制前请先按需调用 pencil_get_style_guide 读取对应风格规范]";
        Assert.Equal("画一个登录页卡片", SessionService.DeriveTitle(raw));
    }

    [Fact]
    public async Task DesignSession_IsolatesByCanvasIdInSqlite()
    {
        Assert.Throws<InputValidationException>(() => DesignSession.Create("", "title", "gpt-4o"));

        var tempDir = Path.Combine(Path.GetTempPath(), "maf-design-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            await store.InsertAsync(DesignSession.Create("openpencil:c1", "Canvas 1", "gpt-4o"));
            await store.InsertAsync(DesignSession.Create("openpencil:c2", "Canvas 2", "gpt-4o"));

            var c1List = await store.ListAsync("openpencil:c1");
            Assert.Single(c1List);
            Assert.Equal("Canvas 1", c1List[0].Title);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static ClientToolDeclaration Decl(string name, string schema = """{"type":"object","properties":{}}""")
        => new(name, $"desc {name}", JsonDocument.Parse(schema).RootElement.Clone());
}

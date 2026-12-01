using System.Text.Json;
using MafService.Application.Agent;
using MafService.Infrastructure.Agent;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MafService.UnitTests.Agent;

public sealed class ClientToolBrokerTests
{
    private const string Connection = "conn-1";
    private const string Agent = "p_test";

    [Fact]
    public void Resolve_ReturnsEmpty_WhenConnectionNeverRegistered()
    {
        var broker = CreateBroker();

        Assert.Empty(broker.Resolve(Connection, Agent));
    }

    [Fact]
    public void Resolve_ReturnsEmpty_WhenAgentDoesNotOwnTheConnection()
    {
        var broker = CreateBroker();
        broker.Register(Connection, Agent, [Declaration("read_file")]);

        // 同一连接上的另一类会话（例如 Chat 的默认 agent）不能看到文件工具
        Assert.Empty(broker.Resolve(Connection, "maf-assistant"));
        Assert.Empty(broker.Resolve(Connection, null));
        Assert.Single(broker.Resolve(Connection, Agent));
    }

    [Fact]
    public void Register_DropsEverything_WhenAgentIsMissing()
    {
        var broker = CreateBroker();
        broker.Register(Connection, "  ", [Declaration("read_file")]);

        // 没有归属就不知道会注入到谁的会话，只能整表丢弃
        Assert.Empty(broker.Resolve(Connection, Agent));
    }

    [Fact]
    public void Register_DropsDeclarationsThatWouldPoisonThePrompt()
    {
        var broker = CreateBroker();

        broker.Register(
            Connection,
            Agent,
            [
                Declaration("read_file"),
                Declaration("2fast"),                                   // 数字开头
                Declaration("no_description", description: "   "),
                Declaration("not_an_object", schema: """{"type":"string"}"""),
            ]);

        var names = broker.Resolve(Connection, Agent).Select(tool => tool.Definition.Name).ToList();

        Assert.Equal(["read_file"], names);
    }

    [Fact]
    public async Task RequestAsync_ReturnsWhatTheFrontendSubmitted()
    {
        var broker = CreateBroker();
        broker.Register(Connection, Agent, [Declaration("read_file")]);

        var pending = broker.RequestAsync(Connection, "call_1", "read_file", null, CancellationToken.None);

        Assert.True(broker.TryComplete(Connection, "call_1", "file content", failed: false));

        var result = await pending;
        Assert.Equal("file content", result.Result);
        Assert.False(result.Failed);
    }

    [Fact]
    public async Task Unregister_FailsEveryPendingCallImmediately()
    {
        var broker = CreateBroker();
        broker.Register(Connection, Agent, [Declaration("read_file")]);

        var first = broker.RequestAsync(Connection, "call_1", "read_file", null, CancellationToken.None);
        var second = broker.RequestAsync(Connection, "call_2", "read_file", null, CancellationToken.None);

        broker.Unregister(Connection);

        // 不抛异常而是回失败结果：整个 turn 不该因为前端掉线就断掉
        Assert.True((await first).Failed);
        Assert.True((await second).Failed);
        Assert.Empty(broker.Resolve(Connection, Agent));
    }

    [Fact]
    public async Task RequestAsync_FailsFast_WhenConnectionIsGone()
    {
        var broker = CreateBroker();

        var result = await broker.RequestAsync(Connection, "call_1", "read_file", null, CancellationToken.None);

        Assert.True(result.Failed);
    }

    [Fact]
    public void TryComplete_ReturnsFalse_ForUnknownCallId()
    {
        var broker = CreateBroker();
        broker.Register(Connection, Agent, [Declaration("read_file")]);

        // 未知 id 必须能被识别出来，否则「trace 停在执行中」会变成悬案
        Assert.False(broker.TryComplete(Connection, "never-issued", "x", failed: false));
    }

    private static ClientToolBroker CreateBroker() => new(NullLogger<ClientToolBroker>.Instance);

    private static ClientToolDeclaration Declaration(
        string name,
        string? description = null,
        string schema = """{"type":"object","properties":{}}""")
        => new(name, description ?? $"description of {name}", JsonDocument.Parse(schema).RootElement.Clone());
}

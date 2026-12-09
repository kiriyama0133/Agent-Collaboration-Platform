using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Permissions;

namespace Kiriyama.AgentDesktop.Bridge.Handlers;

/// <summary>
/// 权限账本的读写。
///
/// 单独开一组方法，是因为「谁能在什么时候改授权」和「谁能使用授权」必须分权：
/// 申请权限走各领域的 <c>WithPermission</c>，只有设置页才走这里。
/// 把「允许自己给自己授权」暴露给微应用本身，整套确认就没有意义了。
/// </summary>
public sealed class PermissionBridgeHandler : IBridgeHandler
{
    private readonly PermissionStore _store;
    private readonly PermissionService _service;

    public PermissionBridgeHandler(PermissionStore store, PermissionService service)
    {
        _store = store;
        _service = service;
    }

    public bool CanHandle(string method) => method.StartsWith("permissions.", StringComparison.Ordinal);

    public async Task<BridgeOutcome> HandleAsync(string method, JsonNode? parameters)
    {
        switch (method)
        {
            case "permissions.list":
                return BridgeOutcome.Success(await _store.SnapshotAsync());

            case "permissions.revoke":
            {
                // 撤销 = 把该主体的整本记录删掉，下次调用会重新询问。
                // 不做「改成 denied」的原因是：denied 是用户明确拒绝的终态，
                // 而撤销的语义是「回到未询问」，两者在 UI 上要能区分。
                var subject = BridgeJson.Text(parameters, "subject") ?? "";
                if (string.IsNullOrEmpty(subject))
                {
                    return BridgeOutcome.Failure("invalid_request", "缺少 subject");
                }

                await _store.ForgetAsync(subject);
                return BridgeOutcome.Success(null);
            }

            case "permissions.request":
            {
                var subject = BridgeJson.Text(parameters, "subject") ?? "";
                var displayName = BridgeJson.Text(parameters, "subjectName") ?? subject;
                var kindTag = BridgeJson.Text(parameters, "kind") ?? "";
                var reason = BridgeJson.Text(parameters, "reason") ?? "该操作需要你的确认。";

                if (!PermissionKinds.TryParse(kindTag, out var kind))
                {
                    return BridgeOutcome.Failure("invalid_request", $"未知的权限标识：{kindTag}");
                }

                var granted = await _service.EnsureAsync(
                    string.IsNullOrEmpty(subject) ? PermissionService.HostSubject : subject,
                    displayName,
                    kind,
                    reason);

                return BridgeOutcome.Success(new { granted });
            }

            default:
                return BridgeOutcome.Failure("invalid_request", $"未知的权限方法：{method}");
        }
    }
}

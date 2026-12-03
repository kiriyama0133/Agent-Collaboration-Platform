namespace MafService.Application.Mcp;

public sealed record McpPluginConfigField(
    string Key,
    string Label,
    bool Required = false,
    bool Secret = false,
    string? Placeholder = null,
    string? DefaultValue = null);

public sealed record McpPluginDescriptor(
    string Id,
    string DisplayName,
    string Description,
    IReadOnlyList<string> SupportedTransports,
    string? DefaultEndpoint,
    IReadOnlyList<McpPluginConfigField> ConfigFields);

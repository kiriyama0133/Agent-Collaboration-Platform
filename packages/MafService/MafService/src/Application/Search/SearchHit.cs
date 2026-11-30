namespace MafService.Application.Search;

// 一条检索结果。Text 由服务商决定取摘要还是快照，调用方当作纯文本用
public sealed record SearchHit(
    string Title,
    string Url,
    string Text,
    string? Site,
    string? Published);

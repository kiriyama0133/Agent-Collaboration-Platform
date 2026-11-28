using MafService.Contracts.OpenAI;
using Microsoft.Extensions.AI;

namespace MafService.Application.Services;

/// <summary>
/// Represents a hot-swappable <see cref="IChatClient"/> managed by <see cref="Interfaces.IAPIProviderFactory"/>.
/// </summary>
public interface IDynamicChatClient : IChatClient
{
    CustomOpenAIConfig CurrentConfig { get; }

    void UpdateConfig(CustomOpenAIConfig newConfig);
}

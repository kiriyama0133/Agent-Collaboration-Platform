using System;
using System.Collections.Generic;
using System.Text;
using MafService.Contracts.OpenAI;
using Microsoft.Extensions.AI;

namespace MafService.Application.Interfaces;

public interface IAPIProviderFactory
{
    IChatClient CreateClient(string providerName, string modelId);
    IChatClient CreateCustomOpenAICompatibleClient(CustomOpenAIConfig config);
}

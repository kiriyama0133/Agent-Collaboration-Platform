using System;
using System.Collections.Generic;
using System.Text;

namespace MafService.Contracts.OpenAI;

public class CustomOpenAIConfig
{
    public required string Endpoint { get; init; }
    public required string ApiKey { get; init; }
    public required string ModelId { get; init; }
    public TimeSpan? NetworkTimeout { get; init; }
}
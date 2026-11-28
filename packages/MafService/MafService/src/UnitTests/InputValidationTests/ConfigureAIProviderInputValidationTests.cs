using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Exceptions;
using Xunit;

namespace MafService.UnitTests.InputValidationTests;

public sealed class ConfigureAIProviderInputValidationTests
{
    [Fact]
    public void GivenNullEndpoint_InputNotCreated_ThrowsInputValidationException()
    {
        var ex = Assert.Throws<InputValidationException>(
            () => new ConfigureAIProviderInput(null, "sk-test", "gpt-4o-mini"));

        Assert.Contains("endpoint", ex.Message);
    }

    [Fact]
    public void GivenInvalidEndpointUri_InputNotCreated_ThrowsInputValidationException()
    {
        var ex = Assert.Throws<InputValidationException>(
            () => new ConfigureAIProviderInput("not-a-valid-url", "sk-test", "gpt-4o-mini"));

        Assert.Contains("endpoint", ex.Message);
    }

    [Fact]
    public void GivenEmptyApiKey_InputNotCreated_ThrowsInputValidationException()
    {
        var ex = Assert.Throws<InputValidationException>(
            () => new ConfigureAIProviderInput("https://api.openai.com/v1", string.Empty, "gpt-4o-mini"));

        Assert.Contains("apiKey", ex.Message);
    }

    [Fact]
    public void GivenEmptyModelId_InputNotCreated_ThrowsInputValidationException()
    {
        var ex = Assert.Throws<InputValidationException>(
            () => new ConfigureAIProviderInput("https://api.openai.com/v1", "sk-test", string.Empty));

        Assert.Contains("modelId", ex.Message);
    }

    [Fact]
    public void GivenValidData_InputCreated()
    {
        var actual = new ConfigureAIProviderInput(
            "https://api.deepseek.com/v1",
            "sk-test-key",
            "deepseek-chat");

        Assert.Equal("https://api.deepseek.com/v1", actual.Endpoint);
        Assert.Equal("sk-test-key", actual.ApiKey);
        Assert.Equal("deepseek-chat", actual.ModelId);
    }
}

using System.Text;
using MafService.AcceptanceTests.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MafService.AcceptanceTests.V1;

public sealed class SunnyDayTests(AcceptanceWebApplicationFactory factory) : IClassFixture<AcceptanceWebApplicationFactory>
{
    private readonly WebApplicationFactory<Program> _factory = factory;

    [Fact]
    public async Task RegisterAndGetCustomerDetailsAsync()
    {
        var customerId = await RegisterAsync(100);
        await GetCustomerAsync(customerId);
    }

    [Fact]
    public async Task ConfigureAndGetAIProviderAsync()
    {
        var client = _factory.CreateClient();
        var payload = new
        {
            endpoint = "https://api.deepseek.com/v1",
            apiKey = "sk-test-deepseek-key",
            modelId = "deepseek-chat"
        };

        using var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
        var postResponse = await client.PostAsync("api/v1/AIProviders?api-version=1", content);
        postResponse.EnsureSuccessStatusCode();

        string getResponseString = await client.GetStringAsync("api/v1/AIProviders?api-version=1");
        Assert.Contains("https://api.deepseek.com/v1", getResponseString);
        Assert.Contains("deepseek-chat", getResponseString);
    }

    [Fact]
    public async Task AppendAndQueryConversationHistoryAsync()
    {
        var client = _factory.CreateClient();
        var conversationId = Guid.NewGuid();

        var item1 = new
        {
            role = "user",
            contentJson = """{"type":"message","text":"你好，请帮我设计 PostgreSQL JSONB 会话表"}""",
            title = "JSONB 会话架构讨论",
            agentId = "maf-assistant",
            modelId = "deepseek-flash"
        };

        var item2 = new
        {
            role = "assistant",
            contentJson = """{"type":"message","text":"已为您创建 Conversations 与 ConversationItems 两个聚合根"}""",
            agentId = "maf-assistant",
            modelId = "deepseek-flash"
        };

        using var content1 = new StringContent(JsonConvert.SerializeObject(item1), Encoding.UTF8, "application/json");
        var resp1 = await client.PostAsync($"api/v1/Conversations/{conversationId}/items?api-version=1", content1);
        resp1.EnsureSuccessStatusCode();

        using var content2 = new StringContent(JsonConvert.SerializeObject(item2), Encoding.UTF8, "application/json");
        var resp2 = await client.PostAsync($"api/v1/Conversations/{conversationId}/items?api-version=1", content2);
        resp2.EnsureSuccessStatusCode();

        string historyJson = await client.GetStringAsync($"api/v1/Conversations/{conversationId}?limit=10&api-version=1");
        var historyObj = JObject.Parse(historyJson);
        Assert.Equal(conversationId.ToString(), historyObj["conversation"]?["id"]?.Value<string>());
        Assert.Equal("JSONB 会话架构讨论", historyObj["conversation"]?["title"]?.Value<string>());
        Assert.Equal(2, historyObj["conversation"]?["lastSequence"]?.Value<int>());
        Assert.Equal(2, (historyObj["items"] as JArray)?.Count);
    }

    private async Task GetCustomerAsync(string customerId)
    {
        var client = _factory.CreateClient();
        string result = await client.GetStringAsync($"/api/v1/Customers/{customerId}?api-version=1");
        Assert.Contains(customerId, result);
    }

    private async Task<string> RegisterAsync(decimal initialAmount)
    {
        var client = _factory.CreateClient();
        var register = new
        {
            ssn = "8608179990",
            name = "Nocco Giovanni Emanuele",
            initialAmount
        };

        string registerData = JsonConvert.SerializeObject(register);
        using StringContent content = new StringContent(registerData, Encoding.UTF8, "application/json");

        var response = await client.PostAsync("api/v1/Customers?api-version=1", content);

        response.EnsureSuccessStatusCode();

        string responseString = await response.Content.ReadAsStringAsync();

        Assert.Contains("customerId", responseString);
        var customer = JsonConvert.DeserializeObject<JObject>(responseString);

        return customer?["customerId"]?.Value<string>() ?? string.Empty;
    }
}

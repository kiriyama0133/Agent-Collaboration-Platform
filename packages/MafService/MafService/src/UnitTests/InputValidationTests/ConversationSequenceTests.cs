using Xunit;

namespace MafService.UnitTests.InputValidationTests;

public sealed class ConversationSequenceTests
{
    [Fact]
    public void Conversation_NextSequence_IncrementsMonotonically()
    {
        var factory = TestFixture.Instance.EntityFactory;
        var conversation = factory.NewConversation("Test Session", "maf-assistant", "deepseek-flash");

        Assert.Equal(0, conversation.LastSequence);
        Assert.Equal(1, conversation.NextSequence());
        Assert.Equal(2, conversation.NextSequence());
        Assert.Equal(2, conversation.LastSequence);
    }
}

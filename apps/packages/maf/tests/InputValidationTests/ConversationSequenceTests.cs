using Maf.Infrastructure.PersistenceLayer.Storage;
using Xunit;

namespace Maf.UnitTests.InputValidationTests;

public sealed class ConversationSequenceTests
{
    [Fact]
    public void Conversation_NextSequence_IncrementsMonotonically()
    {
        var factory = new EntityFactory();
        var conversation = factory.NewConversation("Test Session", "maf-assistant", "deepseek-flash");

        Assert.Equal(0, conversation.LastSequence);
        Assert.Equal(1, conversation.NextSequence());
        Assert.Equal(2, conversation.NextSequence());
        Assert.Equal(2, conversation.LastSequence);
    }
}

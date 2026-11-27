using Xunit;

namespace MafService.UnitTests.UseCaseTests.Withdraws;

internal sealed class PositiveDataSetup : TheoryData<decimal, decimal>
{
    public PositiveDataSetup()
    {
        Add(100, 600);
    }
}
using Xunit;

namespace MafService.UnitTests.UseCaseTests.Transfers;

internal sealed class PositiveDataSetup : TheoryData<decimal, decimal>
{
    public PositiveDataSetup()
    {
        Add(100, 600);
        Add(200, 400);
    }
}
using DbPilot.Migrations;

namespace DbPilot.Tests.Migrations;

// JK's choice of which findings block a merge.
public class BlockingPolicyTests
{
    private static MigrationFinding F(string risk, string? allowedBecause = null) =>
        new("drop-column", Enum.Parse<Risk>(risk), "m.sql", 1, "dbo.T.C", "", "", allowedBecause);

    [Fact]
    public void By_default_only_high_risk_blocks()
    {
        Assert.Equal("High", BlockingPolicy.Default.ToString());
        Assert.True(BlockingPolicy.Blocks(F("High"), BlockingPolicy.Default));
        Assert.False(BlockingPolicy.Blocks(F("Medium"), BlockingPolicy.Default));
        Assert.False(BlockingPolicy.Blocks(F("Low"), BlockingPolicy.Default));
    }

    [Theory]
    [InlineData("Medium", "High", true)]
    [InlineData("Medium", "Medium", true)]
    [InlineData("Medium", "Low", false)]
    [InlineData("Low", "Low", true)]
    [InlineData("None", "High", false)]
    public void Fail_on_sets_the_lowest_risk_that_blocks(string failOn, string risk, bool blocks)
    {
        Assert.Equal(blocks, BlockingPolicy.Blocks(F(risk), Enum.Parse<FailOn>(failOn)));
    }

    [Fact]
    public void An_allowed_change_never_blocks()
    {
        Assert.False(BlockingPolicy.Blocks(F("High", "Unused since v2.3."), FailOn.Low));
    }
}

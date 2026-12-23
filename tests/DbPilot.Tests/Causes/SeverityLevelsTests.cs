using DbPilot.Causes;

namespace DbPilot.Tests.Causes;

// JK's part: the severity levels.
public class SeverityLevelsTests
{
    private static Severity Of(double share, Cause cause = Cause.LargeScan) =>
        new Finding { Cause = cause, Title = "", Explanation = "", Share = share }.Severity;

    [Theory]
    [InlineData(1.0, "High")]
    [InlineData(0.75, "High")]
    [InlineData(0.7499, "Medium")]
    [InlineData(0.40, "Medium")]
    [InlineData(0.3999, "Low")]
    [InlineData(0.25, "Low")]
    public void Severity_follows_the_share_of_the_plans_cost(double share, string expected)
    {
        Assert.Equal(expected, Of(share).ToString());
    }

    [Fact]
    public void A_missing_index_is_rated_by_sql_servers_estimate_of_the_gain()
    {
        // The missing index rule stores SQL Server's Impact, 99%, as the finding's share.
        Assert.Equal(Severity.High, Of(0.99, Cause.MissingIndex));
        Assert.Equal(Severity.Low, Of(0.30, Cause.MissingIndex));
    }

    [Fact]
    public void The_levels_sit_above_the_point_where_causes_are_reported_at_all()
    {
        Assert.True(SeverityLevels.Medium > CauseRules.MinimumShare);
        Assert.True(SeverityLevels.High > SeverityLevels.Medium);
    }
}

using DbPilot.Queries;

namespace DbPilot.Tests.Queries;

public class QueryTextTests
{
    [Theory]
    [InlineData("(@CityPart nvarchar(50))SELECT COUNT(*) FROM dbo.Orders", "SELECT COUNT(*) FROM dbo.Orders")]
    [InlineData("(@Year int,@Month int)SELECT 1", "SELECT 1")]
    [InlineData("(@Price decimal(10,2), @Id int)UPDATE x SET y = 1", "UPDATE x SET y = 1")]
    [InlineData("SELECT (1)", "SELECT (1)")]
    [InlineData("SELECT a,\r\n       b\r\nFROM   t", "SELECT a, b FROM t")]
    public void The_parameter_list_and_extra_spaces_are_removed(string text, string expected)
    {
        Assert.Equal(expected, QueryText.Summarise(text, 100));
    }

    [Fact]
    public void Long_text_is_cut_to_the_width_with_dots()
    {
        var summary = QueryText.Summarise("SELECT " + new string('x', 200), 20);

        Assert.Equal(20, summary.Length);
        Assert.EndsWith("...", summary);
    }

    [Theory]
    [InlineData(0.04, "0.0 ms")]
    [InlineData(0.4, "0.4 ms")]
    [InlineData(62.4, "62 ms")]
    [InlineData(1240, "1.24 s")]
    [InlineData(210_000, "3.5 min")]
    public void Durations_are_short_and_comparable(double milliseconds, string expected)
    {
        Assert.Equal(expected, Format.Duration(milliseconds));
    }
}

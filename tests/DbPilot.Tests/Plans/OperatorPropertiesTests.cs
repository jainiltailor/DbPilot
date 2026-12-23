using System.Xml.Linq;
using DbPilot.Plans;

namespace DbPilot.Tests.Plans;

// JK's part: reading EstimatedRowsRead from an operator.
public class OperatorPropertiesTests
{
    private static XElement RelOp(string attributes) =>
        XElement.Parse($"""<RelOp xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" NodeId="1" {attributes} />""");

    [Fact]
    public void The_rows_read_are_returned_as_a_number()
    {
        Assert.Equal(400000, OperatorProperties.EstimatedRowsRead(RelOp("""EstimateRows="8.1" EstimatedRowsRead="400000" """)));
    }

    [Fact]
    public void Fractions_in_scientific_notation_are_read_too()
    {
        Assert.Equal(1.5e6, OperatorProperties.EstimatedRowsRead(RelOp("""EstimatedRowsRead="1.5E+06" """)));
    }

    [Fact]
    public void A_missing_value_is_unknown_not_zero()
    {
        Assert.Null(OperatorProperties.EstimatedRowsRead(RelOp("""EstimateRows="1" """)));
    }

    [Fact]
    public void A_value_that_is_not_a_number_is_unknown()
    {
        Assert.Null(OperatorProperties.EstimatedRowsRead(RelOp("""EstimatedRowsRead="many" """)));
    }
}

using InspectRebar.Core;
using Xunit;

namespace InspectRebar.Tests;

public class BarSetsTests
{
    [Theory]
    [InlineData("PYR;role=hoop;key=hoop:support", null, "hoop")]
    [InlineData("PYR;role=tie_h;key=tie_h:1", null, "tie")]
    [InlineData("PYR;role=main", null, "main")]
    [InlineData("PYR;role=x;key=stair:F2B:3", null, "B")]
    [InlineData("PYR;role=x;key=footing:PIT1X:0", null, "PITX")]
    [InlineData("PYR;role=x;key=slab:TX:1", null, "TX")]
    [InlineData("", true, "main")]
    [InlineData(null, false, "hoop")]
    [InlineData(null, null, "other")]
    public void SetOfComment(string? comment, bool? standard, string expected) =>
        Assert.Equal(expected, BarSets.SetOf(comment, standard));

    [Fact]
    public void LabelsColoursOrder()
    {
        Assert.Equal("Sengkang", BarSets.Label("hoop"));
        Assert.Equal("Bawah X", BarSets.Label("BX"));
        Assert.Equal("ZZ", BarSets.Label("ZZ"));
        Assert.Equal("Dari kolom bawah", BarSets.Label("from:column_below"));
        Assert.Equal("Dari balok", BarSets.Label("from:beam"));
        Assert.Equal(((byte)255, (byte)213, (byte)0), BarSets.Color("from:slab", 3));
        Assert.Equal(((byte)224, (byte)32, (byte)44), BarSets.Color("hoop", 0));
        Assert.Equal(new[] { "main", "hoop", "BX", "TX" }, BarSets.Order(new[] { "TX", "hoop", "BX", "main", "hoop" }));
    }
}

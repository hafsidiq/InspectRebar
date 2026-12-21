using System.Collections.Generic;
using InspectRebar.Core;
using Xunit;

namespace InspectRebar.Tests;

public class RulesTests
{
    [Fact]
    public void ConcreteSeeThroughOnlyWithRebar()
    {
        Assert.Equal(60, Rules.ConcreteTransparency(new InspectSettings()));
        Assert.Equal(0, Rules.ConcreteTransparency(new InspectSettings(ShowRebar: false, ShowFormwork: false)));
        Assert.Equal(100, Rules.ConcreteTransparency(new InspectSettings(ConcreteTransparency: 140)));
    }

    [Theory]
    [InlineData(0, true, 1)]
    [InlineData(0, false, 0)]
    [InlineData(55, true, 55)]
    [InlineData(-5, false, 0)]
    public void OverrideLevel(int value, bool context, int expected) =>
        Assert.Equal(expected, Rules.OverrideLevel(value, context));

    [Theory]
    [InlineData("60", 60)]
    [InlineData(" 60 % ", 60)]
    [InlineData("60,6", 61)]
    [InlineData("150", 100)]
    [InlineData("abc", 7)]
    [InlineData(null, 7)]
    public void ParsePercent(string? text, int expected) => Assert.Equal(expected, Rules.ParsePercent(text, 7));

    [Fact]
    public void ViewNamePerUser()
    {
        Assert.Equal("Inspect Rebar - hafidz", Rules.ViewName(" hafidz "));
        Assert.Equal("Inspect Rebar - user", Rules.ViewName(""));
    }

    [Fact]
    public void VisibleAndHiddenLayers()
    {
        var ids = new Dictionary<Layer, List<long>> { [Layer.Concrete] = new() { 1, 2 }, [Layer.Rebar] = new() { 3 } };
        var s = new InspectSettings(ShowRebar: false);
        Assert.Equal(new long[] { 1, 2 }, Rules.Visible(s, ids));
        Assert.Equal(new long[] { 3 }, Rules.Hidden(s, ids));
        Assert.True(Rules.KeepsModel(s));
        Assert.False(Rules.KeepsModel(new InspectSettings(ShowSurrounding: false)));
        Assert.True(Rules.KeepsModel(new InspectSettings(ShowSurrounding: false, Target: Target.ActiveView)));
    }

    [Fact]
    public void BarWeight()
    {
        Assert.Equal(2.984, Rules.KgPerM(22), 3);   // D22 = 2.98 kg/m
        Assert.Equal("D13", Rules.BarLabel(12.7));
    }

    [Fact]
    public void TakeoffGroupsByDiameter()
    {
        var t = Takeoff.From(2.0, new[] { new BarLine(22, 10), new BarLine(10, 20), new BarLine(22.0001, 5) });
        Assert.Equal(2, t.PerBar.Count);
        Assert.Equal("D10", t.PerBar[0].Bar);
        Assert.Equal(15, t.PerBar[1].LengthM, 6);
        Assert.Equal(t.TotalKg / 2.0, t.Ratio, 9);
        Assert.Equal(0, Takeoff.From(0, new BarLine[0]).Ratio);
    }

    [Theory]
    [InlineData("v0.2.0", true)]
    [InlineData("0.1.0", false)]
    [InlineData("v0.1.1-beta.1", true)]
    [InlineData("nonsense", false)]
    [InlineData(null, false)]
    public void UpdateNewer(string? tag, bool newer) =>
        Assert.Equal(newer, Versions.IsNewer(tag, new System.Version(0, 1, 0)));

    [Theory]
    [InlineData("D10@100/150 + pengikat silang D8@150 (4x4)", "hoop", 10)]
    [InlineData("D10@100/150 + pengikat silang D8@150 (4x4)", "tie_h", 8)]
    [InlineData("D10@150(2)", "hoop", 10)]
    [InlineData("T: D13@100 | L: D13@150", "hoop", 13)]
    [InlineData(null, "hoop", 0)]
    public void TransverseDiameter(string? spec, string role, double d) => Assert.Equal(d, Rules.TransverseDiameter(spec, role));

    [Fact]
    public void ClipToBoxCases()
    {
        (double, double, double) lo = (0, 0, 0), hi = (1, 1, 1);
        Assert.Null(Rules.ClipToBox((2, 2, 2), (3, 3, 3), lo, hi));                         // outside
        Assert.Equal(((0.2, 0.5, 0.5), (0.8, 0.5, 0.5)), Rules.ClipToBox((0.2, 0.5, 0.5), (0.8, 0.5, 0.5), lo, hi)); // inside
        var one = Rules.ClipToBox((0.5, 0.5, -1), (0.5, 0.5, 0.5), lo, hi)!.Value;           // enters through the bottom
        Assert.Equal(0, one.A.Z, 9); Assert.Equal(0.5, one.B.Z, 9);
        var two = Rules.ClipToBox((-1, 0.5, 0.5), (2, 0.5, 0.5), lo, hi)!.Value;             // through both sides
        Assert.Equal(0, two.A.X, 9); Assert.Equal(1, two.B.X, 9);
    }

    [Fact]
    public void ClipAboveCases()
    {
        Assert.Null(Rules.ClipAbove((0, 0, 0), (0, 0, 1), 2));
        Assert.Equal(((0, 0, 3.0), (0, 0, 4.0)), Rules.ClipAbove((0, 0, 3), (0, 0, 4), 2));
        var c = Rules.ClipAbove((0, 0, 0), (0, 0, 4), 2)!.Value;
        Assert.Equal(2, c.A.Z, 9); Assert.Equal(4, c.B.Z, 9);
    }
}

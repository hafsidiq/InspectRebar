using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Inspect3D.Core;

/// <summary>Layers the window can show.</summary>
public enum Layer { Concrete, Rebar, Surrounding }

/// <summary>Where the inspection is shown.</summary>
public enum Target { InspectView, ActiveView }

/// <summary>Display settings of one inspection; typed by the user and applied on "Apply".</summary>
public sealed record InspectSettings(
    bool ShowConcrete = true, bool ShowRebar = true, bool ShowSurrounding = true,
    int ConcreteTransparency = 60, int RebarTransparency = 0, int OtherTransparency = 70,
    string Style = "ShadingWithEdges", string Detail = "Fine", Target Target = Target.InspectView,
    bool RebarSolid = true);

/// <summary>Pure rules of Inspect 3D (no Revit types), covered by the tests.</summary>
public static class Rules
{
    /// <summary>Section box margin around the hosts, in feet (300 mm).</summary>
    public const double BoxMarginFt = 300.0 / 304.8;

    public const double SteelDensity = 7850.0;   // kg/m3

    public static readonly (string Key, string Label)[] Styles =
    {
        ("Realistic", "Realistic"), ("Shaded", "Shaded"), ("ShadingWithEdges", "Shaded + edges"),
        ("FlatColors", "Consistent Colors"), ("HLR", "Hidden Line"), ("Wireframe", "Wireframe"),
    };

    public static readonly (string Key, string Label)[] Details =
    {
        ("Fine", "Fine"), ("Medium", "Medium"), ("Coarse", "Coarse"),
    };

    /// <summary>Clamp a percentage to 0..100.</summary>
    public static int Clamp(int value) => Math.Max(0, Math.Min(100, value));

    /// <summary>Concrete transparency: the typed level while rebar is shown with it, else opaque.</summary>
    public static int ConcreteTransparency(InspectSettings s) =>
        s.ShowConcrete && s.ShowRebar ? Clamp(s.ConcreteTransparency) : 0;

    /// <summary>Surface transparency to set as an element override. Revit treats an override of 0 % as
    /// "no override", so a view-wide see-through filter would win: 0 becomes 1 % (looks solid).</summary>
    public static int OverrideLevel(int value, bool contextFilter)
    {
        value = Clamp(value);
        return contextFilter ? Math.Max(1, value) : value;
    }

    /// <summary>Typed percentage ("60", "60 %", "60,5") to 0..100; anything else gives the fallback.</summary>
    public static int ParsePercent(string? text, int fallback)
    {
        var t = (text ?? "").Replace("%", "").Replace(',', '.').Trim();
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? (int)Math.Round(Math.Max(0, Math.Min(100, v)))
            : fallback;
    }

    /// <summary>Name of the dedicated 3D view of a Revit user.</summary>
    public static string ViewName(string? user) =>
        "Inspect 3D - " + (string.IsNullOrWhiteSpace(user) ? "user" : user!.Trim());

    /// <summary>Ids of the ticked layers (isolated in the Inspect view).</summary>
    public static List<long> Visible(InspectSettings s, IReadOnlyDictionary<Layer, List<long>> ids) =>
        Pick(ids, l => Shown(s, l));

    /// <summary>Ids of the unticked layers (hidden when the rest of the model stays).</summary>
    public static List<long> Hidden(InspectSettings s, IReadOnlyDictionary<Layer, List<long>> ids) =>
        Pick(ids, l => !Shown(s, l));

    /// <summary>True when the rest of the model stays in the view (active view, or "Surrounding" ticked).</summary>
    public static bool KeepsModel(InspectSettings s) => s.Target == Target.ActiveView || s.ShowSurrounding;

    private static bool Shown(InspectSettings s, Layer l) => l switch
    {
        Layer.Concrete => s.ShowConcrete,
        Layer.Rebar => s.ShowRebar,
        _ => s.ShowSurrounding,
    };

    private static List<long> Pick(IReadOnlyDictionary<Layer, List<long>> ids, Func<Layer, bool> take)
    {
        var out_ = new List<long>();
        foreach (var layer in new[] { Layer.Concrete, Layer.Rebar })
            if (take(layer) && ids.TryGetValue(layer, out var list))
                foreach (var id in list)
                    if (!out_.Contains(id)) out_.Add(id);
        return out_;
    }

    /// <summary>Weight per metre of a round bar of diameter d (mm): pi/4 d^2 x 7850.</summary>
    public static double KgPerM(double diameterMm) => Math.PI / 4 * Math.Pow(diameterMm / 1000.0, 2) * SteelDensity;

    /// <summary>Bar label: "D22" (whole millimetres).</summary>
    public static string BarLabel(double diameterMm) => "D" + Math.Round(diameterMm).ToString(CultureInfo.InvariantCulture);
}

/// <summary>One rebar element: diameter (mm) and total bar length of all its bars (m).</summary>
public sealed record BarLine(double DiameterMm, double TotalLengthM);

/// <summary>Take-off of the inspected hosts.</summary>
public sealed record Takeoff(double VolumeM3, IReadOnlyList<(string Bar, double LengthM, double Kg)> PerBar)
{
    public double TotalKg => PerBar.Sum(r => r.Kg);
    public double Ratio => VolumeM3 > 0 ? TotalKg / VolumeM3 : 0;

    public static Takeoff From(double volumeM3, IEnumerable<BarLine> bars)
    {
        var rows = bars.GroupBy(b => Math.Round(b.DiameterMm))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var len = g.Sum(b => b.TotalLengthM);
                return (Rules.BarLabel(g.Key), len, len * Rules.KgPerM(g.Key));
            })
            .ToList();
        return new Takeoff(volumeM3, rows);
    }
}

/// <summary>Version compare for the update check ("v0.2.0" > "0.1.3").</summary>
public static class Versions
{
    public static Version? Parse(string? tag)
    {
        var t = (tag ?? "").Trim().TrimStart('v', 'V');
        var cut = t.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) t = t[..cut];
        return Version.TryParse(t, out var v) ? v : null;
    }

    public static bool IsNewer(string? latestTag, Version current)
    {
        var latest = Parse(latestTag);
        return latest is not null && latest > current;
    }
}

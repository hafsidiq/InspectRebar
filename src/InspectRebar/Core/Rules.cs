using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace InspectRebar.Core;

/// <summary>Layers the window can show.</summary>
public enum Layer { Concrete, Rebar, Formwork, Surrounding }

/// <summary>Where the inspection is shown.</summary>
public enum Target { InspectView, ActiveView }

/// <summary>Display settings of one inspection; typed by the user and applied on "Apply".</summary>
public sealed record InspectSettings(
    bool ShowConcrete = true, bool ShowRebar = true, bool ShowSurrounding = true,
    int ConcreteTransparency = 60, int RebarTransparency = 0, int OtherTransparency = 70,
    string Style = "ShadingWithEdges", string Detail = "Fine", Target Target = Target.InspectView,
    bool RebarSolid = true, bool ColorBySet = true, IReadOnlyCollection<string>? HiddenSets = null,
    bool ShowFormwork = true, int FormworkTransparency = 0, bool Solid3D = true)
{
    public bool SetShown(string set) => HiddenSets is null || !HiddenSets.Contains(set);
}

/// <summary>Pure rules of Inspect Rebar (no Revit types), covered by the tests.</summary>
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
        s.ShowConcrete && (s.ShowRebar || s.ShowFormwork) ? Clamp(s.ConcreteTransparency) : 0;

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
        "Inspect Rebar - " + (string.IsNullOrWhiteSpace(user) ? "user" : user!.Trim());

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
        Layer.Formwork => s.ShowFormwork,
        _ => s.ShowSurrounding,
    };

    private static List<long> Pick(IReadOnlyDictionary<Layer, List<long>> ids, Func<Layer, bool> take)
    {
        var out_ = new List<long>();
        foreach (var layer in new[] { Layer.Concrete, Layer.Rebar, Layer.Formwork })
            if (take(layer) && ids.TryGetValue(layer, out var list))
                foreach (var id in list)
                    if (!out_.Contains(id)) out_.Add(id);
        return out_;
    }

    /// <summary>Part of segment p0-p1 inside the box [min, max] (Liang-Barsky), or null when it misses the box.</summary>
    public static ((double X, double Y, double Z) A, (double X, double Y, double Z) B)? ClipToBox(
        (double X, double Y, double Z) p0, (double X, double Y, double Z) p1,
        (double X, double Y, double Z) min, (double X, double Y, double Z) max)
    {
        double t0 = 0, t1 = 1;
        var d = (X: p1.X - p0.X, Y: p1.Y - p0.Y, Z: p1.Z - p0.Z);
        bool Edge(double p, double q)
        {
            if (Math.Abs(p) < 1e-12) return q >= 0;
            var r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
        if (!(Edge(-d.X, p0.X - min.X) && Edge(d.X, max.X - p0.X) && Edge(-d.Y, p0.Y - min.Y) && Edge(d.Y, max.Y - p0.Y)
              && Edge(-d.Z, p0.Z - min.Z) && Edge(d.Z, max.Z - p0.Z)) || t1 - t0 < 1e-9)
            return null;
        return ((p0.X + t0 * d.X, p0.Y + t0 * d.Y, p0.Z + t0 * d.Z), (p0.X + t1 * d.X, p0.Y + t1 * d.Y, p0.Z + t1 * d.Z));
    }

    /// <summary>Part of segment p0-p1 at or above height z (pyRebar element_inspect.clip_above), or null.</summary>
    public static ((double X, double Y, double Z) A, (double X, double Y, double Z) B)? ClipAbove(
        (double X, double Y, double Z) p0, (double X, double Y, double Z) p1, double z)
    {
        if (p0.Z < z && p1.Z < z) return null;
        if (p0.Z >= z && p1.Z >= z) return (p0, p1);
        var (low, high) = p0.Z < z ? (p0, p1) : (p1, p0);
        var t = (z - low.Z) / (high.Z - low.Z);
        var cut = (low.X + t * (high.X - low.X), low.Y + t * (high.Y - low.Y), z);
        return p0.Z < z ? (cut, high) : (high, cut);
    }

    /// <summary>Diameter (mm) of a stirrup / tie from pyRebar's PYR_Stirrup_Spec ("D10@100/150 + pengikat silang D8@150"):
    /// ties take the first diameter after "pengikat silang", stirrups the first one; 0 when none.</summary>
    public static double TransverseDiameter(string? spec, string? role)
    {
        if (string.IsNullOrWhiteSpace(spec)) return 0;
        var text = spec!;
        var cut = text.IndexOf("pengikat silang", StringComparison.OrdinalIgnoreCase);
        if ((role ?? "").StartsWith("tie") && cut >= 0) text = text.Substring(cut);
        var m = System.Text.RegularExpressions.Regex.Match(text, @"[DdØø]\s*(\d+(?:\.\d+)?)");
        return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
    }

    /// <summary>Make the bars of one host weigh exactly pyRebar's QTO: per diameter, the measured kg of the bars is
    /// scaled to pyRebar's kg (the split over sets follows the model); a diameter with no bar in the model becomes one
    /// "other" row; bars of a diameter pyRebar does not list weigh 0. The host total is then pyRebar's total.</summary>
    public static List<BarItem> MatchOfficial(IReadOnlyList<BarItem> bars, IReadOnlyDictionary<string, double> official, int host)
    {
        var out_ = new List<BarItem>();
        foreach (var g in bars.GroupBy(b => b.Bar))
        {
            if (!official.TryGetValue(g.Key, out var kg)) { out_.AddRange(g.Select(b => b with { Kg = 0 })); continue; }
            var measured = g.Sum(b => b.Kg);
            var len = g.Sum(b => b.LengthM);
            out_.AddRange(g.Select(b => b with
            {
                Kg = measured > 0 ? b.Kg / measured * kg : len > 0 ? b.LengthM / len * kg : kg / g.Count(),
            }));
        }
        foreach (var p in official)
            if (!bars.Any(b => b.Bar == p.Key))
                out_.Add(new BarItem(Autodesk.Revit.DB.ElementId.InvalidElementId, host, BarSets.Other, p.Key, 0, p.Value));
        return out_;
    }

    /// <summary>Colour (r, g, b) of the n-th bar diameter, in diameter order.</summary>
    public static (byte R, byte G, byte B) BarColor(int index)
    {
        var palette = new (byte, byte, byte)[]
        {
            (0xE5, 0x39, 0x35), (0xFF, 0xC1, 0x07), (0x29, 0xB6, 0xF6), (0x43, 0xA0, 0x47),
            (0xFF, 0x98, 0x00), (0xD8, 0x1B, 0x60), (0x7E, 0x57, 0xC2), (0x00, 0x89, 0x7B),
        };
        return palette[((index % palette.Length) + palette.Length) % palette.Length];
    }

    /// <summary>Weight per metre of a round bar of diameter d (mm): pi/4 d^2 x 7850.</summary>
    public static double KgPerM(double diameterMm) => Math.PI / 4 * Math.Pow(diameterMm / 1000.0, 2) * SteelDensity;

    /// <summary>Bar label: "D22" (whole millimetres).</summary>
    public static string BarLabel(double diameterMm) => "D" + Math.Round(diameterMm).ToString(CultureInfo.InvariantCulture);
}

/// <summary>One rebar element: diameter (mm) and total bar length of all its bars (m).</summary>
public sealed record BarLine(double DiameterMm, double TotalLengthM);

/// <summary>Take-off of the inspected hosts.</summary>
/// <summary>One row of the per-element table.</summary>
public sealed record ElementRow(string Name, double VolumeM3, double Kg, int RebarCount)
{
    public double Ratio => VolumeM3 > 0 ? Kg / VolumeM3 : 0;
}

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

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace InspectRebar.Core;

/// <summary>Bar sets ("Tulangan utama", "Sengkang", "Bawah X"...) read from the Comments pyRebar writes on its output
/// ("PYR;role=hoop;key=hoop:support"). Same names and colours as pyRebar's Inspect Element.</summary>
public static class BarSets
{
    public const string Main = "main", Hoop = "hoop", Other = "other", Formwork = "Bekisting";

    private static readonly HashSet<string> RoleHeads = new()
        { "main", "dowel", "hoop", "tie_h", "tie_v", "top", "bottom", "side", "tie", "hanger", "side_tie", "spiral", "coupler", "hcs" };

    /// <summary>Role sets in legend order, with their label.</summary>
    public static readonly (string Name, string Label)[] Roles =
    {
        ("main", "Tulangan utama"), ("dowel", "Dowel"), ("hoop", "Sengkang"), ("tie", "Ties"), ("top", "Balok atas"),
        ("bottom", "Balok bawah"), ("side", "Balok samping"), ("hanger", "Hanger"), ("side_tie", "Ties samping"),
        ("spiral", "Spiral"), ("coupler", "Coupler"), ("hcs", "Stek HCS"), (Other, "Lainnya"),
        ("from:column_below", "Dari kolom bawah"), ("from:column", "Dari kolom"), ("from:beam", "Dari balok"),
        ("from:slab", "Dari pelat"), ("from:footing", "Dari pondasi"), ("from:wall", "Dari dinding"),
        ("from:stair", "Dari tangga"), ("from:other", "Dari elemen lain"),
    };

    /// <summary>Source name of a neighbour element's category, for its "from:" set.</summary>
    public static string SourceOf(Autodesk.Revit.DB.BuiltInCategory? c) => c switch
    {
        Autodesk.Revit.DB.BuiltInCategory.OST_StructuralColumns => "column",
        Autodesk.Revit.DB.BuiltInCategory.OST_StructuralFraming => "beam",
        Autodesk.Revit.DB.BuiltInCategory.OST_Floors => "slab",
        Autodesk.Revit.DB.BuiltInCategory.OST_StructuralFoundation => "footing",
        Autodesk.Revit.DB.BuiltInCategory.OST_Walls => "wall",
        Autodesk.Revit.DB.BuiltInCategory.OST_Stairs or Autodesk.Revit.DB.BuiltInCategory.OST_Ramps => "stair",
        _ => "other",
    };

    private static readonly Dictionary<string, string> SetLabels = new()
    {
        ["BX"] = "Bawah X", ["BY"] = "Bawah Y", ["TX"] = "Atas X", ["TY"] = "Atas Y", ["SX"] = "Tumpuan atas X",
        ["SY"] = "Tumpuan atas Y", ["SBX"] = "Tumpuan bawah X", ["SBY"] = "Tumpuan bawah Y", ["MTX"] = "Lapangan atas X",
        ["MTY"] = "Lapangan atas Y", ["MBX"] = "Lapangan bawah X", ["MBY"] = "Lapangan bawah Y", ["OBX"] = "Trimmer bukaan",
        ["OBY"] = "Trimmer bukaan", ["OTX"] = "Trimmer bukaan atas", ["OTY"] = "Trimmer bukaan atas", ["EX"] = "Extra tepi",
        ["SIDE"] = "Samping", ["SUPPORT"] = "Tumpuan", ["PITX"] = "Pit X", ["PITY"] = "Pit Y", ["hoop_head"] = "Sengkang kepala",
        ["hoop_body"] = "Sengkang badan", ["extra"] = "Extra", ["vert"] = "Vertikal", ["horz"] = "Horizontal",
        ["bnd_main"] = "Boundary utama", ["bnd_hoop"] = "Boundary sengkang", ["B"] = "Bawah", ["T"] = "Atas",
        ["D"] = "Distribusi", ["DT"] = "Distribusi atas", ["S"] = "Tekuk anak tangga", ["N"] = "Nosing",
        ["AB"] = "Jangkar balok bawah", ["AT"] = "Jangkar balok atas", ["LBX"] = "Bordes bawah X", ["LBY"] = "Bordes bawah Y",
        ["LTX"] = "Bordes atas X", ["LTY"] = "Bordes atas Y",
    };

    private static readonly Dictionary<string, (byte, byte, byte)> Colors = new()
    {
        ["main"] = (255, 213, 0), ["hoop"] = (224, 32, 44), ["tie"] = (0, 200, 255), ["dowel"] = (255, 140, 0),
        ["top"] = (255, 213, 0), ["bottom"] = (255, 160, 0), ["side"] = (224, 96, 224), ["hanger"] = (255, 120, 0),
        ["side_tie"] = (0, 200, 255), ["coupler"] = (40, 220, 90), ["hcs"] = (255, 0, 200), ["spiral"] = (255, 64, 64),
        ["BX"] = (0xFF, 0xD5, 0x00), ["BY"] = (0x4C, 0xD9, 0x64), ["TX"] = (0xFF, 0x50, 0x80), ["TY"] = (0x5A, 0xA9, 0xFF),
        ["SX"] = (0xFF, 0x8C, 0x00), ["SY"] = (0x00, 0xB8, 0x9C), ["SBX"] = (0xFF, 0xF0, 0x90), ["SBY"] = (0xA8, 0xF0, 0x70),
        ["MTX"] = (0xFF, 0x9E, 0xC8), ["MTY"] = (0xA8, 0xC8, 0xFF), ["MBX"] = (0xC8, 0xA0, 0x00), ["MBY"] = (0x2E, 0x9E, 0x3E),
        ["OBX"] = (0xB0, 0x80, 0xFF), ["OBY"] = (0xB0, 0x80, 0xFF), ["OTX"] = (0xD0, 0x60, 0xFF), ["OTY"] = (0xD0, 0x60, 0xFF),
        ["EX"] = (0xFF, 0xFF, 0xFF), ["SIDE"] = (0x00, 0xB8, 0x9C), ["SUPPORT"] = (0xFF, 0x40, 0x40), ["PITX"] = (0x5A, 0xA9, 0xFF),
        ["PITY"] = (0x2E, 0x7D, 0xD6), ["hoop_head"] = (0xFF, 0x40, 0x40), ["hoop_body"] = (0xFF, 0x8C, 0x00),
        ["extra"] = (0x4C, 0xD9, 0xFF), ["vert"] = (0xFF, 0xD5, 0x00), ["horz"] = (0x5A, 0xA9, 0xFF),
        ["bnd_main"] = (0x4C, 0xD9, 0x64), ["bnd_hoop"] = (0xFF, 0x40, 0x40), ["B"] = (0xFF, 0xD5, 0x00), ["T"] = (0xFF, 0x50, 0x80),
        [Other] = (0xB0, 0xB0, 0xB0),
    };

    private static readonly (byte, byte, byte)[] Spare = { (0x80, 0xE0, 0xE0), (0xE0, 0xE0, 0x80), (0xB0, 0x80, 0xFF), (0x80, 0xFF, 0xB0) };

    /// <summary>A part ("role=", "key=") of a pyRebar Comments text, or null.</summary>
    public static string? Part(string? comment, string name)
    {
        foreach (var p in (comment ?? "").Split(';'))
            if (p.StartsWith(name + "=")) return p.Substring(name.Length + 1);
        return null;
    }

    /// <summary>Set of one bar: the element set from its key ("stair:F2B:..." -> "B"), else its role
    /// (tie_h / tie_v -> tie). A Revit Rebar with no pyRebar comment is main (standard) or hoop (stirrup).</summary>
    public static string SetOf(string? comment, bool? standardRebar = null)
    {
        var role = Part(comment, "role");
        var key = Part(comment, "key") ?? "";
        var head = key.Split(':')[0];
        if (key.Length > 0 && !RoleHeads.Contains(head) && key.Count(c => c == ':') >= 2)
            return SetName(key);
        role ??= standardRebar switch { true => Main, false => Hoop, _ => null };
        if (role is null) return Other;
        return role.StartsWith("tie") && role != "tie_x" ? "tie" : role;
    }

    /// <summary>"stair:F2B:..." -> "B", "footing:PIT1X:..." -> "PITX", wall "_x2" -> "_x".</summary>
    public static string SetName(string key)
    {
        var name = Regex.Replace(key.Split(':')[1], "_x2$", "_x");
        var r = Regex.Replace(Regex.Replace(name, @"^(PIT|L)\d+", "$1"), @"^F\d+", "");
        return r.Length > 0 ? r : name;
    }

    public static string Label(string set) =>
        Roles.FirstOrDefault(r => r.Name == set).Label ?? (SetLabels.TryGetValue(set, out var l) ? l : set);

    public static (byte R, byte G, byte B) Color(string set, int order) =>
        set.StartsWith("from:") ? ((byte)255, (byte)213, (byte)0)   // pyRebar ROLE_COLORS["below"]
        : Colors.TryGetValue(set, out var c) ? c : Spare[order % Spare.Length];

    /// <summary>Sets in legend order: roles first in their order, then element sets by name.</summary>
    public static List<string> Order(IEnumerable<string> sets)
    {
        var roles = Roles.Select(r => r.Name).ToList();
        return sets.Distinct().OrderBy(n => roles.Contains(n) ? 0 : 1)
            .ThenBy(n => roles.IndexOf(n)).ThenBy(n => n, System.StringComparer.Ordinal).ToList();
    }
}

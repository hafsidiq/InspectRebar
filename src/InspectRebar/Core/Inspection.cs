using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace InspectRebar.Core;

/// <summary>The inspected hosts and the Revit Rebar hosted by them.</summary>
public sealed class Inspection
{
    public static readonly BuiltInCategory[] HostCategories =
    {
        BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Walls, BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_Stairs,
    };

    public List<ElementId> Hosts { get; } = new();
    public List<ElementId> Rebar { get; } = new();
    /// <summary>Bar label ("D22") of every rebar id.</summary>
    public Dictionary<ElementId, string> BarOf { get; } = new();
    /// <summary>Bar labels present, in diameter order.</summary>
    public List<string> Bars { get; private set; } = new();
    public List<ElementRow> Rows { get; } = new();
    public List<string> Log { get; } = new();
    public Takeoff Takeoff { get; private set; } = Takeoff.From(0, System.Array.Empty<BarLine>());

    public static bool IsHost(Element? e) =>
        e?.Category is not null && HostCategories.Contains(e.Category.BuiltInCategory);

    /// <summary>The host behind a picked element: the element itself, or the host of a picked rebar.</summary>
    public static Element? HostOf(Document doc, Element? e)
    {
        if (e is null) return null;
        if (IsHost(e)) return e;
        if (e is Rebar r) return doc.GetElement(r.GetHostId());
        return null;
    }

    public static Inspection Build(Document doc, IEnumerable<Element> picked)
    {
        var ins = new Inspection();
        foreach (var e in picked)
        {
            var host = HostOf(doc, e);
            if (host is not null && !ins.Hosts.Contains(host.Id)) ins.Hosts.Add(host.Id);
        }
        ins.Refresh(doc);
        return ins;
    }

    /// <summary>Rebar shown / hidden for the ticked bar sets.</summary>
    public (List<ElementId> Shown, List<ElementId> Off) SplitRebar(InspectSettings s)
    {
        var shown = Rebar.Where(r => s.BarShown(BarOf[r])).ToList();
        return (shown, Rebar.Except(shown).ToList());
    }

    /// <summary>Re-read the hosted rebar and the take-off (after the model changed).</summary>
    public void Refresh(Document doc)
    {
        Rebar.Clear();
        BarOf.Clear();
        Rows.Clear();
        Log.Clear();
        double volume = 0;
        var all = new List<BarLine>();
        var diameters = new Dictionary<string, double>();
        foreach (var id in Hosts.ToList())
        {
            var host = doc.GetElement(id);
            if (host is null) { Hosts.Remove(id); continue; }
            var v = Volume(host);
            volume += v;
            var bars = new List<BarLine>();
            var data = RebarHostData.GetRebarHostData(host);
            if (data is not null)
                foreach (var r in data.GetRebarsInHost())
                {
                    if (doc.GetElement(r.GetTypeId()) is not RebarBarType bt) continue;
                    var d = bt.BarNominalDiameter * 304.8;
                    var label = Rules.BarLabel(d);
                    Rebar.Add(r.Id);
                    BarOf[r.Id] = label;
                    diameters[label] = d;
                    bars.Add(new BarLine(d, r.TotalLength * 0.3048));
                }
            all.AddRange(bars);
            var kg = Takeoff.From(v, bars).TotalKg;
            Rows.Add(new ElementRow(Name(host), v, kg, bars.Count));
            Log.Add($"{Name(host)}: {v:0.000} m3, {bars.Count} rebar, {kg:0.0} kg");
        }
        Bars = diameters.OrderBy(p => p.Value).Select(p => p.Key).ToList();
        Takeoff = Takeoff.From(volume, all);
        if (Rebar.Count == 0)
            Log.Add("No Revit Rebar is hosted by these elements (model lines, DirectShape or linked rebar are not read).");
    }

    private static string Name(Element e)
    {
        var mark = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
        var cat = e.Category?.Name ?? "";
        return string.IsNullOrWhiteSpace(mark) ? $"{cat} {e.Id.Value}" : $"{cat} {mark} ({e.Id.Value})";
    }

    private static double Volume(Element host)
    {
        var p = host.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED);
        return p is { HasValue: true } ? UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.CubicMeters) : 0;
    }
}

using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace InspectRebar.Core;

/// <summary>One bar element: Revit Rebar, or a pyRebar model line / wireframe (no diameter: kg 0).</summary>
public sealed record BarItem(ElementId Id, int Host, string Set, string Bar, double LengthM, double Kg);

/// <summary>One pyRebar formwork surface (DirectShape with PYR_HostId / PYR_Formwork_Area).</summary>
public sealed record FormworkItem(ElementId Id, int Host, string Kind, double AreaM2);

/// <summary>The inspected hosts, their rebar (Revit Rebar + pyRebar output) and pyRebar formwork.</summary>
public sealed class Inspection
{
    public static readonly BuiltInCategory[] HostCategories =
    {
        BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Walls, BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_Stairs,
        BuiltInCategory.OST_Ramps,
    };

    public List<ElementId> Hosts { get; } = new();
    public List<string> HostNames { get; } = new();
    public List<double> HostVolumes { get; } = new();
    public List<BarItem> Bars { get; } = new();
    public List<FormworkItem> Formwork { get; } = new();
    /// <summary>Bar sets present, in legend order.</summary>
    public List<string> Sets { get; private set; } = new();
    public List<string> Log { get; } = new();

    public List<ElementId> Rebar => Bars.Select(b => b.Id).ToList();
    public double VolumeM3 => HostVolumes.Sum();
    public double Kg => Bars.Sum(b => b.Kg);
    public double FormworkM2 => Formwork.Sum(f => f.AreaM2);
    public bool HasPyRebar => Bars.Any(b => b.Set != BarSets.Main && b.Set != BarSets.Hoop) || Formwork.Count > 0;

    public static bool IsHost(Element? e) =>
        e?.Category is not null && HostCategories.Contains(e.Category.BuiltInCategory);

    /// <summary>The host behind a picked element: the element itself, the host of a rebar, or the PYR_HostId of a
    /// pyRebar output (lines, wireframe, formwork).</summary>
    public static Element? HostOf(Document doc, Element? e)
    {
        if (e is null) return null;
        if (IsHost(e)) return e;
        if (e is Rebar r) return doc.GetElement(r.GetHostId());
        var hid = e.LookupParameter("PYR_HostId")?.AsString();
        return long.TryParse(hid, out var v) ? doc.GetElement(new ElementId(v)) : null;
    }

    public static Inspection Build(Document doc, IEnumerable<Element> picked)
    {
        var ins = new Inspection();
        foreach (var e in picked)
        {
            var host = HostOf(doc, e);
            if (host is not null && IsHost(host) && !ins.Hosts.Contains(host.Id)) ins.Hosts.Add(host.Id);
        }
        ins.Refresh(doc);
        return ins;
    }

    /// <summary>Bars shown / hidden for the ticked sets.</summary>
    public (List<BarItem> Shown, List<BarItem> Off) SplitBars(InspectSettings s)
    {
        var shown = Bars.Where(b => s.SetShown(b.Set)).ToList();
        return (shown, Bars.Where(b => !s.SetShown(b.Set)).ToList());
    }

    /// <summary>Re-read rebar, pyRebar output and formwork (after the model changed).</summary>
    public void Refresh(Document doc)
    {
        Bars.Clear();
        Formwork.Clear();
        HostNames.Clear();
        HostVolumes.Clear();
        Log.Clear();
        Hosts.RemoveAll(id => doc.GetElement(id) is null);
        var index = Hosts.Select((id, i) => (id.Value, i)).ToDictionary(p => p.Value, p => p.i);
        var seen = new HashSet<long>();
        for (var i = 0; i < Hosts.Count; i++)
        {
            var host = doc.GetElement(Hosts[i]);
            HostNames.Add(Name(host));
            HostVolumes.Add(Volume(host));
            var ids = new List<ElementId>();
            var data = RebarHostData.GetRebarHostData(host);
            if (data is not null) ids.AddRange(data.GetRebarsInHost().Select(r => r.Id));
            ids.AddRange(PyRebarIds(host).Select(v => new ElementId(v)));
            foreach (var id in ids)
                if (seen.Add(id.Value) && Bar(doc, id, i) is { } bar)
                    Bars.Add(bar);
        }
        ReadFormwork(doc, index);
        Sets = BarSets.Order(Bars.Select(b => b.Set));
        for (var i = 0; i < Hosts.Count; i++)
        {
            var mine = Bars.Where(b => b.Host == i).ToList();
            Log.Add($"{HostNames[i]}: {HostVolumes[i]:0.000} m3, {mine.Count} bar element(s), {mine.Sum(b => b.Kg):0.0} kg, "
                    + $"formwork {Formwork.Where(f => f.Host == i).Sum(f => f.AreaM2):0.00} m2");
        }
        if (Bars.Count == 0) Log.Add("No rebar found: no Revit Rebar hosted by these elements and no pyRebar output (PYR_Keys / PYR_RebarIds).");
        if (Bars.Any(b => b.Kg == 0 && b.LengthM > 0))
            Log.Add("Model lines / wireframe have no bar diameter: their length is listed, their weight is 0.");
        if (Formwork.Count == 0) Log.Add("No pyRebar formwork for these elements (pyRebar: Output -> Formwork).");
    }

    /// <summary>Element ids pyRebar saved on the host: PYR_Keys (JSON {key: [ids]}) and PYR_RebarIds ("1,2,3").</summary>
    private static IEnumerable<long> PyRebarIds(Element host)
    {
        var keys = host.LookupParameter("PYR_Keys")?.AsString();
        if (!string.IsNullOrWhiteSpace(keys))
        {
            List<long> found = new();
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(keys);
                if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                    foreach (var p in json.RootElement.EnumerateObject())
                        if (p.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
                            foreach (var v in p.Value.EnumerateArray())
                                if (v.TryGetInt64(out var id)) found.Add(id);
            }
            catch (System.Text.Json.JsonException) { }
            foreach (var id in found) yield return id;
        }
        foreach (var part in (host.LookupParameter("PYR_RebarIds")?.AsString() ?? "").Split(','))
            if (long.TryParse(part.Trim(), out var id)) yield return id;
    }

    private static BarItem? Bar(Document doc, ElementId id, int host)
    {
        var e = doc.GetElement(id);
        if (e is null) return null;
        var comment = e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString();
        if (e is Rebar r)
        {
            var set = BarSets.SetOf(comment, (doc.GetElement(r.GetShapeId()) as RebarShape)?.RebarStyle != RebarStyle.StirrupTie);
            if (doc.GetElement(r.GetTypeId()) is not RebarBarType bt) return new BarItem(id, host, set, "-", 0, 0);
            var d = bt.BarNominalDiameter * 304.8;
            var m = r.TotalLength * 0.3048;
            return new BarItem(id, host, set, Rules.BarLabel(d), m, Rules.KgPerM(d) * m);
        }
        double length = 0;
        if (e is CurveElement ce) length = ce.GeometryCurve.Length * 0.3048;
        else if (e.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH) is { HasValue: true } lp) length = lp.AsDouble() * 0.3048;
        return new BarItem(id, host, BarSets.SetOf(comment), "-", length, 0);
    }

    private void ReadFormwork(Document doc, Dictionary<long, int> index)
    {
        foreach (var ds in new FilteredElementCollector(doc).OfClass(typeof(DirectShape)))
        {
            var hid = ds.LookupParameter("PYR_HostId")?.AsString();
            var area = ds.LookupParameter("PYR_Formwork_Area");
            if (!long.TryParse(hid, out var h) || !index.TryGetValue(h, out var i) || area is not { HasValue: true }) continue;
            Formwork.Add(new FormworkItem(ds.Id, i, ds.LookupParameter("PYR_Formwork_Kind")?.AsString() ?? "-", area.AsDouble()));
        }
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

using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace Inspect3D.Core;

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
    public Takeoff Takeoff { get; private set; } = Takeoff.From(0, System.Array.Empty<BarLine>());

    public Dictionary<Layer, List<long>> Ids => new()
    {
        [Layer.Concrete] = Hosts.Select(i => i.Value).ToList(),
        [Layer.Rebar] = Rebar.Select(i => i.Value).ToList(),
    };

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

    /// <summary>Re-read the hosted rebar and the take-off (after the model changed).</summary>
    public void Refresh(Document doc)
    {
        Rebar.Clear();
        double volume = 0;
        var bars = new List<BarLine>();
        foreach (var id in Hosts.ToList())
        {
            var host = doc.GetElement(id);
            if (host is null) { Hosts.Remove(id); continue; }
            volume += Volume(host);
            var data = RebarHostData.GetRebarHostData(host);
            if (data is null) continue;
            foreach (var r in data.GetRebarsInHost())
            {
                Rebar.Add(r.Id);
                if (doc.GetElement(r.GetTypeId()) is RebarBarType bt)
                    bars.Add(new BarLine(bt.BarNominalDiameter * 304.8, r.TotalLength * 0.3048));
            }
        }
        Takeoff = Takeoff.From(volume, bars);
    }

    private static double Volume(Element host)
    {
        var p = host.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED);
        return p is { HasValue: true } ? UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.CubicMeters) : 0;
    }
}

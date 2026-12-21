using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace InspectRebar.Core;

/// <summary>One bar element: Revit Rebar, or a pyRebar model line / wireframe (no diameter: kg 0).</summary>
/// <summary>Clip: for a bar of a neighbour element, the box (model feet) its drawn part is cut to; null = whole bar.</summary>
public sealed record BarItem(ElementId Id, int Host, string Set, string Bar, double LengthM, double Kg, double DiameterMm = 0,
    (XYZ Min, XYZ Max)? Clip = null);

/// <summary>One pyRebar formwork surface (DirectShape with PYR_HostId / PYR_Formwork_Area).</summary>
/// <summary>Link: the RevitLinkInstance holding it (pyRebar's "_PYR_Formwork" link), else InvalidElementId.</summary>
/// <summary>ByContact: found because it touches the host (no PYR_HostId match), not by id.</summary>
/// FromHost: no formwork element found, the m2 pyRebar copied onto the host (PYR_Formwork_Side / _Soffit); Id is invalid.
public sealed record FormworkItem(ElementId Id, int Host, string Kind, double AreaM2, ElementId Link, bool ByContact = false, bool FromHost = false);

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
    /// <summary>Per host: true when the weights are pyRebar's own QTO (PYR_W_D*), false when measured from the model.</summary>
    public List<bool> HostOfficial { get; } = new();
    public List<BarItem> Bars { get; } = new();
    public List<FormworkItem> Formwork { get; } = new();
    /// <summary>Bar sets present, in legend order.</summary>
    public List<string> Sets { get; private set; } = new();
    public List<string> Log { get; } = new();

    /// <summary>Bars of neighbour elements reaching into the hosts: shown only, never counted (kg 0).</summary>
    public List<BarItem> Neighbour { get; } = new();
    public List<BarItem> Drawn => Bars.Concat(Neighbour).ToList();
    public List<ElementId> Rebar => Drawn.Select(b => b.Id).ToList();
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
        foreach (var part in (e.LookupParameter("PYR_HostId")?.AsString() ?? "").Split(','))
            if (long.TryParse(part.Trim(), out var v) && doc.GetElement(new ElementId(v)) is { } h) return h;
        return null;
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
        var all = Drawn;
        return (all.Where(b => s.SetShown(b.Set)).ToList(), all.Where(b => !s.SetShown(b.Set)).ToList());
    }

    /// <summary>Re-read rebar, pyRebar output and formwork (after the model changed).</summary>
    public void Refresh(Document doc)
    {
        Bars.Clear();
        Neighbour.Clear();
        Formwork.Clear();
        HostNames.Clear();
        HostVolumes.Clear();
        HostOfficial.Clear();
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
            var mine = new List<BarItem>();
            foreach (var id in ids)
                if (seen.Add(id.Value) && Bar(doc, id, i, host) is { } bar)
                    mine.Add(bar);
            var official = Official(host);
            HostOfficial.Add(official is not null);
            Bars.AddRange(official is null ? mine : Rules.MatchOfficial(mine, official, i));
        }
        ReadFormwork(doc, index);
        ReadNeighbours(doc, seen);
        Sets = BarSets.Order(Bars.Select(b => b.Set)).Concat(BarSets.Order(Neighbour.Select(b => b.Set))).ToList();
        for (var i = 0; i < Hosts.Count; i++)
        {
            var mine = Bars.Where(b => b.Host == i).ToList();
            Log.Add($"{HostNames[i]}: {HostVolumes[i]:0.000} m3, {mine.Count} bar element(s), {mine.Sum(b => b.Kg):0.0} kg, "
                    + $"formwork {Formwork.Where(f => f.Host == i).Sum(f => f.AreaM2):0.00} m2");
        }
        if (HostOfficial.Any(o => o))
            Log.Add($"Weights of {HostOfficial.Count(o => o)} element(s) are pyRebar's QTO (PYR_W_D* / PYR_Weight_Total), the same as the pyRebar report; the split per set follows the bars in the model.");
        if (HostOfficial.Any(o => !o))
            Log.Add($"{HostOfficial.Count(o => !o)} element(s) have no pyRebar QTO: weights measured from the model (length x pi/4 d2 x 7850).");
        if (Bars.Count == 0) Log.Add("No rebar found: no Revit Rebar hosted by these elements and no pyRebar output (PYR_Keys / PYR_RebarIds).");
        if (Bars.Any(b => b.Kg == 0 && b.LengthM > 0))
            Log.Add("Some lines / wireframe have no diameter in their key: their length is listed, their weight is 0.");
        var fromHost = Formwork.Where(f => f.FromHost).Select(f => f.Host).Distinct().Count();
        if (fromHost > 0)
            Log.Add($"Formwork of {fromHost} element(s) read from the host properties (PYR_Formwork_Side / _Soffit): no formwork elements in this model or loaded links, so nothing to show in 3D.");
        var byContact = Formwork.Where(f => f.ByContact).Select(f => f.Host).Distinct().Count();
        if (byContact > 0)
            Log.Add($"Formwork of {byContact} element(s) found by contact (no PYR_HostId match): elements touching the concrete faces; "
                    + "PYR_Formwork_Area is used when present, else the touching area is measured.");
        if (Formwork.Any(f => f.Link != ElementId.InvalidElementId))
            Log.Add("Formwork read from a linked model: shown / hidden with its link instance.");
        if (Formwork.Count == 0) Log.Add("No pyRebar formwork for these elements (pyRebar: Output -> Formwork).");
    }

    /// <summary>pyRebar's own weights of a host: {"D22": kg, "M8": kg}, or null when it was not generated by pyRebar.</summary>
    private static Dictionary<string, double>? Official(Element host)
    {
        var total = host.LookupParameter("PYR_Weight_Total");
        if (total is not { HasValue: true } || total.AsDouble() <= 0) return null;
        var out_ = new Dictionary<string, double>();
        foreach (Parameter p in host.Parameters)
        {
            var name = p.Definition?.Name ?? "";
            if (!p.HasValue || p.StorageType != StorageType.Double || p.AsDouble() <= 0) continue;
            if (name.StartsWith("PYR_W_D")) out_["D" + name.Substring(7)] = p.AsDouble();
            else if (name.StartsWith("PYR_W_M")) out_["M" + name.Substring(7)] = p.AsDouble();
        }
        if (out_.Count == 0) out_["-"] = total.AsDouble();
        return out_;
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

    private static BarItem? Bar(Document doc, ElementId id, int host, Element hostElement)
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
        // pyRebar lines / wireframe: bar centre lines; the diameter is in the key ("footing:BX:D22:2490")
        var d0 = Diameter(BarSets.Part(comment, "key"));
        if (d0 <= 0)   // stirrups / ties: no diameter in the key, it is in the host's stirrup spec
            d0 = Rules.TransverseDiameter(hostElement.LookupParameter("PYR_Stirrup_Spec")?.AsString(), BarSets.Part(comment, "role"));
        var len = Curves(e).Sum(c => c.Length) * 0.3048;
        return new BarItem(id, host, BarSets.SetOf(comment), d0 > 0 ? $"D{d0:0}" : "-", len, d0 > 0 ? Rules.KgPerM(d0) * len : 0, d0);
    }

    private const double Mm = 1 / 304.8;
    private static readonly HashSet<string> OwnSets = new() { "hoop", "tie", "spiral", "side_tie", "hanger", "coupler", "other" };

    /// <summary>The bars of neighbour concrete elements that reach into each host (stek / lap of the column below,
    /// footing dowels, beam anchors, slab bars...): only their part inside the host box (a column host also shows
    /// 1000 mm of the column below, as pyRebar's Inspect Element). Stirrups / ties stay out. Shown, never counted.</summary>
    private void ReadNeighbours(Document doc, HashSet<long> own)
    {
        var hostIds = Hosts.Select(h => h.Value).ToHashSet();
        var taken = new HashSet<long>(own);
        var notGenerated = new List<string>();
        var cats = new ElementMulticategoryFilter(HostCategories.Select(c => new ElementId(c)).ToList());
        for (var i = 0; i < Hosts.Count; i++)
        {
            var host = doc.GetElement(Hosts[i]);
            var hb = host.get_BoundingBox(null);
            if (hb is null) continue;
            var isColumn = host.Category?.BuiltInCategory == BuiltInCategory.OST_StructuralColumns;
            var near = new FilteredElementCollector(doc).WherePasses(cats).WhereElementIsNotElementType()
                .WherePasses(new BoundingBoxIntersectsFilter(new Outline(hb.Min - new XYZ(50, 50, 50) * Mm, hb.Max + new XYZ(50, 50, 50) * Mm)));
            foreach (var nb in near)
            {
                if (hostIds.Contains(nb.Id.Value) || nb.get_BoundingBox(null) is not { } nbb) continue;
                var below = isColumn && nb.Category?.BuiltInCategory == BuiltInCategory.OST_StructuralColumns && nbb.Max.Z <= hb.Min.Z + 600 * Mm;
                var min = hb.Min - new XYZ(10, 10, below ? 1000 : 10) * Mm;
                var max = hb.Max + new XYZ(10, 10, 10) * Mm;
                var set = below ? "from:column_below" : "from:" + BarSets.SourceOf(nb.Category?.BuiltInCategory);
                var ids = new List<ElementId>();
                if (RebarHostData.GetRebarHostData(nb) is { } data) ids.AddRange(data.GetRebarsInHost().Select(r => r.Id));
                ids.AddRange(PyRebarIds(nb).Select(v => new ElementId(v)));
                if (ids.Count == 0)
                {
                    if (below) notGenerated.Add(Name(nb));
                    continue;
                }
                foreach (var id in ids)
                {
                    if (taken.Contains(id.Value) || Bar(doc, id, i, nb) is not { } bar || OwnSets.Contains(bar.Set)) continue;
                    if (doc.GetElement(id) is not { } e) continue;
                    double inside = 0;
                    foreach (var c in Curves(e))
                    {
                        var pts = c.Tessellate();
                        for (var k = 1; k < pts.Count; k++)
                        {
                            if (Rules.ClipToBox(T(pts[k - 1]), T(pts[k]), T(min), T(max)) is { } part)
                                inside += Math.Sqrt(Math.Pow(part.B.X - part.A.X, 2) + Math.Pow(part.B.Y - part.A.Y, 2) + Math.Pow(part.B.Z - part.A.Z, 2));
                        }
                    }
                    if (inside < 10 * Mm) continue;
                    taken.Add(id.Value);
                    Neighbour.Add(bar with { Set = set, Kg = 0, LengthM = inside * 0.3048, Clip = (min, max) });
                }
            }
        }
        if (Neighbour.Count > 0)
            Log.Add($"{Neighbour.Count} bar element(s) of neighbour elements reach into the selection (sets 'Dari ...'): shown only, not counted.");
        foreach (var n in notGenerated.Distinct())
            Log.Add($"Kolom bawah {n} belum di-generate: tulangan masuknya tidak ditampilkan.");
    }

    private static (double X, double Y, double Z) T(XYZ p) => (p.X, p.Y, p.Z);

    /// <summary>Bar diameter (mm) in a pyRebar key: the "D22" part, or 0.</summary>
    public static double Diameter(string? key)
    {
        foreach (var part in (key ?? "").Split(':'))
            if (part.Length > 1 && (part[0] == 'D' || part[0] == 'd') && double.TryParse(part.Substring(1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 3 && d < 80)
                return d;
        return 0;
    }

    /// <summary>The curves of an element (model line, DirectShape wireframe), in model coordinates.</summary>
    public static List<Curve> Curves(Element e)
    {
        var out_ = new List<Curve>();
        if (e is CurveElement ce) { out_.Add(ce.GeometryCurve); return out_; }
        if (e is Rebar rb)
        {
            for (var i = 0; i < rb.NumberOfBarPositions; i++)
                    out_.AddRange(rb.GetTransformedCenterlineCurves(false, false, false, MultiplanarOption.IncludeOnlyPlanarCurves, i));
            return out_;
        }
        var geo = e.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine });
        if (geo is not null) Collect(geo, out_);
        return out_;
    }

    private static void Collect(GeometryElement geo, List<Curve> out_)
    {
        foreach (var g in geo)
        {
            if (g is Curve c) out_.Add(c);
            else if (g is PolyLine pl)
            {
                var pts = pl.GetCoordinates();
                for (var i = 1; i < pts.Count; i++)
                    if (pts[i].DistanceTo(pts[i - 1]) > 1e-3) out_.Add(Line.CreateBound(pts[i - 1], pts[i]));
            }
            else if (g is GeometryInstance gi) Collect(gi.GetInstanceGeometry(), out_);
        }
    }

    /// <summary>pyRebar formwork in this model and in loaded links (pyRebar puts it in a "_PYR_Formwork" link).</summary>
    private void ReadFormwork(Document doc, Dictionary<long, int> index)
    {
        Read(doc, ElementId.InvalidElementId);
        foreach (RevitLinkInstance link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)))
            if (link.GetLinkDocument() is { } ld) Read(ld, link.Id);

        void Read(Document d, ElementId link)
        {
            foreach (var ds in new FilteredElementCollector(d).OfClass(typeof(DirectShape)))
            {
                var area = ds.LookupParameter("PYR_Formwork_Area");
                if (area is not { HasValue: true }) continue;
                foreach (var part in (ds.LookupParameter("PYR_HostId")?.AsString() ?? "").Split(','))
                    if (long.TryParse(part.Trim(), out var h) && index.TryGetValue(h, out var i))
                    {
                        Formwork.Add(new FormworkItem(ds.Id, i, ds.LookupParameter("PYR_Formwork_Kind")?.AsString() ?? "-", area.AsDouble(), link));
                        break;
                    }
            }
        }

        // hosts with no formwork by id: the formwork touching them (this model and loaded links)
        var missing = Enumerable.Range(0, Hosts.Count).Where(i => Formwork.All(f => f.Host != i)).ToList();
        if (missing.Count > 0)
            Formwork.AddRange(FormworkContact.Find(doc, missing.Select(i => (i, doc.GetElement(Hosts[i]))).ToList()));

        // still none (formwork model not linked / not loaded): the m2 pyRebar wrote on the host
        foreach (var i in Enumerable.Range(0, Hosts.Count).Where(i => Formwork.All(f => f.Host != i)))
        {
            var host = doc.GetElement(Hosts[i]);
            double Get(string n) => host.LookupParameter(n) is { HasValue: true } p && p.StorageType == StorageType.Double ? p.AsDouble() : 0;
            double side = Get("PYR_Formwork_Side"), soffit = Get("PYR_Formwork_Soffit"), total = Get("PYR_Formwork_Total");
            if (side + soffit <= 0 && total > 0) side = total;
            if (side > 0) Formwork.Add(new FormworkItem(ElementId.InvalidElementId, i, "Sisi", side, ElementId.InvalidElementId, FromHost: true));
            if (soffit > 0) Formwork.Add(new FormworkItem(ElementId.InvalidElementId, i, "Soffit", soffit, ElementId.InvalidElementId, FromHost: true));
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

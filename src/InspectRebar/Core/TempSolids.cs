using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace InspectRebar.Core;

/// <summary>Temporary solid bars (cylinders along the centre lines of pyRebar lines / wireframe, at their diameter),
/// so the rebar looks 3D. DirectShapes with ApplicationId "InspectRebar3D", deleted when the window closes.</summary>
public static class TempSolids
{
    public const string AppId = "InspectRebar3D";

    /// <summary>Make the solids of these bars: [(solid id, bar)].</summary>
    public static List<(ElementId Id, BarItem Bar)> Make(Document doc, IEnumerable<BarItem> bars)
    {
        var made = new List<(ElementId, BarItem)>();
        var cat = new ElementId(BuiltInCategory.OST_GenericModel);
        foreach (var bar in bars)
        {
            if (bar.DiameterMm <= 0 || doc.GetElement(bar.Id) is not { } e) continue;
            var r = bar.DiameterMm / 2 / 304.8;
            var geo = new List<GeometryObject>();
            foreach (var c in Inspection.Curves(e))
                foreach (var (a0, b0) in Pieces(c))
                {
                    var (a, b) = (a0, b0);
                    if (bar.Clip is { } box)   // a neighbour's bar: only its part inside the host
                    {
                        if (Rules.ClipToBox((a.X, a.Y, a.Z), (b.X, b.Y, b.Z), (box.Min.X, box.Min.Y, box.Min.Z), (box.Max.X, box.Max.Y, box.Max.Z)) is not { } part) continue;
                        (a, b) = (new XYZ(part.A.X, part.A.Y, part.A.Z), new XYZ(part.B.X, part.B.Y, part.B.Z));
                    }
                    if (Cylinder(a, b, r) is { } s) geo.Add(s);
                }
            if (geo.Count == 0) continue;
            try
            {
                var ds = DirectShape.CreateElement(doc, cat);
                ds.ApplicationId = AppId;
                ds.ApplicationDataId = bar.Id.Value.ToString();
                ds.SetShape(geo);
                made.Add((ds.Id, bar));
            }
            catch (Exception) { }
        }
        return made;
    }

    /// <summary>Delete every temporary solid of this tool in the document.</summary>
    public static void Delete(Document doc)
    {
        var ids = new FilteredElementCollector(doc).OfClass(typeof(DirectShape)).Cast<DirectShape>()
            .Where(d => d.ApplicationId == AppId).Select(d => d.Id).ToList();
        if (ids.Count > 0) doc.Delete(ids);
    }

    private static IEnumerable<(XYZ, XYZ)> Pieces(Curve c)
    {
        if (c is Line) { yield return (c.GetEndPoint(0), c.GetEndPoint(1)); yield break; }
        var pts = c.Tessellate();
        for (var i = 1; i < pts.Count; i++) yield return (pts[i - 1], pts[i]);
    }

    private static Solid? Cylinder(XYZ a, XYZ b, double r)
    {
        var axis = b - a;
        var len = axis.GetLength();
        if (len < 2e-3) return null;
        var dir = axis / len;
        var x = Math.Abs(dir.Z) < 0.9 ? XYZ.BasisZ.CrossProduct(dir).Normalize() : XYZ.BasisX.CrossProduct(dir).Normalize();
        var y = dir.CrossProduct(x);
        var loop = new CurveLoop();
        loop.Append(Arc.Create(a, r, 0, Math.PI, x, y));
        loop.Append(Arc.Create(a, r, Math.PI, 2 * Math.PI, x, y));
        try { return GeometryCreationUtilities.CreateExtrusionGeometry(new[] { loop }, dir, len); }
        catch (Exception) { return null; }
    }
}

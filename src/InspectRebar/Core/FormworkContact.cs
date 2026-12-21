using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace InspectRebar.Core;

/// <summary>Formwork found by geometry: elements (in this model or a loaded link, wherever the link is placed) whose
/// faces touch the concrete faces of a host. Used only for hosts with no formwork matched by PYR_HostId.</summary>
public static class FormworkContact
{
    private const double Tol = 10 / 304.8;          // 10 mm: a face this close to the concrete touches it
    private const double FtToM2 = 0.09290304;

    public static List<FormworkItem> Find(Document doc, List<(int Index, Element Host)> hosts)
    {
        var faces = hosts.ToDictionary(h => h.Index, h => Faces(h.Host.get_Geometry(new Options { ComputeReferences = false }), Transform.Identity));
        var boxes = hosts.Where(h => h.Host.get_BoundingBox(null) is not null).Select(h => (h.Index, Box: h.Host.get_BoundingBox(null))).ToList();
        var out_ = new List<FormworkItem>();
        Search(doc, Transform.Identity, ElementId.InvalidElementId);
        foreach (RevitLinkInstance link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)))
            if (link.GetLinkDocument() is { } ld) Search(ld, link.GetTotalTransform(), link.Id);
        return out_;

        void Search(Document d, Transform toHost, ElementId link)
        {
            var toLink = toHost.Inverse;
            var seen = new HashSet<long>();
            foreach (var (index, box) in boxes)
            {
                var corners = Corners(box).Select(p => toLink.OfPoint(p)).ToList();
                var outline = new Outline(
                    new XYZ(corners.Min(p => p.X) - Tol, corners.Min(p => p.Y) - Tol, corners.Min(p => p.Z) - Tol),
                    new XYZ(corners.Max(p => p.X) + Tol, corners.Max(p => p.Y) + Tol, corners.Max(p => p.Z) + Tol));
                var near = new FilteredElementCollector(d).WhereElementIsNotElementType()
                    .WherePasses(new BoundingBoxIntersectsFilter(outline));
                foreach (var e in near)
                {
                    if (!Candidate(e) || !seen.Add(e.Id.Value)) continue;
                    // contact area with every host, then the element goes to the host it touches most (pyRebar area)
                    // or is split by contact (measured area)
                    var tris = Triangles(e.get_Geometry(new Options()), toHost);
                    var contact = new Dictionary<int, (double Area, double Soffit)>();
                    foreach (var (h, hf) in faces)
                        foreach (var (a, b, c) in tris)
                        {
                            var centre = (a + b + c) / 3;
                            if (!Touches(centre, hf)) continue;
                            var area = (b - a).CrossProduct(c - a).GetLength() / 2;
                            var n = (b - a).CrossProduct(c - a);
                            var soffit = n.GetLength() > 0 && Math.Abs(n.Normalize().Z) > 0.7 ? area : 0;
                            contact.TryGetValue(h, out var v);
                            contact[h] = (v.Area + area, v.Soffit + soffit);
                        }
                    if (contact.Count == 0 || contact.Values.Sum(v => v.Area) * FtToM2 < 0.01) continue;
                    var given = e.LookupParameter("PYR_Formwork_Area");
                    var kind = e.LookupParameter("PYR_Formwork_Kind")?.AsString();
                    if (given is { HasValue: true } && given.AsDouble() > 0)
                    {
                        var best = contact.OrderByDescending(p => p.Value.Area).First();
                        out_.Add(new FormworkItem(e.Id, best.Key, kind ?? Kind(best.Value), given.AsDouble(), link, true));
                    }
                    else
                        foreach (var (h, v) in contact)
                            out_.Add(new FormworkItem(e.Id, h, kind ?? Kind(v), v.Area * FtToM2, link, true));
                }
            }
        }
    }

    private static string Kind((double Area, double Soffit) v) => v.Soffit > v.Area / 2 ? "Soffit" : "Sisi";

    /// <summary>Formwork-like: a DirectShape or Generic Model, not rebar output (PYR;role=...), not HCS, not our solids.</summary>
    private static bool Candidate(Element e)
    {
        if (e is DirectShape ds && ds.ApplicationId == TempSolids.AppId) return false;
        if (e is not DirectShape && e.Category?.BuiltInCategory != BuiltInCategory.OST_GenericModel) return false;
        var c = e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "";
        return !c.StartsWith("PYR;") && !c.StartsWith("HCSGEN");
    }

    private static bool Touches(XYZ p, List<Face> faces)
    {
        foreach (var f in faces)
            if (f.Project(p) is { } r && r.Distance <= Tol) return true;
        return false;
    }

    private static IEnumerable<XYZ> Corners(BoundingBoxXYZ b)
    {
        foreach (var x in new[] { b.Min.X, b.Max.X })
            foreach (var y in new[] { b.Min.Y, b.Max.Y })
                foreach (var z in new[] { b.Min.Z, b.Max.Z })
                    yield return b.Transform.OfPoint(new XYZ(x, y, z));
    }

    private static List<Face> Faces(GeometryElement? geo, Transform t)
    {
        var out_ = new List<Face>();
        if (geo is null) return out_;
        foreach (var g in geo)
        {
            if (g is Solid s && s.Volume > 0) foreach (Face f in s.Faces) out_.Add(f);
            else if (g is GeometryInstance gi) out_.AddRange(Faces(gi.GetInstanceGeometry(), t));
        }
        return out_;
    }

    /// <summary>Triangles of every face and mesh, in host-model coordinates.</summary>
    private static List<(XYZ, XYZ, XYZ)> Triangles(GeometryElement? geo, Transform t)
    {
        var out_ = new List<(XYZ, XYZ, XYZ)>();
        if (geo is null) return out_;
        foreach (var g in geo)
        {
            if (g is Mesh m) Add(m);
            else if (g is Solid s) foreach (Face f in s.Faces) Add(f.Triangulate());
            else if (g is GeometryInstance gi) out_.AddRange(Triangles(gi.GetInstanceGeometry(), t));
        }
        return out_;

        void Add(Mesh m)
        {
            for (var i = 0; i < m.NumTriangles; i++)
            {
                var tri = m.get_Triangle(i);
                out_.Add((t.OfPoint(tri.get_Vertex(0)), t.OfPoint(tri.get_Vertex(1)), t.OfPoint(tri.get_Vertex(2))));
            }
        }
    }
}

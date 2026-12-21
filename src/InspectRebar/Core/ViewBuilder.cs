using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace InspectRebar.Core;

/// <summary>Everything Inspect Rebar changes in a view. Call inside a Transaction.</summary>
public static class ViewBuilder
{
    /// <summary>The user's Inspect Rebar view (created once per user), boxed to the hosts.</summary>
    public static View3D InspectView(Document doc, Inspection ins)
    {
        var name = Rules.ViewName(doc.Application.Username);
        var view = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
            .FirstOrDefault(v => !v.IsTemplate && v.Name == name);
        if (view is null)
        {
            var type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .First(t => t.ViewFamily == ViewFamily.ThreeDimensional);
            view = View3D.CreateIsometric(doc, type.Id);
            view.Name = name;
        }
        if (view.ViewTemplateId != ElementId.InvalidElementId) view.ViewTemplateId = ElementId.InvalidElementId;
        var box = SectionBox(doc, ins.Hosts, ins.Neighbour.Where(b => b.Set == "from:column_below" && b.Clip is not null).Select(b => b.Clip!.Value));
        if (box is not null)
        {
            view.IsSectionBoxActive = true;
            view.SetSectionBox(box);
        }
        return view;
    }

    /// <summary>Box around all hosts plus <see cref="Rules.BoxMarginFt"/>.</summary>
    public static BoundingBoxXYZ? SectionBox(Document doc, IEnumerable<ElementId> hosts, IEnumerable<(XYZ Min, XYZ Max)>? extra = null)
    {
        XYZ? lo = null, hi = null;
        foreach (var id in hosts)
        {
            var bb = doc.GetElement(id)?.get_BoundingBox(null);
            if (bb is null) continue;
            lo = lo is null ? bb.Min : new XYZ(Math.Min(lo.X, bb.Min.X), Math.Min(lo.Y, bb.Min.Y), Math.Min(lo.Z, bb.Min.Z));
            hi = hi is null ? bb.Max : new XYZ(Math.Max(hi.X, bb.Max.X), Math.Max(hi.Y, bb.Max.Y), Math.Max(hi.Z, bb.Max.Z));
        }
        if (lo is null || hi is null) return null;
        foreach (var (mn, mx) in extra ?? Enumerable.Empty<(XYZ, XYZ)>())   // the column below shown under a column host
        {
            lo = new XYZ(Math.Min(lo.X, mn.X), Math.Min(lo.Y, mn.Y), Math.Min(lo.Z, mn.Z));
            hi = new XYZ(Math.Max(hi.X, mx.X), Math.Max(hi.Y, mx.Y), Math.Max(hi.Z, mx.Z));
        }
        var m = Rules.BoxMarginFt;
        return new BoundingBoxXYZ { Min = new XYZ(lo.X - m, lo.Y - m, lo.Z - m), Max = new XYZ(hi.X + m, hi.Y + m, hi.Z + m) };
    }

    public static void ApplyStyle(View view, InspectSettings s)
    {
        if (Enum.TryParse<DisplayStyle>(s.Style, out var style)) view.DisplayStyle = style;
        if (Enum.TryParse<ViewDetailLevel>(s.Detail, out var detail)) view.DetailLevel = detail;
    }

    /// <summary>Layers, transparency and rebar display. ownView: the Inspect view (category overrides make the rest
    /// of the model see-through there; the active view keeps its own look).</summary>
    public static void Apply(Document doc, View view, Inspection ins, InspectSettings s, bool ownView)
    {
        if (view.IsTemporaryHideIsolateActive()) view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
        ApplyStyle(view, s);
        var context = ownView && s.ShowSurrounding;
        var (bars, barsOff) = ins.SplitBars(s);
        TempSolids.Delete(doc);
        // pyRebar lines / wireframe -> temporary solid bars (their source lines are hidden while the solids show)
        var solids = s.Solid3D && s.ShowRebar ? TempSolids.Make(doc, bars.Where(b => doc.GetElement(b.Id) is not Rebar)) : new();
        var replaced = solids.Select(t => t.Bar.Id.Value).ToHashSet();
        var drawn = bars.Where(b => !replaced.Contains(b.Id.Value)).Select(b => (b.Id, b))
            .Concat(solids.Select(t => (t.Id, t.Bar))).ToList();
        barsOff = barsOff.Concat(bars.Where(b => replaced.Contains(b.Id.Value))).ToList();
        var rebar = drawn.Select(d => d.Item1).ToList();
        var formwork = ins.Formwork.Where(f => f.Link == ElementId.InvalidElementId).Select(f => f.Id)
            .Concat(ins.Formwork.Where(f => f.Link != ElementId.InvalidElementId).Select(f => f.Link).Distinct()).ToList();
        if (ownView) SetOthers(doc, view, context ? s.OtherTransparency : 0);
        SetTransparency(doc, view, ins.Hosts, Rules.OverrideLevel(Rules.ConcreteTransparency(s), context));
        SetTransparency(doc, view, formwork, Rules.OverrideLevel(s.FormworkTransparency, context));
        var rebarLevel = Rules.OverrideLevel(s.RebarTransparency, context);
        var solid = s.ColorBySet ? SolidFill(doc) : ElementId.InvalidElementId;
        foreach (var (id, bar) in drawn)
        {
            if (doc.GetElement(id) is null) continue;
            var ogs = new OverrideGraphicSettings();
            ogs.SetSurfaceTransparency(rebarLevel);
            if (s.ColorBySet)
            {
                var (r, g, b) = BarSets.Color(bar.Set, ins.Sets.IndexOf(bar.Set));
                var color = new Color(r, g, b);
                ogs.SetProjectionLineColor(color);
                ogs.SetSurfaceForegroundPatternColor(color);
                if (solid != ElementId.InvalidElementId) ogs.SetSurfaceForegroundPatternId(solid);
            }
            view.SetElementOverrides(id, ogs);
        }
        if (view is View3D v3)
        {
            foreach (var r in rebar.Select(doc.GetElement).OfType<Rebar>())
                r.SetUnobscuredInView(v3, s.RebarSolid);
            if (s.RebarSolid) view.DetailLevel = ViewDetailLevel.Fine;   // Revit 2023+: solid rebar = Fine detail
        }

        var ids = new Dictionary<Layer, List<long>>
        {
            [Layer.Concrete] = ins.Hosts.Select(i => i.Value).ToList(),
            [Layer.Rebar] = rebar.Select(i => i.Value).ToList(),
            [Layer.Formwork] = formwork.Select(i => i.Value).ToList(),
        };
        if (Rules.KeepsModel(s) || !ownView)
        {
            var gone = Present(doc, Rules.Hidden(s, ids).Concat(barsOff.Select(b => b.Id.Value)));
            if (gone.Count > 0) view.HideElementsTemporary(gone);
        }
        else
        {
            var shown = Present(doc, Rules.Visible(s, ids));
            if (shown.Count > 0) view.IsolateElementsTemporary(shown);
        }
    }

    private static ElementId SolidFill(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(f => f.GetFillPattern().IsSolidFill)?.Id ?? ElementId.InvalidElementId;

    /// <summary>Leave the view as it was: no temporary hide / isolate, no overrides by this tool.</summary>
    public static void Clear(Document doc, View view, Inspection ins, bool ownView)
    {
        if (!view.IsValidObject) return;
        if (view.IsTemporaryHideIsolateActive()) view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
        TempSolids.Delete(doc);
        foreach (var id in ins.Hosts.Concat(ins.Rebar).Concat(ins.Formwork.Select(f => f.Link != ElementId.InvalidElementId ? f.Link : f.Id)).Distinct())
            if (doc.GetElement(id) is not null) view.SetElementOverrides(id, new OverrideGraphicSettings());
        if (ownView) SetOthers(doc, view, 0);
    }

    private static void SetTransparency(Document doc, View view, IEnumerable<ElementId> ids, int level)
    {
        var see = new OverrideGraphicSettings();
        see.SetSurfaceTransparency(level);
        foreach (var id in ids)
            if (doc.GetElement(id) is not null) view.SetElementOverrides(id, see);
    }

    /// <summary>Surface transparency of every model category in the view (0 = back to normal).</summary>
    private static void SetOthers(Document doc, View view, int level)
    {
        var ogs = new OverrideGraphicSettings();
        if (level > 0) ogs.SetSurfaceTransparency(Rules.Clamp(level));
        foreach (Category c in doc.Settings.Categories)
        {
            if (c.CategoryType != CategoryType.Model || !c.IsVisibleInUI) continue;
            try { view.SetCategoryOverrides(c.Id, ogs); }
            catch (Exception) { /* categories that take no overrides */ }
        }
    }

    private static List<ElementId> Present(Document doc, IEnumerable<long> ids) =>
        ids.Select(v => new ElementId(v)).Where(i => doc.GetElement(i) is not null).ToList();
}

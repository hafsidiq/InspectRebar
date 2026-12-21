using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.Exceptions;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using InspectRebar.Core;
using InspectRebar.UI;

namespace InspectRebar;

/// <summary>Inspect the selected elements (or pick them), then open the window.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class InspectCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        var uidoc = data.Application.ActiveUIDocument;
        if (uidoc is null) { message = "Open a model first."; return Result.Failed; }
        var doc = uidoc.Document;
        var picked = uidoc.Selection.GetElementIds().Select(doc.GetElement).Where(e => e is not null).ToList();
        if (!picked.Any(e => Inspection.HostOf(doc, e) is not null))
        {
            try
            {
                picked = uidoc.Selection.PickObjects(ObjectType.Element, new HostFilter(doc),
                        "Inspect Rebar: pick columns, beams, floors, walls, foundations or rebar, then Finish")
                    .Select(r => doc.GetElement(r)).ToList();
            }
            catch (OperationCanceledException) { return Result.Cancelled; }
        }
        var ins = Inspection.Build(doc, picked!);
        if (ins.Hosts.Count == 0)
        {
            TaskDialog.Show("Inspect Rebar", "No column, beam, floor, wall, foundation or stair in the selection.");
            return Result.Cancelled;
        }
        InspectWindow.Show(data.Application, ins);
        return Result.Succeeded;
    }

    internal sealed class HostFilter : ISelectionFilter
    {
        private readonly Document _doc;
        public HostFilter(Document doc) => _doc = doc;
        public bool AllowElement(Element e) => Inspection.IsHost(Inspection.HostOf(_doc, e));
        public bool AllowReference(Reference r, XYZ p) => false;
    }
}

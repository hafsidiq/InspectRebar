using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace InspectRebar;

/// <summary>Ribbon tab "Inspect" with the Inspect Rebar button; starts the daily update check.</summary>
public sealed class App : IExternalApplication
{
    public const string Tab = "Inspect";

    public Result OnStartup(UIControlledApplication app)
    {
        try { app.CreateRibbonTab(Tab); }
        catch (Autodesk.Revit.Exceptions.ArgumentException) { /* tab already there */ }
        var panel = app.CreateRibbonPanel(Tab, "Inspect");
        var data = new PushButtonData("InspectRebar", "Inspect\nRebar", Assembly.GetExecutingAssembly().Location,
            typeof(InspectCommand).FullName)
        {
            ToolTip = "Isolate the selected elements in a 3D view with a section box, show their concrete and Revit "
                + "Rebar with transparency, and read their concrete volume and rebar weight.",
            LargeImage = Icon(32),
            Image = Icon(16),
        };
        panel.AddItem(data);
        UpdateCheck.Start();
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication app)
    {
        try { UpdateCheck.RunPending(); } catch (Exception) { }
        return Result.Succeeded;
    }

    /// <summary>Cube with a bar through it, drawn in code (no image files to ship).</summary>
    private static BitmapSource Icon(int size)
    {
        var s = size / 32.0;
        var accent = new SolidColorBrush(Color.FromRgb(0x1F, 0x6A, 0xB5));
        var visual = new DrawingVisual();
        using (var g = visual.RenderOpen())
        {
            var pen = new Pen(accent, 2 * s) { LineJoin = PenLineJoin.Round };
            var front = new Rect(5 * s, 11 * s, 16 * s, 16 * s);
            g.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 0x1F, 0x6A, 0xB5)), pen, front);
            g.DrawLine(pen, new Point(5 * s, 11 * s), new Point(11 * s, 5 * s));
            g.DrawLine(pen, new Point(21 * s, 11 * s), new Point(27 * s, 5 * s));
            g.DrawLine(pen, new Point(11 * s, 5 * s), new Point(27 * s, 5 * s));
            g.DrawLine(pen, new Point(27 * s, 5 * s), new Point(27 * s, 21 * s));
            g.DrawLine(pen, new Point(21 * s, 27 * s), new Point(27 * s, 21 * s));
            var bar = new Pen(new SolidColorBrush(Color.FromRgb(0xD9, 0x48, 0x2B)), 2.5 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            g.DrawLine(bar, new Point(9 * s, 23 * s), new Point(24 * s, 8 * s));
        }
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}

using System.Windows;
using System.Windows.Media;
using Autodesk.Revit.UI;

namespace Inspect3D.UI;

/// <summary>Light / dark colours following Revit's own theme.</summary>
public sealed class Theme
{
    public Brush Back { get; }
    public Brush Panel { get; }
    public Brush Text { get; }
    public Brush Muted { get; }
    public Brush Accent { get; }
    public Brush Border { get; }

    private Theme(bool dark)
    {
        Back = Make(dark ? "#1E1F22" : "#F5F6F8");
        Panel = Make(dark ? "#2B2D31" : "#FFFFFF");
        Text = Make(dark ? "#E8E8E8" : "#1F2328");
        Muted = Make(dark ? "#A0A4AB" : "#5F6670");
        Accent = Make("#1F6AB5");
        Border = Make(dark ? "#3C3F45" : "#D5D8DD");
    }

    public static Theme Current()
    {
        bool dark;
        try { dark = UIThemeManager.CurrentTheme == UITheme.Dark; }
        catch (System.Exception) { dark = false; }
        return new Theme(dark);
    }

    private static Brush Make(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public void Style(Window w)
    {
        w.Background = Back;
        w.Foreground = Text;
        w.FontFamily = new FontFamily("Segoe UI");
        w.FontSize = 12;
    }
}

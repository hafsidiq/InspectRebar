using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.UI;
using TextBox = System.Windows.Controls.TextBox;

namespace InspectRebar.UI;

/// <summary>Light / dark colours following Revit's own theme, and the styles of the window's controls.</summary>
public sealed class Theme
{
    public bool Dark { get; }
    public Brush Back { get; }
    public Brush Panel { get; }
    public Brush Field { get; }
    public Brush Text { get; }
    public Brush Muted { get; }
    public Brush Accent { get; }
    public Brush Border { get; }
    public Brush Header { get; }

    private Theme(bool dark)
    {
        Dark = dark;
        Back = Make(dark ? "#1F2329" : "#F3F4F6");
        Panel = Make(dark ? "#252A31" : "#FFFFFF");
        Field = Make(dark ? "#1A1E23" : "#FFFFFF");
        Text = Make(dark ? "#E6E8EB" : "#1F2328");
        Muted = Make(dark ? "#9AA1AB" : "#5F6670");
        Accent = Make("#1F6AB5");
        Border = Make(dark ? "#4A5260" : "#C9CDD3");
        Header = Make(dark ? "#2E343D" : "#E9ECEF");
    }

    public static Theme Current()
    {
        bool dark;
        try { dark = UIThemeManager.CurrentTheme == UITheme.Dark; }
        catch (System.Exception) { dark = false; }
        return new Theme(dark);
    }

    public static Brush Make(string hex)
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
        var tb = new Style(typeof(TextBox));
        tb.Setters.Add(new Setter(Control.BackgroundProperty, Field));
        tb.Setters.Add(new Setter(Control.ForegroundProperty, Text));
        tb.Setters.Add(new Setter(Control.BorderBrushProperty, Border));
        tb.Setters.Add(new Setter(TextBox.CaretBrushProperty, Text));
        w.Resources[typeof(TextBox)] = tb;
        var cb = new Style(typeof(CheckBox));
        cb.Setters.Add(new Setter(Control.ForegroundProperty, Text));
        w.Resources[typeof(CheckBox)] = cb;
        var tab = new Style(typeof(TabItem));
        tab.Setters.Add(new Setter(Control.ForegroundProperty, Dark ? Brushes.Black : Text));
        w.Resources[typeof(TabItem)] = tab;
        var head = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        head.Setters.Add(new Setter(Control.BackgroundProperty, Header));
        head.Setters.Add(new Setter(Control.ForegroundProperty, Text));
        head.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        head.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 4, 6, 4)));
        head.Setters.Add(new Setter(Control.BorderBrushProperty, Border));
        head.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
        w.Resources[typeof(System.Windows.Controls.Primitives.DataGridColumnHeader)] = head;
    }
}

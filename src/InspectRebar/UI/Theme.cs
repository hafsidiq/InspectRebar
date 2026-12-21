using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Markup;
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

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Title bar dark / light like Revit (Windows 10 1809+; ignored elsewhere).</summary>
    private void TitleBar(Window w)
    {
        void Set()
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            var on = Dark ? 1 : 0;
            try
            {
                if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
            }
            catch (Exception) { }
        }
        if (new WindowInteropHelper(w).Handle != IntPtr.Zero) Set();
        else w.SourceInitialized += (_, _) => Set();
    }

    private static string Hex(Brush b) => ((SolidColorBrush)b).Color.ToString();

    /// <summary>Button / ComboBox / TabItem templates in the theme colours (the stock Aero ones stay light).</summary>
    private ResourceDictionary Templates()
    {
        string back = Hex(Panel), field = Hex(Field), text = Hex(Text), border = Hex(Border), head = Hex(Header),
            accent = Hex(Accent), hover = Dark ? "#3A414C" : "#E3E7EC", muted = Hex(Muted);
        var xaml = $@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='{text}'/>
    <Setter Property='Background' Value='{head}'/>
    <Setter Property='BorderBrush' Value='{border}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='{{TemplateBinding Background}}' BorderBrush='{{TemplateBinding BorderBrush}}' BorderThickness='1' CornerRadius='3' Padding='{{TemplateBinding Padding}}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{accent}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.8'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='{muted}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{text}'/>
    <Setter Property='Background' Value='{field}'/>
    <Setter Property='Padding' Value='6,3'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='b' Background='{{TemplateBinding Background}}' Padding='{{TemplateBinding Padding}}'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{hover}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{text}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ComboBox'>
        <Grid>
          <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={{RelativeSource TemplatedParent}}}}'>
            <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
              <Border x:Name='b' Background='{field}' BorderBrush='{border}' BorderThickness='1' CornerRadius='2'>
                <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,8,0' Data='M0,0 L4,4 L8,0' Stroke='{text}' StrokeThickness='1.4'/>
              </Border>
              <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{accent}'/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate></ToggleButton.Template>
          </ToggleButton>
          <ContentPresenter IsHitTestVisible='False' Margin='7,3,24,3' VerticalAlignment='Center' Content='{{TemplateBinding SelectionBoxItem}}'/>
          <Popup IsOpen='{{TemplateBinding IsDropDownOpen}}' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='Slide'>
            <Border Background='{field}' BorderBrush='{border}' BorderThickness='1' MinWidth='{{Binding ActualWidth, RelativeSource={{RelativeSource TemplatedParent}}}}'>
              <ScrollViewer MaxHeight='300'><StackPanel IsItemsHost='True'/></ScrollViewer>
            </Border>
          </Popup>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='TabItem'>
    <Setter Property='Foreground' Value='{text}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='TabItem'>
        <Border x:Name='b' Background='{back}' BorderBrush='{border}' BorderThickness='1,1,1,0' CornerRadius='3,3,0,0' Padding='10,4' Margin='0,0,2,0'>
          <ContentPresenter ContentSource='Header'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{head}'/><Setter TargetName='b' Property='BorderBrush' Value='{accent}'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{hover}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    public void Style(Window w)
    {
        TitleBar(w);
        w.Resources.MergedDictionaries.Add(Templates());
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

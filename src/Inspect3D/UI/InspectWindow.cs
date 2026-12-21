using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Inspect3D.Core;
using Grid = System.Windows.Controls.Grid;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using CheckBox = System.Windows.Controls.CheckBox;
using Panel = System.Windows.Controls.Panel;

namespace Inspect3D.UI;

/// <summary>The modeless Inspect 3D window. Every model change goes through <see cref="RevitQueue"/>.</summary>
public sealed class InspectWindow : Window
{
    private static InspectWindow? _open;

    private readonly RevitQueue _queue = new();
    private readonly Theme _theme = Theme.Current();
    private Inspection _ins;
    private Document _doc;
    private ElementId _viewId = ElementId.InvalidElementId;
    private bool _ownView;
    private InspectSettings _settings = new();

    private readonly CheckBox _concrete, _rebar, _surround, _solid;
    private readonly TextBox _tConcrete, _tRebar, _tOther;
    private readonly ComboBox _style, _detail, _target;
    private readonly TextBlock _quantities, _status;
    private readonly TextBlock _update;

    /// <summary>Show the window for these hosts (reuses the open one).</summary>
    public static void Show(UIApplication app, Inspection ins)
    {
        if (_open is { IsLoaded: true })
        {
            _open.Restart(ins, app.ActiveUIDocument.Document);
            _open.Activate();
            return;
        }
        _open = new InspectWindow(app, ins);
        new WindowInteropHelper(_open) { Owner = app.MainWindowHandle };
        _open.Show();
    }

    private InspectWindow(UIApplication app, Inspection ins)
    {
        _ins = ins;
        _doc = app.ActiveUIDocument.Document;
        Title = "Inspect 3D";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        _theme.Style(this);
        _queue.Failed += ex => Dispatcher.Invoke(() => _status!.Text = "Error: " + ex.Message);

        var root = new StackPanel { Margin = new Thickness(14) };
        root.Children.Add(Header("Show"));
        _concrete = Check("Concrete (host elements)", _settings.ShowConcrete);
        _rebar = Check("Rebar (hosted Revit Rebar)", _settings.ShowRebar);
        _surround = Check("Surrounding elements", _settings.ShowSurrounding);
        _solid = Check("Rebar solid and not obscured (sets Fine)", _settings.RebarSolid);
        foreach (var c in new[] { _concrete, _rebar, _surround, _solid }) root.Children.Add(c);

        root.Children.Add(Header("Transparency (%)"));
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        _tConcrete = Percent(grid, 0, "Concrete", _settings.ConcreteTransparency);
        _tRebar = Percent(grid, 1, "Rebar", _settings.RebarTransparency);
        _tOther = Percent(grid, 2, "Others", _settings.OtherTransparency);
        root.Children.Add(grid);

        root.Children.Add(Header("View"));
        _style = Combo(root, "Visual style", Rules.Styles, _settings.Style);
        _detail = Combo(root, "Detail level", Rules.Details, _settings.Detail);
        _target = Combo(root, "Show in", new[] { ("inspect", "Own Inspect 3D view (section box)"), ("active", "Active 3D view") }, "inspect");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Button("Focus", (_, _) => Focus3D(), false));
        buttons.Children.Add(Button("Apply", (_, _) => ApplyClicked(), true));
        root.Children.Add(buttons);

        root.Children.Add(Header("Quantities"));
        _quantities = new TextBlock { FontFamily = new System.Windows.Media.FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap };
        root.Children.Add(new Border { Child = _quantities, Background = _theme.Panel, BorderBrush = _theme.Border, BorderThickness = new Thickness(1), Padding = new Thickness(8) });

        _status = new TextBlock { Foreground = _theme.Muted, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_status);
        _update = new TextBlock { Foreground = _theme.Accent, Cursor = Cursors.Hand, Visibility = System.Windows.Visibility.Collapsed, TextDecorations = TextDecorations.Underline };
        _update.MouseLeftButtonUp += (_, _) => Process.Start(new ProcessStartInfo(UpdateCheck.ReleasesPage) { UseShellExecute = true });
        root.Children.Add(_update);
        Content = root;

        KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyClicked(); };
        Closed += (_, _) => { CleanUp(); _open = null; };
        Loaded += (_, _) =>
        {
            ShowQuantities();
            if (UpdateCheck.Latest is { } tag) { _update.Text = $"Update available: {tag} - download"; _update.Visibility = System.Windows.Visibility.Visible; }
            Run();
        };
    }

    private void Restart(Inspection ins, Document doc)
    {
        CleanUp();
        _ins = ins;
        _doc = doc;
        ShowQuantities();
        Run();
    }

    private void ApplyClicked()
    {
        var before = _settings.Target;
        _settings = Read();
        if (_settings.Target != before) CleanUp();
        Run();
    }

    private InspectSettings Read() => new(
        _concrete.IsChecked == true, _rebar.IsChecked == true, _surround.IsChecked == true,
        Rules.ParsePercent(_tConcrete.Text, _settings.ConcreteTransparency),
        Rules.ParsePercent(_tRebar.Text, _settings.RebarTransparency),
        Rules.ParsePercent(_tOther.Text, _settings.OtherTransparency),
        (string)((ComboBoxItem)_style.SelectedItem).Tag, (string)((ComboBoxItem)_detail.SelectedItem).Tag,
        (string)((ComboBoxItem)_target.SelectedItem).Tag == "active" ? Target.ActiveView : Target.InspectView,
        _solid.IsChecked == true);

    /// <summary>Open / refresh the view with the current settings.</summary>
    private void Run()
    {
        var s = _settings;
        var ins = _ins;
        _status.Text = "Working...";
        _queue.Post(app =>
        {
            var uidoc = app.ActiveUIDocument;
            var doc = uidoc.Document;
            if (!doc.Equals(_doc)) { Dispatcher.Invoke(() => _status.Text = "Another model is active - inspect again from its ribbon."); return; }
            View view;
            bool own;
            if (s.Target == Target.ActiveView && uidoc.ActiveView is View3D active && !active.IsTemplate
                && !active.Name.StartsWith("Inspect 3D - ", StringComparison.Ordinal))
            {
                view = active;
                own = false;
            }
            else
            {
                using var t = new Transaction(doc, "Inspect 3D - view");
                t.Start();
                view = ViewBuilder.InspectView(doc, ins);
                t.Commit();
                own = true;
            }
            if (uidoc.ActiveView.Id != view.Id) uidoc.ActiveView = view;
            using (var t = new Transaction(doc, "Inspect 3D - layers"))
            {
                t.Start();
                ViewBuilder.Apply(doc, view, ins, s, own);
                t.Commit();
            }
            _viewId = view.Id;
            _ownView = own;
            var text = $"{ins.Hosts.Count} element(s), {ins.Rebar.Count} rebar in '{view.Name}'.";
            if (s.Target == Target.ActiveView && own) text += " The active view is not a 3D view: the Inspect view is used.";
            Dispatcher.Invoke(() => _status.Text = text);
        });
    }

    private void Focus3D()
    {
        var ids = _ins.Hosts.ToList();
        _queue.Post(app =>
        {
            var uidoc = app.ActiveUIDocument;
            uidoc.Selection.SetElementIds(ids);
            uidoc.ShowElements(ids);
        });
    }

    /// <summary>Undo this tool's temporary display in the view it used.</summary>
    private void CleanUp()
    {
        if (_viewId == ElementId.InvalidElementId) return;
        var viewId = _viewId;
        var own = _ownView;
        var ins = _ins;
        var doc = _doc;
        _viewId = ElementId.InvalidElementId;
        _queue.Post(_ =>
        {
            if (!doc.IsValidObject || doc.GetElement(viewId) is not View view) return;
            using var t = new Transaction(doc, "Inspect 3D - clear");
            t.Start();
            ViewBuilder.Clear(doc, view, ins, own);
            t.Commit();
        });
    }

    private void ShowQuantities()
    {
        var q = _ins.Takeoff;
        var sb = new StringBuilder();
        var c = CultureInfo.InvariantCulture;
        sb.AppendLine($"Concrete   {q.VolumeM3.ToString("0.000", c),10} m3");
        foreach (var (bar, len, kg) in q.PerBar)
            sb.AppendLine($"{bar,-6} {len.ToString("0.0", c),9} m {kg.ToString("0.0", c),9} kg");
        sb.AppendLine($"Rebar      {q.TotalKg.ToString("0.0", c),10} kg");
        sb.Append($"Ratio      {q.Ratio.ToString("0.0", c),10} kg/m3");
        _quantities.Text = sb.ToString();
    }

    private TextBlock Header(string text) =>
        new() { Text = text, FontWeight = FontWeights.SemiBold, Foreground = _theme.Accent, Margin = new Thickness(0, 10, 0, 4) };

    private CheckBox Check(string text, bool on) =>
        new() { Content = text, IsChecked = on, Foreground = _theme.Text, Margin = new Thickness(0, 2, 0, 2) };

    private TextBox Percent(Grid grid, int col, string label, int value)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, col < 2 ? 8 : 0, 0) };
        panel.Children.Add(new TextBlock { Text = label, Foreground = _theme.Muted });
        var box = new TextBox { Text = value.ToString(CultureInfo.InvariantCulture), Padding = new Thickness(3) };
        panel.Children.Add(box);
        Grid.SetColumn(panel, col);
        grid.Children.Add(panel);
        return box;
    }

    private ComboBox Combo(Panel parent, string label, (string Key, string Label)[] items, string selected)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = _theme.Text });
        var combo = new ComboBox();
        foreach (var (key, text) in items)
        {
            var item = new ComboBoxItem { Content = text, Tag = key };
            combo.Items.Add(item);
            if (key == selected) combo.SelectedItem = item;
        }
        if (combo.SelectedItem is null) combo.SelectedIndex = 0;
        Grid.SetColumn(combo, 1);
        row.Children.Add(combo);
        parent.Children.Add(row);
        return combo;
    }

    private System.Windows.Controls.Button Button(string text, RoutedEventHandler click, bool accent)
    {
        var b = new System.Windows.Controls.Button { Content = text, MinWidth = 80, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0), IsDefault = accent };
        if (accent) { b.Background = _theme.Accent; b.Foreground = System.Windows.Media.Brushes.White; }
        b.Click += click;
        return b;
    }
}

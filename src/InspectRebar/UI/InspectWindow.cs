using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using InspectRebar.Core;
using Grid = System.Windows.Controls.Grid;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using CheckBox = System.Windows.Controls.CheckBox;
using Panel = System.Windows.Controls.Panel;
using Border = System.Windows.Controls.Border;
using Color = System.Windows.Media.Color;
using Rectangle = System.Windows.Shapes.Rectangle;
using Binding = System.Windows.Data.Binding;
using Button = System.Windows.Controls.Button;

namespace InspectRebar.UI;

/// <summary>The modeless Inspect Rebar window (layout of pyRebar's Inspect Element). Every model change goes
/// through <see cref="RevitQueue"/>.</summary>
public sealed class InspectWindow : Window
{
    private static InspectWindow? _open;
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private readonly RevitQueue _queue = new();
    private readonly Theme _theme = Theme.Current();
    private Inspection _ins;
    private Document _doc;
    private ElementId _viewId = ElementId.InvalidElementId;
    private bool _ownView;
    private InspectSettings _settings = new();

    private readonly TextBlock _title, _subtitle, _status;
    private readonly CheckBox _concrete, _rebar, _formwork, _surround, _colors, _solid, _solid3d;
    private readonly TextBox _tConcrete, _tRebar, _tFormwork, _tOther;
    private readonly ComboBox _target, _style, _detail;
    private readonly WrapPanel _sets;
    private readonly TextBlock _cardConcrete, _cardConcreteSub, _cardRebar, _cardRatio, _cardForm, _cardFormSub;
    private readonly DataGrid _perElement, _perSet, _perBar, _perForm;
    private readonly TextBox _log;
    private readonly TextBlock _update;
    private readonly Dictionary<string, CheckBox> _setChecks = new();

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
        Title = "Inspect Rebar";
        Width = 820;
        Height = 860;
        MinWidth = 700;
        MinHeight = 600;
        _theme.Style(this);
        _queue.Failed += ex => Dispatcher.Invoke(() => _status!.Text = "Error: " + ex.Message);

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };

        // header
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        _title = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold };
        _subtitle = new TextBlock { Foreground = _theme.Muted };
        head.Children.Add(_title);
        head.Children.Add(_subtitle);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        // footer
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var footButtons = new StackPanel { Orientation = Orientation.Horizontal };
        footButtons.Children.Add(Button("Pick other elements...", (_, _) => PickOther(), false));
        footButtons.Children.Add(Button("Close", (_, _) => Close(), false));
        DockPanel.SetDock(footButtons, Dock.Right);
        foot.Children.Add(footButtons);
        var footText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _status = new TextBlock { Foreground = _theme.Muted, TextWrapping = TextWrapping.Wrap };
        _update = new TextBlock { Foreground = _theme.Accent, Cursor = Cursors.Hand, Visibility = System.Windows.Visibility.Collapsed, TextDecorations = TextDecorations.Underline };
        _update.MouseLeftButtonUp += async (_, _) =>
        {
            if (UpdateCheck.Latest is not { } tag || UpdateCheck.Pending is not null) return;
            _update.Text = $"Downloading {tag}...";
            try
            {
                await UpdateCheck.Download(tag);
                _update.Text = $"{tag} downloaded - it installs when Revit closes.";
                _update.TextDecorations = null;
                _update.Cursor = Cursors.Arrow;
            }
            catch (Exception ex)
            {
                _update.Text = "Download failed (" + ex.Message + ") - click to open the releases page.";
                _update.MouseLeftButtonUp += (_, _) => Process.Start(new ProcessStartInfo(UpdateCheck.ReleasesPage) { UseShellExecute = true });
            }
        };
        footText.Children.Add(_status);
        footText.Children.Add(_update);
        foot.Children.Add(footText);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);

        var body = new DockPanel();
        // settings: two columns
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        var right = new StackPanel();
        Grid.SetColumn(right, 2);
        top.Children.Add(left);
        top.Children.Add(right);

        var show = new WrapPanel();
        _concrete = Check(show, "Concrete", _settings.ShowConcrete);
        _rebar = Check(show, "Rebar", _settings.ShowRebar);
        _formwork = Check(show, "Formwork", _settings.ShowFormwork);
        _surround = Check(show, "Surrounding elements", _settings.ShowSurrounding);
        left.Children.Add(Group("Show", show));

        var display = new StackPanel();
        _target = Combo(display, "View", new[] { ("inspect", "Own Inspect Rebar view (section box)"), ("active", "Active 3D view") }, "inspect");
        _style = Combo(display, "Visual style", Rules.Styles, _settings.Style);
        _detail = Combo(display, "Detail level", Rules.Details, _settings.Detail);
        var opts = new StackPanel { Margin = new Thickness(108, 4, 0, 0) };
        _solid3d = Check(opts, "Solid 3D bars from lines / wireframe (temporary)", _settings.Solid3D);
        _colors = Check(opts, "Color per bar set", _settings.ColorBySet);
        _solid = Check(opts, "Unobscured (solid rebar at Fine)", _settings.RebarSolid);
        display.Children.Add(opts);
        left.Children.Add(Group("Display", display));

        var transp = new StackPanel();
        _tConcrete = Percent(transp, "Concrete", _settings.ConcreteTransparency);
        _tRebar = Percent(transp, "Rebar", _settings.RebarTransparency);
        _tFormwork = Percent(transp, "Formwork", _settings.FormworkTransparency);
        _tOther = Percent(transp, "Other elements", _settings.OtherTransparency);
        right.Children.Add(Group("Transparency (%)", transp));
        _sets = new WrapPanel();
        right.Children.Add(Group("Bar sets", _sets));

        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 8) };
        actions.Children.Add(Button("Focus on selection", (_, _) => FocusHosts(), false));
        actions.Children.Add(Button("Apply", (_, _) => ApplyClicked(), true));
        DockPanel.SetDock(actions, Dock.Top);
        body.Children.Add(actions);

        // cards
        var cards = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        for (var i = 0; i < 5; i++)
            cards.ColumnDefinitions.Add(i % 2 == 0 ? new ColumnDefinition() : new ColumnDefinition { Width = new GridLength(10) });
        (_cardConcrete, _cardConcreteSub) = Card(cards, 0, "Concrete");
        (_cardRebar, _cardRatio) = Card(cards, 2, "Rebar");
        (_cardForm, _cardFormSub) = Card(cards, 4, "Formwork");
        DockPanel.SetDock(cards, Dock.Top);
        body.Children.Add(cards);

        // tables
        var tabs = new TabControl { Background = _theme.Panel, BorderBrush = _theme.Border };
        _perElement = Table(("Element", "Name", false), ("Concrete (m³)", "Volume", true), ("Formwork (m²)", "Form", true),
            ("Rebar (kg)", "Kg", true), ("kg/m³", "Ratio", true), ("m²/m³", "FormRatio", true), ("Weight from", "Source", false));
        _perSet = Table(("Bar set", "Set", false), ("Bar", "Bar", false), ("Count", "Count", true), ("Length (m)", "Length", true), ("Weight (kg)", "Kg", true));
        _perBar = Table(("Bar", "Bar", false), ("Count", "Count", true), ("Length (m)", "Length", true), ("Weight (kg)", "Kg", true), ("Share", "Share", true));
        _perForm = Table(("Element", "Name", false), ("Concrete (m³)", "Volume", true), ("Sides (m²)", "Side", true),
            ("Soffit (m²)", "Bottom", true), ("Other (m²)", "Other", true), ("Total (m²)", "Total", true), ("m²/m³", "Ratio", true));
        _log = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), BorderThickness = new Thickness(0) };
        tabs.Items.Add(new TabItem { Header = "Per element", Content = _perElement });
        tabs.Items.Add(new TabItem { Header = "Rebar per set", Content = _perSet });
        tabs.Items.Add(new TabItem { Header = "Rebar per diameter", Content = _perBar });
        tabs.Items.Add(new TabItem { Header = "Formwork & concrete", Content = _perForm });
        tabs.Items.Add(new TabItem { Header = "Log", Content = _log });
        body.Children.Add(tabs);

        root.Children.Add(body);
        Content = root;

        KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyClicked(); };
        Closed += (_, _) => { CleanUp(); _open = null; };
        Loaded += (_, _) =>
        {
            Fill();
            if (UpdateCheck.Latest is { } tag) { _update.Text = UpdateCheck.Pending is not null ? $"{tag} downloaded - it installs when Revit closes." : $"Update available: {tag} - click to update"; _update.Visibility = System.Windows.Visibility.Visible; }
            Run();
        };
    }

    private void Restart(Inspection ins, Document doc)
    {
        CleanUp();
        _ins = ins;
        _doc = doc;
        Fill();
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
        _solid.IsChecked == true, _colors.IsChecked == true,
        _setChecks.Where(p => p.Value.IsChecked != true).Select(p => p.Key).ToList(),
        _formwork.IsChecked == true, Rules.ParsePercent(_tFormwork.Text, _settings.FormworkTransparency),
        _solid3d.IsChecked == true);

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
                && !active.Name.StartsWith("Inspect Rebar - ", StringComparison.Ordinal))
            {
                view = active;
                own = false;
            }
            else
            {
                using var t = new Transaction(doc, "Inspect Rebar - view");
                t.Start();
                view = ViewBuilder.InspectView(doc, ins);
                t.Commit();
                own = true;
            }
            if (uidoc.ActiveView.Id != view.Id) uidoc.ActiveView = view;
            using (var t = new Transaction(doc, "Inspect Rebar - layers"))
            {
                t.Start();
                ViewBuilder.Apply(doc, view, ins, s, own);
                t.Commit();
            }
            _viewId = view.Id;
            _ownView = own;
            var name = view.Name;
            var fallback = s.Target == Target.ActiveView && own;
            Dispatcher.Invoke(() =>
            {
                _subtitle.Text = $"{ins.Hosts.Count} host · view '{name}' · orbit / zoom the 3D view freely";
                _status.Text = $"Rebar {ins.Bars.Count} element(s) · formwork {ins.Formwork.Count} surface(s)"
                    + (fallback ? " · the active view is not a 3D view: the Inspect Rebar view is used" : "");
            });
        });
    }

    private void PickOther()
    {
        _status.Text = "Pick elements in Revit, then Finish...";
        _queue.Post(app =>
        {
            var uidoc = app.ActiveUIDocument;
            var doc = uidoc.Document;
            List<Element> picked;
            try
            {
                picked = uidoc.Selection.PickObjects(ObjectType.Element, new InspectCommand.HostFilter(doc),
                    "Inspect Rebar: pick columns, beams, floors, walls, foundations or rebar, then Finish")
                    .Select(r => doc.GetElement(r)).ToList();
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                Dispatcher.Invoke(() => _status.Text = "Pick cancelled.");
                return;
            }
            var ins = Inspection.Build(doc, picked);
            if (ins.Hosts.Count == 0) { Dispatcher.Invoke(() => _status.Text = "No host element picked."); return; }
            Dispatcher.Invoke(() => Restart(ins, doc));
        });
    }

    private void FocusHosts()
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
            using var t = new Transaction(doc, "Inspect Rebar - clear");
            t.Start();
            ViewBuilder.Clear(doc, view, ins, own);
            t.Commit();
        });
    }

    /// <summary>Header, bar sets, cards and tables from the inspection.</summary>
    private void Fill()
    {
        var ins = _ins;
        double vol = ins.VolumeM3, kg = ins.Kg, m2 = ins.FormworkM2;
        string Per(double v) => vol > 0 ? (v / vol).ToString("0.0", C) : "0.0";
        _title.Text = $"Inspect {ins.Hosts.Count} element(s)";
        _subtitle.Text = $"{ins.Hosts.Count} host";
        _cardConcrete.Text = $"{vol.ToString("0.000", C)} m³";
        _cardConcreteSub.Text = $"{ins.Hosts.Count} element(s)";
        _cardRebar.Text = $"{kg.ToString("N1", C)} kg";
        _cardRatio.Text = $"{Per(kg)} kg/m³ · {ins.Bars.Count} bar element(s)";
        _cardForm.Text = $"{m2.ToString("N2", C)} m²";
        _cardFormSub.Text = $"{(vol > 0 ? m2 / vol : 0).ToString("0.00", C)} m²/m³";

        _sets.Children.Clear();
        var off = _settings.HiddenSets ?? Array.Empty<string>();
        _setChecks.Clear();
        for (var i = 0; i < ins.Sets.Count; i++)
        {
            var set = ins.Sets[i];
            var (r, g, b) = BarSets.Color(set, i);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Rectangle { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(r, g, b)), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = BarSets.Label(set), Foreground = _theme.Text });
            var check = new CheckBox { Content = row, IsChecked = !off.Contains(set), Margin = new Thickness(0, 2, 14, 2), Width = 150 };
            _setChecks[set] = check;
            _sets.Children.Add(check);
        }
        if (ins.Sets.Count == 0)
            _sets.Children.Add(new TextBlock { Text = "No rebar in these elements.", Foreground = _theme.Muted });

        // per element
        var rows = new List<object>();
        for (var i = 0; i < ins.Hosts.Count; i++)
        {
            double v = ins.HostVolumes[i], k = ins.Bars.Where(b => b.Host == i).Sum(b => b.Kg), f = ins.Formwork.Where(x => x.Host == i).Sum(x => x.AreaM2);
            rows.Add(new { Name = ins.HostNames[i], Volume = v.ToString("0.00", C), Form = f.ToString("0.00", C), Kg = k.ToString("N2", C),
                Ratio = (v > 0 ? k / v : 0).ToString("0.00", C), FormRatio = (v > 0 ? f / v : 0).ToString("0.00", C),
                Source = ins.HostOfficial[i] ? "pyRebar QTO" : "model" });
        }
        rows.Add(new { Name = "TOTAL", Volume = vol.ToString("0.00", C), Form = m2.ToString("0.00", C), Kg = kg.ToString("N2", C),
            Ratio = (vol > 0 ? kg / vol : 0).ToString("0.00", C), FormRatio = (vol > 0 ? m2 / vol : 0).ToString("0.00", C), Source = "" });
        _perElement.ItemsSource = rows;

        // per set
        var sets = ins.Bars.GroupBy(b => (b.Set, b.Bar))
            .OrderBy(g => ins.Sets.IndexOf(g.Key.Set)).ThenBy(g => g.Key.Bar.Length).ThenBy(g => g.Key.Bar)
            .Select(g => (object)new { Set = BarSets.Label(g.Key.Set), g.Key.Bar, Count = g.Count(b => b.Id != ElementId.InvalidElementId).ToString(C),
                Length = g.Sum(b => b.LengthM).ToString("N1", C), Kg = g.Sum(b => b.Kg).ToString("N2", C) }).ToList();
        sets.AddRange(ins.Neighbour.GroupBy(b => (b.Set, b.Bar)).OrderBy(g => ins.Sets.IndexOf(g.Key.Set))
            .Select(g => (object)new { Set = BarSets.Label(g.Key.Set) + " (tampilan)", g.Key.Bar, Count = g.Count().ToString(C),
                Length = g.Sum(b => b.LengthM).ToString("N1", C), Kg = "-" }));
        sets.Add(new { Set = "TOTAL", Bar = "", Count = ins.Bars.Count.ToString(C), Length = ins.Bars.Sum(b => b.LengthM).ToString("N1", C), Kg = kg.ToString("N2", C) });
        _perSet.ItemsSource = sets;

        // per diameter
        var bars = ins.Bars.GroupBy(b => b.Bar).OrderBy(g => g.Key == "-" ? 1 : 0).ThenBy(g => g.Key.Length).ThenBy(g => g.Key)
            .Select(g => (object)new { Bar = g.Key == "-" ? "lines / wireframe" : g.Key, Count = g.Count(b => b.Id != ElementId.InvalidElementId).ToString(C),
                Length = g.Sum(b => b.LengthM).ToString("N1", C), Kg = g.Sum(b => b.Kg).ToString("N2", C),
                Share = (kg > 0 ? g.Sum(b => b.Kg) / kg : 0).ToString("P0", C) }).ToList();
        bars.Add(new { Bar = "TOTAL", Count = ins.Bars.Count.ToString(C), Length = ins.Bars.Sum(b => b.LengthM).ToString("N1", C), Kg = kg.ToString("N2", C), Share = kg > 0 ? "100 %" : "" });
        _perBar.ItemsSource = bars;

        // formwork & concrete
        double Kind(int host, Func<string, bool> take) => ins.Formwork.Where(f => (host < 0 || f.Host == host) && take(f.Kind.ToLowerInvariant())).Sum(f => f.AreaM2);
        bool Side(string k) => k.Contains("sisi") || k.Contains("side");
        bool Bottom(string k) => k.Contains("bottom") || k.Contains("bawah") || k.Contains("soffit");
        object FormRow(string name, int host, double v)
        {
            double side = Kind(host, Side), bottom = Kind(host, Bottom), all = Kind(host, _ => true);
            return new { Name = name, Volume = v.ToString("0.00", C), Side = side.ToString("0.00", C), Bottom = bottom.ToString("0.00", C),
                Other = (all - side - bottom).ToString("0.00", C), Total = all.ToString("0.00", C), Ratio = (v > 0 ? all / v : 0).ToString("0.00", C) };
        }
        var forms = Enumerable.Range(0, ins.Hosts.Count).Select(i => FormRow(ins.HostNames[i], i, ins.HostVolumes[i])).ToList();
        forms.Add(FormRow("TOTAL", -1, vol));
        _perForm.ItemsSource = forms;
        _log.Text = string.Join(Environment.NewLine, ins.Log);
    }

    // ---- controls ----

    private Border Group(string title, UIElement content)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(content);
        return new Border
        {
            Child = panel, BorderBrush = _theme.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2),
            Padding = new Thickness(8, 6, 8, 8), Margin = new Thickness(0, 0, 0, 8), Background = _theme.Back,
        };
    }

    private (TextBlock Value, TextBlock Sub) Card(Grid grid, int col, string label)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = label, Foreground = _theme.Muted });
        var value = new TextBlock { FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0) };
        var sub = new TextBlock { Foreground = _theme.Muted };
        panel.Children.Add(value);
        panel.Children.Add(sub);
        var card = new Border
        {
            Child = panel, BorderBrush = _theme.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8), Background = _theme.Panel,
        };
        Grid.SetColumn(card, col);
        grid.Children.Add(card);
        return (value, sub);
    }

    private DataGrid Table(params (string Header, string Path, bool Right)[] columns)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
            Background = _theme.Field, RowBackground = _theme.Field, AlternatingRowBackground = _theme.Panel,
            Foreground = _theme.Text, BorderThickness = new Thickness(0), GridLinesVisibility = DataGridGridLinesVisibility.All,
            HorizontalGridLinesBrush = _theme.Border, VerticalGridLinesBrush = _theme.Border, CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Extended,
        };
        foreach (var (header, path, right) in columns)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(6, 2, 6, 2)));
            if (right) style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(path), ElementStyle = style,
                Width = right ? new DataGridLength(1, DataGridLengthUnitType.Auto) : new DataGridLength(1, DataGridLengthUnitType.Star),
            });
        }
        return grid;
    }

    private CheckBox Check(Panel parent, string text, bool on)
    {
        var c = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 2, 14, 2) };
        parent.Children.Add(c);
        return c;
    }

    private TextBox Percent(Panel parent, string label, int value)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var box = new TextBox { Text = value.ToString(C), TextAlignment = TextAlignment.Right, Padding = new Thickness(3, 1, 3, 1) };
        Grid.SetColumn(box, 1);
        row.Children.Add(box);
        var pct = new TextBlock { Text = "%", Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(pct, 2);
        row.Children.Add(pct);
        parent.Children.Add(row);
        return box;
    }

    private ComboBox Combo(Panel parent, string label, (string Key, string Label)[] items, string selected)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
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

    private Button Button(string text, RoutedEventHandler click, bool accent)
    {
        var b = new Button { Content = text, MinWidth = 90, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(6, 0, 0, 0), IsDefault = accent };
        if (accent) { b.Background = _theme.Accent; b.BorderBrush = _theme.Accent; b.Foreground = Brushes.White; b.FontWeight = FontWeights.SemiBold; }
        b.Click += click;
        return b;
    }
}

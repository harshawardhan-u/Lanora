// The main window: every command as a tile, and the phones and TVs that may use them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lanora {
  public sealed class MainWindow : LanoraWindow {
    readonly Hub hub; readonly Awake awake; readonly Grid root = new Grid(); Grid ready;
    Grid sheetLayer; Tiles tiles; StackPanel dock, page; TextBlock count; Border toast;
    public Action Record = delegate { }, AddDevice = delegate { }; public Action<Device> ShowPhone = delegate { };
    public Action<Action<bool>> LetIn = done => { }; Way way; public Way Way { get { return way; } set { if (way == value) return; way = value; Strip(); } }
    Action onSheetClosed;
    static Room R { get { return Room.Now; } }

    public MainWindow(Hub hub, Awake awake) : base(true, false) {
      this.hub = hub; this.awake = awake; Width = 1040; Height = 700; MinWidth = 860; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterScreen;
      Content = root;
      Build();
      hub.Changed += () => Dispatcher.BeginInvoke(new Action(Fill));
      awake.Changed += () => Dispatcher.BeginInvoke(new Action(Strip)); Activated += (s, e) => { if (Startup.On != starts) Strip(); }; // it can also be switched in Task Manager
      hub.Runner.Changed += r => Dispatcher.BeginInvoke(new Action(() => Mark(r)));
      PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && sheetLayer.Visibility == Visibility.Visible) { CloseSheet(); e.Handled = true; } };
      StateChanged += (s, e) => root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
      Closing += (s, e) => { if (!Program.Leaving) { e.Cancel = true; Hide(); Program.StillHere(); } };
    }

    public void Build() {
      root.Children.Clear();
      Background = Ui.Br(R.Low);
      root.Children.Add(new Backdrop());
      var all = new Grid(); all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); all.RowDefinitions.Add(new RowDefinition()); root.Children.Add(all);

      var top = new Grid { Background = Brushes.Transparent, Height = 58 }; top.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; else Drag(e); };
      top.Children.Add(Ui.Row(10, new Mark(17), Ui.H("Lanora", 16)).Align(HorizontalAlignment.Left).M(40));
      top.Children.Add(Ui.Row(2, Ui.IconBtn("settings", "Settings", Settings), Ui.IconBtn("minus", "Minimise", () => WindowState = WindowState.Minimized), Ui.IconBtn("x", "Close (Lanora stays ready in the background)", Close)).Align(HorizontalAlignment.Right).M(0, 0, 14));
      all.Children.Add(top);

      var head = new Grid(); count = Ui.T("", 15, R.Soft);
      head.Children.Add(Ui.Col(2, Ui.H("Commands", 30), count).Align(HorizontalAlignment.Left));
      var rec = Ui.Strong("Record a command", null, () => Record(), 16, 50); var ink = R.Dark ? Color.FromRgb(0x12, 0x15, 0x1D) : Colors.White;
      rec.Content = Ui.Row(11, new Ellipse { Width = 12, Height = 12, Fill = Ui.Br(R.Dark ? Color.FromRgb(0xE5, 0x3B, 0x2C) : Color.FromRgb(0xFF, 0x7A, 0x6E)) }, Ui.T("Record a command", 16, ink, true)); head.Children.Add(rec.Align(HorizontalAlignment.Right));
      tiles = new Tiles(); ready = new Grid(); Strip(); page = Ui.Col(22, head, ready, tiles); page.Margin = new Thickness(40, 18, 30, 104);
      all.Children.Add(Ui.Scroll(page).At(0, 1));

      // The dock floats above the page: who is connected, and Add.
      dock = new StackPanel { Orientation = Orientation.Horizontal }; var bar = Ui.Glass(dock, 20, Ui.Mix(R.Panel, R.Raise, .45)); bar.Padding = new Thickness(6); bar.HorizontalAlignment = HorizontalAlignment.Center; bar.VerticalAlignment = VerticalAlignment.Bottom; bar.Margin = new Thickness(0, 0, 0, 24);
      var fade = new Border { Height = 110, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Background = new LinearGradientBrush(Ui.Fade(R.Low, 0), R.Low, 90) }; all.Children.Add(fade.At(0, 1)); all.Children.Add(bar.At(0, 1));

      sheetLayer = new Grid { Visibility = Visibility.Collapsed }; root.Children.Add(sheetLayer);
      toast = Ui.Glass(null, 14, R.Raise); toast.Padding = new Thickness(20, 0, 20, 0); toast.Height = 44; toast.HorizontalAlignment = HorizontalAlignment.Center; toast.VerticalAlignment = VerticalAlignment.Bottom; toast.Margin = new Thickness(0, 0, 0, 98); toast.Opacity = 0; toast.IsHitTestVisible = false;
      root.Children.Add(toast);
      Fill();
    }

    public void Say(string text) {
      toast.Child = Ui.T(text, 15, null, true);
      Ui.Slide(toast, OpacityProperty, 1, 200);
      var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) }; t.Tick += (s, e) => { t.Stop(); Ui.Slide(toast, OpacityProperty, 0, 400); }; t.Start();
    }

    // ---- Always ready: whether phones can come in, whether the laptop stays awake, and whether Lanora starts by itself
    bool starts;
    void Strip() {
      if (ready == null) return; ready.Children.Clear(); ready.ColumnDefinitions.Clear(); for (int i = 0; i < 3; i++) ready.ColumnDefinitions.Add(new ColumnDefinition()); starts = Startup.On; bool shut = way != Way.Open, on = awake.When != "";
      Action<int, FrameworkElement> put = (n, e) => ready.Children.Add(e.M(n == 0 ? 0 : 7, 0, n == 2 ? 0 : 7).At(n));
      put(0, Card(shut ? "shield" : "wifi", shut ? "Phones are kept out" : "Phones can connect", shut ? "Windows blocks them" : "On your own Wi-Fi", !shut, shut, shut ? Ui.Strong(way == Way.Shut ? "Open" : "Fix", null, Fix, 14, 34) : null, null));
      put(1, Card("sun", "Stay awake", awake.When == "always" ? "All the time" : !on ? "Off. It may fall asleep" : Awake.Plugged ? "While plugged in" : "Once it is plugged in", on, false, Ui.Switch(on, "Stay awake", v => Later(() => awake.When = v ? "plugged" : "")), AwakeSheet));
      put(2, Card("power", "Start with Windows", starts ? "Ready by itself" : "Off. You open it yourself", starts, false, Ui.Switch(starts, "Start with Windows", v => Later(() => { Startup.On = v; Strip(); })), null));
    }
    void Later(Action what) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) }; t.Tick += (s, e) => { t.Stop(); what(); }; t.Start(); } // lets the switch finish its movement
    static Border Card(string icon, string title, string text, bool on, bool bad, UIElement right, Action more) {
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      var words = new Grid(); words.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); words.ColumnDefinitions.Add(new ColumnDefinition());
      words.Children.Add(Ui.Icon(icon, 20, bad ? Ui.Red : on ? Room.Accent : R.Soft)); words.Children.Add(Ui.Col(-1, Ui.T(title, 15, null, true), Ui.T(text, 13, bad ? Ui.Red : R.Soft)).M(12).At(1)); words.Background = Brushes.Transparent;
      g.Children.Add(more == null ? words : (UIElement)Ui.Wrap(words, title + ": " + text + ". Change", more)); if (right != null) { ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center; g.Children.Add(((FrameworkElement)right).M(10).At(1)); }
      var b = Ui.Glass(g, 18, Ui.Fade(R.Panel, .82)); b.Padding = new Thickness(16, 11, 14, 12); b.MinHeight = 62; if (bad) b.BorderBrush = Ui.Br(Ui.Fade(Ui.Red, .5)); return b;
    }
    void Fix() {
      if (way == Way.Shut) { try { System.Diagnostics.Process.Start("firewall.cpl"); } catch (Exception) { } Say("Windows is set to block everything. Switch that off here"); return; }
      Say("Windows asks you now. Press Yes"); LetIn(ok => Say(ok ? "Done. Phones can connect" : "Nothing was changed. Phones still can’t connect"));
    }

    // The first start: everything the laptop needs, explained before Windows asks.
    public void GetReady(bool door, Action<bool> done) {
      bool plugged = true, begin = true, busy = false; var list = Ui.Col(18, Ui.H("Get this laptop ready", 23), Ui.T("Once, and then it is always there for your phone. You can change all of it later.", 15, R.Soft, false, true));
      if (door) list.Children.Add(Row("wifi", "Let your phone in", "Windows asks for your permission. Press Yes. Only devices on the same Wi-Fi can reach Lanora, at home and in other places.", null).M(0, 22));
      list.Children.Add(Row("sun", "Stay awake while plugged in", "A sleeping laptop can’t hear your phone. Keep the lid open.", Ui.Switch(plugged, "Stay awake while plugged in", v => plugged = v)).M(0, 20));
      list.Children.Add(Row("power", "Start with Windows", "Quietly, next to the clock.", Ui.Switch(begin, "Start with Windows", v => begin = v)).M(0, 20));
      var foot = new Grid(); var over = false; Action<bool> end = ok => { if (over) return; over = true; if (sheetLayer.Visibility == Visibility.Visible) { onSheetClosed = null; CloseSheet(); } done(ok); };
      foot.Children.Add(Ui.Btn("Not now", null, CloseSheet, Ui.Fade(R.Ink, 0), R.Soft, 15, 46).Align(HorizontalAlignment.Left).M(-14)); Button go = null;
      go = Ui.Strong(door ? "Make it ready" : "Done", door ? "shield" : "check", () => {
        if (busy) return; busy = true; awake.When = plugged ? "plugged" : ""; Startup.On = begin; Strip(); if (!door) { end(true); return; }
        go.Content = Ui.T("Press Yes when Windows asks", 15, ((SolidColorBrush)go.Foreground).Color, true); LetIn(ok => { if (ok) { end(true); return; } busy = false; go.Content = Ui.T("Try again", 15, ((SolidColorBrush)go.Foreground).Color, true); Say("Windows did not get a Yes, so phones can’t connect yet"); });
      }, 15.5, 46); foot.Children.Add(go.Align(HorizontalAlignment.Right)); list.Children.Add(foot.M(0, 26));
      Sheet(list, 540, () => end(false));
    }
    static FrameworkElement Row(string icon, string title, string text, UIElement right) {
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      g.Children.Add(new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(13), Background = Ui.Br(Ui.Fade(Room.Accent, .14)), VerticalAlignment = VerticalAlignment.Top, Child = Ui.Icon(icon, 21, Room.Accent) });
      g.Children.Add(Ui.Col(1, Ui.T(title, 16.5, null, true), Ui.T(text, 14, R.Soft, false, true)).M(15, 0, 12).At(1)); if (right != null) { ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center; g.Children.Add(right.At(2)); } return g;
    }

    public void AwakeSheet() {
      var now = awake.When; var seg = new StackPanel { Orientation = Orientation.Horizontal }; Action paint = null; var dark = new ContentControl { Focusable = false };
      paint = () => {
        seg.Children.Clear(); foreach (var p in new[] { new[] { "", "Off" }, new[] { "plugged", "While plugged in" }, new[] { "always", "All the time" } }) { var k = p[0]; bool on = now == k; seg.Children.Add(Ui.Btn(p[1], null, () => { awake.When = now = k; paint(); }, on ? Ui.Fade(R.Ink, .14) : Ui.Fade(R.Ink, 0), on ? R.Ink : R.Soft, 15, 40).M(seg.Children.Count > 0 ? 3 : 0)); }
        dark.Opacity = now == "" ? .45 : 1; dark.IsEnabled = now != "";
      };
      dark.Content = Row("moon", "Let the screen go dark", "Saves power. But Windows may lock the laptop then, and nobody can unlock it from a phone.", Ui.Switch(awake.Dark, "Let the screen go dark", v => awake.Dark = v)); paint();
      Sheet(Ui.Col(20, Head("Stay awake"), Ui.T("A sleeping laptop can’t hear your phone.", 15, R.Soft, false, true),
        new Border { Background = Ui.Br(R.Field), BorderBrush = Ui.Br(R.Line), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15), Padding = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Left, Child = seg }, dark,
        Ui.T("Keep the lid open: closing it still sends the laptop to sleep. While a phone is connected it never falls asleep.", 14, R.Soft, false, true)), 520);
    }

    // ---- Tiles
    readonly Dictionary<string, TileShape> shapes = new Dictionary<string, TileShape>(); int shown = -1;
    public void Fill() {
      List<Command> all; List<Device> devices; lock (hub.Store) { all = hub.Store.Commands.ToList(); devices = hub.Store.Devices.ToList(); }
      count.Text = all.Count == 0 ? "Teach your laptop something, then press it on your phone." : "Press one to see what it does, or to change it.";
      tiles.Children.Clear(); shapes.Clear(); while (page.Children.Count > 3) page.Children.RemoveAt(3);
      foreach (var c in all) {
        TileShape shape; var tile = Tile(c, out shape, () => CommandSheet(c, false)); shapes[c.Id] = shape;
        tiles.Children.Add(tile);
        if (shown >= 0 && tiles.Children.Count > shown) Ui.Appear(tile, 26, 460);
      }
      if (all.Count == 0) page.Children.Add(Empty());
      shown = all.Count;

      dock.Children.Clear();
      foreach (var d in devices.Take(4)) {
        bool here = hub.Online(d.Id); var b = Ui.Btn("x", null, () => DeviceSheet(d), Ui.Fade(R.Ink, 0), R.Ink, 15, 42);
        b.Content = Ui.Row(9, Ui.Icon(d.Kind == "tv" ? "tv" : "phone", 18, here ? R.Ink : R.Soft), Ui.T(Util.Clip(d.Name, 22), 15, here ? R.Ink : R.Soft, true), new Ellipse { Width = 8, Height = 8, Fill = Ui.Br(here ? Ui.Good : Ui.Fade(R.Ink, .25)), ToolTip = here ? "Connected" : "Not connected now" });
        AutomationProperties.SetName(b, d.Name + (here ? ", connected" : ", not connected")); b.Margin = new Thickness(0, 0, 4, 0); dock.Children.Add(b);
      }
      dock.Children.Add(devices.Count == 0 ? Ui.Strong("Add your phone or TV", "plus", () => AddDevice(), 15, 42) : Ui.Btn("Add", "plus", () => AddDevice(), null, null, 15, 42));
    }

    static Button Tile(Command c, out TileShape shape, Action click) {
      var color = Ui.ColorOf(c.Color); var s = shape = new TileShape { Color = color, RenderTransformOrigin = new Point(.5, .5) }; var size = new ScaleTransform(1, 1); s.RenderTransform = size;
      var name = Ui.T(c.Name, 17, null, true, true); name.MaxHeight = 46; name.LineHeight = 22; name.TextTrimming = TextTrimming.CharacterEllipsis;
      s.Children.Add(Ui.Icon(c.Icon, 26, color).Align(HorizontalAlignment.Left, VerticalAlignment.Top).M(18, 17)); s.Children.Add(name.Align(HorizontalAlignment.Left, VerticalAlignment.Bottom).M(18, 0, 14, 14));
      var b = Ui.Wrap(s, c.Name, click); Action<double, int> to = (v, ms) => { Ui.Slide(size, ScaleTransform.ScaleXProperty, v, ms); Ui.Slide(size, ScaleTransform.ScaleYProperty, v, ms); };
      b.MouseEnter += (o, e) => s.Lit = true; b.MouseLeave += (o, e) => { if (!s.Busy) s.Lit = false; to(1, 200); }; b.GotKeyboardFocus += (o, e) => s.Lit = true; b.LostKeyboardFocus += (o, e) => { if (!s.Busy) s.Lit = false; };
      b.PreviewMouseLeftButtonDown += (o, e) => to(.975, 80); b.PreviewMouseLeftButtonUp += (o, e) => to(1, 220);
      return b;
    }
    void Mark(Run r) { TileShape s; if (shapes.TryGetValue(r.CommandId, out s)) s.Busy = hub.Runner.Busy; }

    UIElement Empty() {
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
      Func<int, string, string, string, FrameworkElement> step = (n, icon, title, text) => { var b = Ui.Glass(Ui.Col(5, Ui.Icon(icon, 26, Room.Accent).Align(HorizontalAlignment.Left).M(0, 0, 0, 12), Ui.T(title, 17, null, true), Ui.T(text, 14.5, R.Soft, false, true)), 20); b.Padding = new Thickness(20, 20, 20, 22); return b.M(n == 0 ? 0 : 14).At(n); };
      g.Children.Add(step(0, "circle", "Record", "Press Record and do something once, like opening your Downloads.")); g.Children.Add(step(1, "spark", "Name it", "Every step is written down for you. Choose a name and a colour.")); g.Children.Add(step(2, "phone", "Press it", "It is on your phone. Press it there and watch your laptop do it."));
      return g;
    }

    // ---- Sheets: one thing at a time, on a panel
    public void Sheet(FrameworkElement content, double width, Action closed = null) {
      onSheetClosed = closed;
      sheetLayer.Children.Clear();
      var dim = new Border { Background = Ui.Br(R.Dark ? Color.FromArgb(0xB3, 5, 6, 9) : Color.FromArgb(0x66, 0x20, 0x28, 0x38)) }; dim.MouseLeftButtonDown += (s, e) => CloseSheet();
      sheetLayer.Children.Add(dim);
      var panel = new Border { Background = Ui.Br(R.Panel), BorderBrush = Ui.Br(R.Line), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22), Padding = new Thickness(30, 26, 30, 28), Width = width, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24), Child = content };
      sheetLayer.Children.Add(panel);
      sheetLayer.Visibility = Visibility.Visible;
      Ui.Slide(dim, OpacityProperty, 1, 220, null, 0); Ui.Appear(panel, 26, 300);
    }
    public void CloseSheet() { var done = onSheetClosed; onSheetClosed = null; Ui.Slide(sheetLayer, OpacityProperty, 0, 150, null, 1, () => { sheetLayer.Visibility = Visibility.Collapsed; sheetLayer.BeginAnimation(OpacityProperty, null); sheetLayer.Children.Clear(); }); if (done != null) done(); }
    Grid Head(string title) { var g = new Grid(); g.Children.Add(Ui.H(title, 21).Align(HorizontalAlignment.Left)); g.Children.Add(Ui.IconBtn("x", "Close", CloseSheet).Align(HorizontalAlignment.Right).M(0, 0, -8)); return g; }

    // ---- One command: used right after recording, and for changing it later
    public void CommandSheet(Command c, bool fresh, string link = null) {
      var draft = Command.From(c.ToJson()); 
      var g = new Grid { Height = Math.Min(490, Math.Max(400, ActualHeight - 130)) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      g.Children.Add(Head(fresh ? "That’s recorded. Give it a name" : "Your command").At(0, 0, 2));
      var preview = new ContentControl { Focusable = false }; Action show = () => { TileShape s; var t = Tile(draft, out s, () => { }); t.Width = 206; t.Height = 126; preview.Content = t; }; show();
      var name = Ui.Field(draft.Name, "Name, such as “Open Downloads”", 17); name.TextChanged += (s, e) => { draft.Name = name.Text; show(); };
      var swatches = new WrapPanel(); Action paintSwatches = null; var picks = new WrapPanel { Margin = new Thickness(-4, 0, 0, 0) }; Action paintIcons = null;
      paintSwatches = () => { swatches.Children.Clear(); foreach (var name1 in Ui.Colors) { var k = name1; swatches.Children.Add(Swatch(Ui.ColorOf(k), draft.Color == k, "Colour " + k, () => { draft.Color = k; show(); paintSwatches(); paintIcons(); })); } };
      paintIcons = () => { picks.Children.Clear(); foreach (var k in PickIcons) { picks.Children.Add(Ui.Wrap(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Ui.Br(draft.Icon == k ? Ui.Fade(Ui.ColorOf(draft.Color), .18) : Ui.Fade(R.Ink, 0)), Child = Ui.Icon(k, 18, draft.Icon == k ? Ui.ColorOf(draft.Color) : R.Ink) }, "Picture " + k, () => { draft.Icon = k; show(); paintIcons(); })); } };
      paintSwatches(); paintIcons();
      g.Children.Add(Ui.Scroll(Ui.Col(16, preview.Align(HorizontalAlignment.Center), swatches.Align(HorizontalAlignment.Center), picks)).M(0, 18, 14).At(0, 1));

      var steps = new StackPanel(); Action list = null;
      list = () => { steps.Children.Clear(); for (int i = 0; i < draft.Steps.Count; i++) { var st = draft.Steps[i]; steps.Children.Add(Ui.Node(st, i == 0, i == draft.Steps.Count - 1, Room.Accent, () => { draft.Steps.Remove(st); list(); })); } if (draft.Steps.Count == 0) steps.Children.Add(Ui.T("No steps left.", 15, R.Soft)); };
      list();
      var right = new Grid(); right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); right.RowDefinitions.Add(new RowDefinition());
      right.Children.Add(name); right.Children.Add(Ui.T(fresh ? "This is what I saw you do. Remove anything that doesn’t belong." : "What it does", 14, R.Soft, false, true).M(4, 14, 0, 6).At(0, 1)); right.Children.Add(Ui.Scroll(steps).At(0, 2));
      g.Children.Add(right.M(18, 18, 0, 0).At(1, 1));

      Func<bool> keep = () => {
        if (draft.Name.Trim().Length == 0) { name.Focus(); Say("Give it a name first"); return false; }
        if (draft.Steps.Count == 0) { Say("There is nothing to save"); return false; }
        if (fresh) hub.Keep(draft.Name, draft.Color, draft.Icon, draft.Steps, link ?? draft.Link);
        else { c.Name = Util.Clip(draft.Name, 60); c.Color = draft.Color; c.Icon = draft.Icon; c.Steps = draft.Steps; hub.CommandsChanged(); }
        return true;
      };
      var foot = new Grid { Margin = new Thickness(0, 18, 0, 0) };
      var sure = false; Button away = null;
      away = Ui.Btn(fresh ? "Throw away" : "Delete", "trash", () => { if (!sure) { sure = true; away.Content = Ui.T("Really " + (fresh ? "throw away?" : "delete?"), 15, Ui.On(Ui.Red), true); away.Background = Ui.Br(Ui.Red); return; } if (!fresh) hub.Forget(c); CloseSheet(); }, Ui.Fade(R.Ink, 0));
      foot.Children.Add(away.Align(HorizontalAlignment.Left));
      foot.Children.Add(Ui.Row(10,
        Ui.Btn(fresh ? "Try it" : "Do it now", "play", () => { if (fresh) { Try(draft); return; } if (!keep()) return; CloseSheet(); Play(c); }),
        Ui.Strong("Save", "check", () => { if (keep()) CloseSheet(); })).Align(HorizontalAlignment.Right));
      g.Children.Add(foot.At(0, 2, 2));
      Sheet(g, 760);
      Dispatcher.BeginInvoke(new Action(() => { if (fresh) { name.Focus(); name.SelectAll(); } }), DispatcherPriority.Input);
    }
    static readonly string[] PickIcons = { "spark", "folder", "download", "film", "music", "image", "globe", "mail", "note", "book", "print", "code", "game", "camera", "calendar", "news", "bag", "cloud", "coffee", "house", "heart", "star" };

    void Play(Command c) { WindowState = WindowState.Minimized; var why = hub.Play(c.Id, null, null); if (why.Length > 0) { WindowState = WindowState.Normal; Say(why); } }
    void Try(Command draft) {
      WindowState = WindowState.Minimized; var run = hub.Runner.Start(draft);
      if (run == null) { WindowState = WindowState.Normal; Say("Still busy with another command"); return; }
      Action<Run> watch = null; watch = r => { if (r != run || r.State == "running" || r.State == "asking") return; hub.Runner.Changed -= watch; Dispatcher.BeginInvoke(new Action(() => { WindowState = WindowState.Normal; Activate(); Say(r.State == "done" ? "That worked" : r.State == "stopped" ? "Stopped" : r.Why); })); };
      hub.Runner.Changed += watch;
    }

    // ---- A phone or TV
    void DeviceSheet(Device d) {
      bool here = hub.Online(d.Id); bool tv = d.Kind == "tv";
      var list = Ui.Col(18, Head(d.Name), Ui.T(here ? "Connected right now." : tv ? "Not connected. Open Lanora on the TV." : "Not connected. Open Lanora on the phone.", 15.5, R.Soft, false, true));
      if (!tv) list.Children.Add(Big("phone", "See this phone on the laptop", here ? "Its screen opens in a small window. The phone asks you first." : "Open Lanora on the phone first.", here, () => { CloseSheet(); ShowPhone(d); }).M(0, 18));
      var sure = false; Button away = null; away = Ui.Btn("Remove " + (tv ? "this TV" : "this phone"), "trash", () => { if (!sure) { sure = true; away.Background = Ui.Br(Ui.Red); away.Content = Ui.T("Really remove? It can’t connect any more", 15, Ui.On(Ui.Red), true); return; } hub.Forget(d); CloseSheet(); });
      list.Children.Add(away.Align(HorizontalAlignment.Left).M(0, 18));
      Sheet(list, 480);
    }
    static Button Big(string icon, string title, string text, bool enabled, Action click) {
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
      g.Children.Add(Ui.Icon(icon, 28, R.Ink)); g.Children.Add(Ui.Col(1, Ui.T(title, 16.5, null, true), Ui.T(text, 14, R.Soft, false, true)).M(16).At(1));
      var b = Ui.Btn(title, null, click, Ui.Fade(R.Ink, .05), R.Ink, 15, 78); b.SetValue(Border.CornerRadiusProperty, new CornerRadius(16)); b.BorderBrush = Ui.Br(R.Line); b.BorderThickness = new Thickness(1); b.Padding = new Thickness(20, 0, 20, 0); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Content = g; b.IsEnabled = enabled;
      return b;
    }

    static Button Swatch(Color c, bool on, string says, Action click) { return Ui.Wrap(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), BorderBrush = Ui.Br(on ? c : Ui.Fade(c, 0)), BorderThickness = new Thickness(2), Background = Brushes.Transparent, Child = new Ellipse { Width = 20, Height = 20, Fill = Ui.Br(c) } }, says, click); }

    // ---- Settings
    public void Settings() {
      Func<string, string, UIElement, FrameworkElement> line = (title, text, right) => { var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.Children.Add(Ui.Col(0, Ui.T(title, 16, null, true), Ui.T(text, 13.5, R.Soft, false, true)).M(0, 0, 18)); ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center; g.Children.Add(right.At(1)); return g; };
      var name = Ui.Field(hub.Name, "Name of this laptop"); name.LostFocus += (s, e) => { if (name.Text.Trim().Length > 0) hub.Name = name.Text; };
      var looks = new StackPanel { Orientation = Orientation.Horizontal }; Action paint = null; var look = hub.Store.Settings.S("look", "evening"); Action redraw = () => { hub.Save(); Room.Choose(look, hub.Store.Settings.S("light", "ice")); Build(); Settings(); };
      paint = () => { looks.Children.Clear(); foreach (var p in new[] { new[] { "evening", "moon", "Dark" }, new[] { "day", "sun", "Light" }, new[] { "auto", "laptop", "Like Windows" } }) { var key = p[0]; bool on = look == key; looks.Children.Add(Ui.Btn(p[2], p[1], () => { hub.Store.Settings["look"] = look = key; redraw(); }, on ? Ui.Fade(R.Ink, .14) : Ui.Fade(R.Ink, 0), on ? R.Ink : R.Soft, 14, 36).M(looks.Children.Count > 0 ? 3 : 0)); } }; paint();
      var seg = new Border { Background = Ui.Br(R.Field), BorderBrush = Ui.Br(R.Line), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(4), Child = looks };
      var lights = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var name2 in Room.Lights.Keys) { var k = name2; lights.Children.Add(Swatch(Room.LightOf(k), Room.Light == k, "Colour " + k, () => { hub.Store.Settings["light"] = k; redraw(); })); }
      Func<string, UIElement, FrameworkElement> row = (title, right) => { var g = new Grid(); g.Children.Add(Ui.T(title, 16, null, true).Align(HorizontalAlignment.Left)); ((FrameworkElement)right).Align(HorizontalAlignment.Right); g.Children.Add(right); return g; };
      Sheet(Ui.Col(20, Head("Settings"),
        name,
        row("Look", seg), row("Colour", lights),
        line("Phones may use the whole laptop", "Off: phones can only press your commands and watch.", Ui.Switch(hub.FullControl, "Phones may use the whole laptop", on => hub.FullControl = on)),
        Privacy()), 520);
    }
    static FrameworkElement Privacy() {
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
      g.Children.Add(Ui.Icon("shield", 24, Ui.Good).Align(HorizontalAlignment.Left, VerticalAlignment.Top)); g.Children.Add(Ui.T("Nothing leaves your home. No account, no cloud. Phones connect straight to this laptop over your Wi-Fi, encrypted.", 14, R.Soft, false, true).M(12).At(1));
      return new Border { Background = Ui.Br(R.Field), BorderBrush = Ui.Br(R.Line), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 13, 16, 14), Child = g };
    }
  }
}

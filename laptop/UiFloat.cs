// The small windows: the recorder that floats while you work, and the pill that shows when someone is watching.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lanora {
  // Floats at the side while recording and draws the map of what you do.
  public sealed class RecorderWindow : LanoraWindow {
    readonly Recorder recorder; readonly StackPanel list = new StackPanel(); readonly ScrollViewer scroll; readonly TextBlock title; int shown = 0;
    public Action<List<Step>> Finished = delegate { };
    public RecorderWindow(Recorder recorder) : base(false, true) {
      this.recorder = recorder; Topmost = true; ShowInTaskbar = false; ShowActivated = false; Width = 316; SizeToContent = SizeToContent.Height; Title = "Lanora is recording";
      HideFromPhone();
      var r = Room.Now; Background = Ui.Br(r.Panel);
      var dot = new Ellipse { Width = 13, Height = 13, Fill = Ui.Br(Ui.Red), VerticalAlignment = VerticalAlignment.Center };
      if (!Ui.Still) dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .25, TimeSpan.FromMilliseconds(850)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
      title = Ui.H("Watching what you do", 16);
      var head = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Child = Ui.Row(11, dot, title) }; head.MouseLeftButtonDown += (s, e) => Drag(e);
      scroll = Ui.Scroll(list); scroll.MaxHeight = 330; scroll.MinHeight = 92;
      var foot = new Grid();
      foot.Children.Add(Ui.IconBtn("undo", "Take back the last step", () => recorder.RemoveLast(), 44).Align(HorizontalAlignment.Left).M(-8));
      foot.Children.Add(Ui.Strong("I’m done", "check", Finish, 15.5, 44).Align(HorizontalAlignment.Right));
      Content = Ui.Col(12, head, scroll, foot, Ui.T("Passwords are never saved.", 12.5, r.Soft)).M(20, 18, 18, 14);
      recorder.Changed += Refresh;
      Closed += (s, e) => recorder.Changed -= Refresh;
      Loaded += (s, e) => { var a = SystemParameters.WorkArea; Left = a.Right - ActualWidth - 22; Top = a.Top + (a.Height - 420) / 2; };
      Fill(new List<Step>());
    }
    void Refresh() { Dispatcher.BeginInvoke(new Action(() => Fill(recorder.Steps))); }
    public void Fill(List<Step> steps) {
      list.Children.Clear();
      if (steps.Count == 0) list.Children.Add(Ui.T("Go ahead, open an app or a folder. Every step shows up here.", 15, Room.Now.Soft, false, true).M(0, 10, 8));
      for (int i = 0; i < steps.Count; i++) { var node = Ui.Node(steps[i], i == 0, i == steps.Count - 1, Room.Accent, null); list.Children.Add(node); if (i >= shown) Ui.Appear(node, 16); }
      shown = steps.Count; title.Text = steps.Count == 0 ? "Watching what you do" : steps.Count == 1 ? "1 step" : steps.Count + " steps";
      Dispatcher.BeginInvoke(new Action(scroll.ScrollToEnd), DispatcherPriority.Loaded);
    }
    void Finish() { title.Text = "Just a moment"; System.Threading.ThreadPool.QueueUserWorkItem(x => { var steps = recorder.Stop(); Dispatcher.BeginInvoke(new Action(() => { Close(); Finished(steps); })); }); }
  }

  // Always visible while a phone is watching or a command is running. One press on Stop ends everything.
  // It says what is going on, then shrinks to a small handle. It stays wherever it is dragged, by the mouse or from the phone.
  public sealed class PillWindow : LanoraWindow {
    readonly Hub hub; readonly ContentControl body = new ContentControl { Focusable = false }; string drawn = ""; bool small;
    readonly DispatcherTimer shrink = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; string said = "";
    Point home, now; bool dragging; POINT grabbed; RECT from; // places are parts of the free room: 0,0 is top left and 1,1 is bottom right
    static readonly Room Dark = Room.Graphite; static readonly Color Paper = Dark.Ink; // always dark, so it is easy to spot
    static Button Go(string text, string icon, Action click) { return Ui.Btn(text, icon, click, Paper, Color.FromRgb(0x12, 0x15, 0x1D), 14, 34); }
    public PillWindow(Hub hub) : base(false, true) {
      this.hub = hub; Topmost = true; ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; MaxWidth = 620; Background = Ui.Br(Dark.Panel); Title = "Lanora bar"; Cursor = Cursors.SizeAll;
      HideFromPhone(); Content = body; var kept = hub.Store.Settings.O("bar"); home = now = new Point(Part(kept.N("x", 1)), Part(kept.N("y", 1)));
      SizeChanged += (s, e) => Place(); shrink.Tick += (s, e) => { shrink.Stop(); if (!small) { small = true; drawn = ""; Refresh(); } };
      MouseLeftButtonDown += (s, e) => { if (e.Handled || !CaptureMouse()) return; dragging = true; var down = PointToScreen(e.GetPosition(this)); grabbed = new POINT { X = (int)Math.Round(down.X), Y = (int)Math.Round(down.Y) }; Win.GetWindowRect(Handle, out from); };
      Action follow = () => { POINT p; Win.GetCursorPos(out p); var a = Free(); now = new Point(Part((from.Left + p.X - grabbed.X - a.Left) / Math.Max(1, a.Width)), Part((from.Top + p.Y - grabbed.Y - a.Top) / Math.Max(1, a.Height))); Place(); };
      MouseMove += (s, e) => { if (dragging) follow(); };
      LostMouseCapture += (s, e) => { if (!dragging) return; follow(); dragging = false; if (now == home) return; home = now; hub.Store.Settings["bar"] = new J().With("x", Math.Round(home.X, 4)).With("y", Math.Round(home.Y, 4)); hub.Save(); };
      MouseLeftButtonUp += (s, e) => { if (dragging) ReleaseMouseCapture(); };
      hub.Share.Changed += () => Dispatcher.BeginInvoke(new Action(Refresh)); hub.Runner.Changed += r => Dispatcher.BeginInvoke(new Action(Refresh)); hub.HandsChanged += () => Dispatcher.BeginInvoke(new Action(Refresh));
      hub.Runner.MakeRoom = (x, y) => {
        var h = IntPtr.Zero; bool hit = false;
        Dispatcher.Invoke(new Action(() => { if (!IsVisible) return; h = Handle; var r = Win.Frame(h); hit = x > r.Left - 12 && x < r.Right + 12 && y > r.Top - 12 && y < r.Bottom + 12; if (hit) StepAside(x, y); }));
        if (hit) System.Threading.Thread.Sleep(80);
      };
    }
    static double Part(double v) { return Math.Max(0, Math.Min(1, v)); }
    // Where its top left corner may be, in real dots.
    Rect Free() { var a = SystemParameters.WorkArea; var dot = VisualTreeHelper.GetDpi(this); double x = dot.DpiScaleX, y = dot.DpiScaleY; return new Rect((a.Left + 10) * x, (a.Top + 10) * y, Math.Max(0, (a.Width - 20 - ActualWidth) * x), Math.Max(0, (a.Height - 20 - ActualHeight) * y)); }
    // In one go. Setting Left and then Top moves it twice, and a mouse movement in between makes WPF forget the second one.
    void Place() { var a = Free(); if (Handle != IntPtr.Zero) Win.SetWindowPos(Handle, IntPtr.Zero, (int)Math.Round(a.Left + a.Width * now.X), (int)Math.Round(a.Top + a.Height * now.Y), 0, 0, 0x0015); }
    // A command is about to click right here: go to the farthest corner until the command is over.
    void StepAside(int x, int y) {
      var a = SystemParameters.WorkArea; var dot = VisualTreeHelper.GetDpi(this); double fx = (x / dot.DpiScaleX - a.Left) / a.Width, fy = (y / dot.DpiScaleY - a.Top) / a.Height;
      now = new Point(fx > .5 ? 0 : 1, fy > .5 ? 0 : 1); Place();
    }

    public void Refresh() {
      var run = hub.Runner.Current; bool busy = hub.Runner.Busy; var names = hub.Share.Viewers.Select(v => v.Device.Name).Distinct().ToList(); var hands = hub.Holding.Select(d => d.Name).Distinct().ToList();
      Seen(hands.Count > 0); if (!busy && !dragging && now != home) { now = home; Place(); }
      var says = hands.Count > 0 ? (hands.Count == 1 ? hands[0] + " is" : hands.Count + " devices are") + " controlling this laptop" : (names.Count == 1 ? names[0] + " is" : names.Count + " devices are") + " watching this screen";
      if (busy || says != said) { said = busy ? "" : says; small = false; shrink.Stop(); if (!busy) shrink.Start(); } // news is told in full first
      var key = (small ? "small" : "") + string.Join("|", names) + "/" + string.Join("|", hands) + (busy ? run.State + run.Doing + run.Question : "");
      if (key == drawn) return;
      drawn = key;
      if (!busy && names.Count == 0 && hands.Count == 0) { said = ""; shrink.Stop(); Hide(); return; }
      var ink = Paper; var row = new List<UIElement>();
      if (busy && run.State == "asking") {
        if (run.Ask == "password") {
          var box = new PasswordBox { Width = 190, Height = 32, FontSize = 16, VerticalContentAlignment = VerticalAlignment.Center, Background = Ui.Br(Dark.Raise), Foreground = Ui.Br(ink), CaretBrush = Ui.Br(ink), BorderThickness = new Thickness(0) }; AutomationProperties.SetName(box, "Password");
          Action ok = () => { var q = run.Question; var text = box.Password; box.Clear(); hub.Runner.Answer(q, new J().With("text", text)); };
          box.KeyDown += (s, e) => { if (e.Key == Key.Enter) ok(); };
          Win.SetWindowLong(Handle, -20, Win.GetWindowLong(Handle, -20) & ~0x08000000);
          row.Add(Ui.T(run.Why, 15, ink, true)); row.Add(box); row.Add(Go("OK", null, ok));
        } else {
          row.Add(Ui.T(run.Why, 15, ink, true, true)); var q = run.Question;
          if (run.Ask == "confirm") row.Add(Go("Yes", "check", () => hub.Runner.Answer(q, new J().With("choice", "yes"))));
          else { row.Add(Go("Try again", null, () => hub.Runner.Answer(q, new J().With("choice", "again")))); row.Add(Ui.Btn("Skip", null, () => hub.Runner.Answer(q, new J().With("choice", "skip")), Ui.Fade(ink, .14), ink, 14, 34)); }
        }
      } else if (busy) { row.Add(new Ellipse { Width = 10, Height = 10, Fill = Ui.Br(Color.FromRgb(0x8F, 0xB4, 0xFF)), VerticalAlignment = VerticalAlignment.Center }); row.Add(Ui.T(run.Doing, 15, ink, true)); } 
      Draw(row, says, hands.Count > 0);
      if (!IsVisible) { now = home; Show(); Place(); }
    }
    public void Preview(string says, bool pad, bool small) { this.small = small; Draw(new List<UIElement>(), says, pad); } // only for pictures of this window
    void Draw(List<UIElement> row, string says, bool pad) {
      var ink = Paper;
      if (row.Count == 0) { row.Add(Ui.Icon(pad ? "pad" : "eye", 18, Color.FromRgb(0x8F, 0xB4, 0xFF))); if (!small) row.Add(Ui.T(says, 15, ink, true)); }
      row.Insert(0, Ui.Icon("grip", 16, Ui.Fade(ink, .5), 2.6)); ToolTip = small ? says + ". Drag to move." : null;
      var stop = Ui.Btn(small ? null : "Stop", "stop", () => hub.StopAll(), Color.FromRgb(0xFF, 0x6B, 0x5E), null, 14, small ? 30 : 34); stop.Cursor = Cursors.Hand; AutomationProperties.SetName(stop, "Stop"); if (small) stop.ToolTip = "Stop"; row.Add(stop);
      body.Content = Ui.Row(small ? 8 : 12, row.ToArray()).M(small ? 9 : 14, small ? 6 : 9, small ? 7 : 10, small ? 6 : 9);
    }
  }

  // Adding a phone or TV: get the app, then check one number on both screens.
  public sealed class AddWindow : LanoraWindow {
    readonly Hub hub; readonly ContentControl body = new ContentControl { Focusable = false }; readonly string address; bool finished; readonly Func<Way> way; readonly Action<Action<bool>> letIn;
    public AddWindow(Hub hub, string address, string download, Func<Way> way, Action<Action<bool>> letIn) : base(false, false) {
      this.hub = hub; this.address = address; this.way = way; this.letIn = letIn; Width = 580; Height = 500; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.Br(Room.Now.Panel); Title = "Add a phone or TV"; HideFromPhone();
      var g = new Grid { Background = Brushes.Transparent }; g.MouseLeftButtonDown += (s, e) => Drag(e);
      g.Children.Add(body); g.Children.Add(Ui.IconBtn("x", "Close", Close).Align(HorizontalAlignment.Right, VerticalAlignment.Top).M(0, 16, 16)); Content = g;
      Action<Pairing> pair = p => Dispatcher.BeginInvoke(new Action(() => { if (finished) return; busy = p != null; if (p == null) Waiting(download); else Number(p); })); Action<Device> added = d => Dispatcher.BeginInvoke(new Action(() => Done(d)));
      hub.PairChanged += pair; hub.Added += added;
      Loaded += (s, e) => hub.OpenPairing(); Closed += (s, e) => { hub.PairChanged -= pair; hub.Added -= added; if (!finished) hub.ClosePairing(); };
      Waiting(download);
      var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; look.Tick += (s, e) => { if (shut && !finished && !busy && way() == Way.Open) Waiting(download); }; look.Start(); Closed += (s, e) => look.Stop(); // phones were let in: carry on
    }
    bool busy;
    public void Waiting(string download) {
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      Func<string, string, string, FrameworkElement> step = (n, title, text) => { var s = new Grid(); s.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); s.ColumnDefinitions.Add(new ColumnDefinition()); s.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Background = Ui.Br(Ui.Fade(Room.Accent, .16)), BorderBrush = Ui.Br(Ui.Fade(Room.Accent, .5)), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Child = Ui.H(n, 14, Room.Accent).Align(HorizontalAlignment.Center) }); s.Children.Add(Ui.Col(1, Ui.T(title, 16.5, null, true, true), Ui.T(text, 14.5, Room.Now.Soft, false, true)).M(13, 3).At(1)); return s; };
      g.Children.Add(Ui.Col(20, download != null ? step("1", "Scan this with your phone", "With its normal camera. Lanora opens and connects. If the phone doesn’t have it yet, it downloads first.") : step("1", "Open Lanora on the phone or TV", "It finds this laptop by itself. It must be on the same Wi-Fi."), step("2", "Say yes on both", "Both screens show the same number."),
        step("?", download != null ? "No camera, or a TV?" : "It doesn’t show up?", download != null ? "On the phone, just open Lanora. On a TV, type this in the Downloader app: " + address + ":" + Gift.Port + "/tv" : "Type " + address + " there.")));
      if (download != null) { var qr = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(14), Width = 186, Height = 186, VerticalAlignment = VerticalAlignment.Top, Child = new Image { Source = Qr.Picture(download), Stretch = Stretch.Uniform } }; RenderOptions.SetBitmapScalingMode(((Image)qr.Child), BitmapScalingMode.NearestNeighbor); AutomationProperties.SetName(qr, "Code for your phone: " + download); g.Children.Add(qr.M(24).At(1)); }
      body.Content = Ui.Col(26, Ui.H("Add a phone or TV", 22), g, new Border { Background = Ui.Br(Room.Now.Field), BorderBrush = Ui.Br(Room.Now.Line), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 11, 16, 12), Child = Wait() }).M(34, 28, 34, 0);
    }
    bool shut; // Windows keeps phones out
    FrameworkElement Wait() {
      shut = way() != Way.Open; if (!shut) return Ui.Row(11, Ui.Icon("wifi", 19, Room.Now.Soft), Ui.T("Waiting for a phone or TV…", 15, Room.Now.Soft));
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); bool all = way() == Way.Shut;
      g.Children.Add(Ui.Col(0, Ui.T("Windows keeps phones out", 15, Ui.Red, true), Ui.T(all ? "It is set to block everything. Switch that off in its firewall settings." : "Press Fix, and then Yes when Windows asks.", 13.5, Room.Now.Soft, false, true)));
      g.Children.Add(Ui.Strong(all ? "Open" : "Fix", null, () => { if (all) { try { System.Diagnostics.Process.Start("firewall.cpl"); } catch (Exception) { } } else letIn(ok => { }); }, 14, 36).M(14).At(1)); return g;
    }
    static FrameworkElement Big(string number) { var g = new TileShape { Color = Room.Accent, Radius = 22, Margin = new Thickness(0, 10, 0, 6) }; g.Children.Add(Ui.H(number, 58).Align(HorizontalAlignment.Center).M(52, 22, 52, 20)); return g.Align(HorizontalAlignment.Center); }
    public void Number(Pairing p) {
      var c = Ui.Col(14, Ui.H("Is this number on “" + Util.Clip(p.Name, 22) + "”?", 20).Align(HorizontalAlignment.Center), Big(p.Number), Ui.T(p.HereYes ? "Now press Yes on the " + (p.Kind == "tv" ? "TV." : "phone.") : "If the numbers are different, press No.", 15.5, Room.Now.Soft).Align(HorizontalAlignment.Center));
      if (!p.HereYes) c.Children.Add(Ui.Row(12, Ui.Btn("No", "x", Close, null, null, 16, 50), Ui.Strong("Yes, the same number", "check", () => { hub.SayMatch(); if (!finished) Number(p); }, 16, 50)).Align(HorizontalAlignment.Center).M(0, 20));
      body.Content = c.Align(HorizontalAlignment.Center);
    }
    void Done(Device d) {
      finished = true;
      var g = new TileShape { Color = Ui.Good, Width = 92, Height = 92, Radius = 26 }; g.Children.Add(Ui.Icon("check", 40, Ui.Good, 2.2).Align(HorizontalAlignment.Center));
      body.Content = Ui.Col(16, g.Align(HorizontalAlignment.Center), Ui.H("“" + Util.Clip(d.Name, 24) + "” is added", 21).Align(HorizontalAlignment.Center), Ui.T("Your commands are already there.", 16, Room.Now.Soft).Align(HorizontalAlignment.Center), Ui.Strong("Good", "check", Close, 16, 48).Align(HorizontalAlignment.Center).M(0, 22)).Align(HorizontalAlignment.Center);
      Ui.Appear((FrameworkElement)body.Content);
    }
  }

  // The phone's screen on the laptop. Clicks and typing go to the phone.
  public sealed class PhoneWindow : LanoraWindow {
    readonly Hub hub; readonly Device device; readonly Image picture = new Image { Stretch = Stretch.Uniform }; readonly ContentControl note = new ContentControl { Focusable = false }; readonly Border screen; readonly Grid bar; readonly Panel keys;
    WriteableBitmap bitmap; IntPtr decoder; PictureCallback onPicture; readonly object gate = new object(); bool live, down; double ratio = 0; int drawing;
    public PhoneWindow(Hub hub, Device device) : base(true, false) {
      this.hub = hub; this.device = device; Width = 400; Height = 800; MinWidth = 260; MinHeight = 420; Title = device.Name; Background = Ui.Br(Room.Graphite.Low); WindowStartupLocation = WindowStartupLocation.CenterScreen;
      var ink = Room.Graphite.Ink;
      var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
      var top = new Grid { Background = Brushes.Transparent }; top.MouseLeftButtonDown += (s, e) => Drag(e); top.Children.Add(Ui.Row(9, Ui.Icon("phone", 17, ink), Ui.T(device.Name, 15.5, ink, true)).Align(HorizontalAlignment.Left).M(18)); top.Children.Add(Ui.IconBtn("x", "Close", Close, 34, ink).Align(HorizontalAlignment.Right).M(0, 0, 8)); g.Children.Add(top);
      screen = new Border { Background = Brushes.Black, Child = picture, Margin = new Thickness(8, 0, 8, 0), Focusable = true, FocusVisualStyle = null }; g.Children.Add(screen.At(0, 1)); g.Children.Add(note.At(0, 1));
      keys = (Panel)Ui.Row(22, Ui.IconBtn("back", "Back", () => Send(new J("nav").With("k", "back")), 44, ink), Ui.IconBtn("circle", "Home", () => Send(new J("nav").With("k", "home")), 44, ink), Ui.IconBtn("menu", "Open apps", () => Send(new J("nav").With("k", "recents")), 44, ink)); keys.HorizontalAlignment = HorizontalAlignment.Center; foreach (UIElement b in keys.Children) b.Focusable = false; // so the space bar types on the phone
      bar = new Grid(); bar.Children.Add(keys); g.Children.Add(bar.At(0, 2));
      Content = g; KeyboardNavigation.SetTabNavigation(g, KeyboardNavigationMode.None);
      picture.MouseLeftButtonDown += (s, e) => { screen.Focus(); down = true; picture.CaptureMouse(); Touch("down", e.GetPosition(picture)); e.Handled = true; };
      picture.MouseMove += (s, e) => { if (down) Touch("move", e.GetPosition(picture)); };
      picture.MouseLeftButtonUp += (s, e) => { if (!down) return; down = false; picture.ReleaseMouseCapture(); Touch("up", e.GetPosition(picture)); };
      picture.MouseRightButtonUp += (s, e) => Send(new J("nav").With("k", "back"));
      picture.MouseWheel += (s, e) => { var p = e.GetPosition(picture); Send(new J("wheel").With("x", X(p)).With("y", Y(p)).With("d", e.Delta)); };
      TextInput += (s, e) => { if (e.Text.Length > 0 && !char.IsControl(e.Text[0])) Send(new J("type").With("v", e.Text)); };
      PreviewKeyDown += (s, e) => { string k = e.Key == Key.Back ? "backspace" : e.Key == Key.Enter ? "enter" : e.Key == Key.Escape ? "back" : null; if (k == "back") Send(new J("nav").With("k", k)); else if (k != null) Send(new J("press").With("v", k)); if (k != null) e.Handled = true; };
      hub.Picture += OnVideo; hub.FromPhone += OnNews;
      onPicture = Paint; decoder = Engine.LanoraDecoderStart(onPicture, IntPtr.Zero);
      Loaded += (s, e) => { if (!hub.Send(device.Id, new J("mirror").With("on", true).With("from", hub.Name))) Note("phone", "Open Lanora on " + device.Name, "Then try again."); };
      Closed += (s, e) => { hub.Picture -= OnVideo; hub.FromPhone -= OnNews; hub.Send(device.Id, new J("mirror").With("on", false)); lock (gate) { Engine.LanoraDecoderStop(decoder); decoder = IntPtr.Zero; } };
      Note("phone", "Look at your phone", "It asks whether this laptop may see its screen. Nothing is shown until you say yes there.");
    }
    void Send(J j) { hub.Send(device.Id, j); }
    double X(Point p) { return Math.Max(0, Math.Min(1, p.X / Math.Max(1, picture.ActualWidth))); }
    double Y(Point p) { return Math.Max(0, Math.Min(1, p.Y / Math.Max(1, picture.ActualHeight))); }
    void Touch(string a, Point p) { Send(new J("touch").With("a", a).With("x", X(p)).With("y", Y(p))); }
    void Note(string icon, string title, string text) { var ink = Room.Graphite.Ink; note.Content = icon == null ? null : Ui.Col(10, Ui.Icon(icon, 44, ink, 1.6).Align(HorizontalAlignment.Center), Centered(Ui.T(title, 20, ink, true, true)), Centered(Ui.T(text, 15, Room.Graphite.Soft, false, true))).Align(HorizontalAlignment.Center).M(34, 0, 34); }
    static TextBlock Centered(TextBlock t) { t.TextAlignment = TextAlignment.Center; return t; }

    void OnNews(Device d, J m) {
      if (d.Id != device.Id) return;
      Dispatcher.BeginInvoke(new Action(() => {
        if (m.S("t") == "mirror") { live = m.B("on"); if (!live) { picture.Source = null; bitmap = null; Note("phone", "The phone stopped showing its screen", "Close this window and open it again to start over."); } }
        else if (m.S("say") == "no") Note("lock", "Not allowed on the phone", "That’s fine. Try again whenever you like.");
        else if (m.S("say") == "hands") Hands(true);
        else if (m.S("say") == "nohands") Hands(false, m.B("can"));
      }));
    }
    void Hands(bool on, bool can = true) { bar.Children.Clear(); if (on) bar.Children.Add(keys); else bar.Children.Add(Centered(Ui.T(can ? "You can watch. To click too, switch on “Lanora” under Accessibility on the phone." : "You can watch here. This version of the phone app cannot be clicked.", 13.5, Room.Graphite.Soft, false, true)).M(16, 0, 16)); }
    void OnVideo(Device d, byte[] data, bool key, long time) { if (d.Id != device.Id) return; lock (gate) if (decoder != IntPtr.Zero) Engine.LanoraDecoderPush(decoder, data, data.Length, time); }
    void Paint(IntPtr user, IntPtr bgra, int w, int h, int stride) {
      if (System.Threading.Interlocked.CompareExchange(ref drawing, 1, 0) != 0) return; // still showing the last one: skip, never queue
      var copy = new byte[stride * h]; System.Runtime.InteropServices.Marshal.Copy(bgra, copy, 0, copy.Length);
      Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() => {
        try {
          if (bitmap == null || bitmap.PixelWidth != w || bitmap.PixelHeight != h) { bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); picture.Source = bitmap; Note(null, null, null); Fit(w, h); }
          bitmap.WritePixels(new Int32Rect(0, 0, w, h), copy, stride, 0);
        } finally { drawing = 0; }
      }));
    }
    void Fit(int w, int h) { double r = w / (double)h; if (Math.Abs(r - ratio) < .01) return; ratio = r; var a = SystemParameters.WorkArea; double tall = r < 1 ? Math.Min(a.Height * .9, 860) - 102 : Math.Min(a.Width * .7, 1000) / r; Height = tall + 102; Width = tall * r + 16; Left = Math.Max(a.Left, Math.Min(Left, a.Right - Width)); Top = Math.Max(a.Top, Math.Min(Top, a.Bottom - Height)); }
  }
}

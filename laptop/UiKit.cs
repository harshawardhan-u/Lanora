// The look of Lanora on the laptop: dark glass, thin lines, a quiet field of dots, and a few plain building blocks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace Lanora {
  // The only strong colours belong to the commands. Everything else is graphite, or frost in the light look.
  public sealed class Room {
    public Color Top, Low, Panel, Raise, Field, Ink, Soft, Line; public bool Dark;
    public static readonly Room Graphite = new Room { Dark = true, Top = C("#171A23"), Low = C("#0B0D12"), Panel = C("#181B24"), Raise = C("#242936"), Field = C("#10131A"), Ink = C("#F0F2F7"), Soft = C("#99A1B3"), Line = C("#1AFFFFFF") };
    public static readonly Room Frost = new Room { Top = C("#F1F3F7"), Low = C("#E2E6ED"), Panel = C("#FFFFFF"), Raise = C("#E9ECF2"), Field = C("#F1F3F7"), Ink = C("#14171F"), Soft = C("#596274"), Line = C("#1F101828") };
    public static Room Now = Graphite;
    // The colour of light people choose: pointer, switches and whatever is on.
    public static readonly Dictionary<string, Color[]> Lights = new Dictionary<string, Color[]> { { "ice", new[] { C("#8FB4FF"), C("#3A6BE0") } }, { "mint", new[] { C("#6FE3C4"), C("#0F8F73") } }, { "violet", new[] { C("#B79BFF"), C("#7448E0") } }, { "amber", new[] { C("#FFC36B"), C("#B4700A") } }, { "rose", new[] { C("#FF93AE"), C("#D03A63") } } };
    public static string Light = "ice"; public static Color LightOf(string name) { Color[] c; return (Lights.TryGetValue(name ?? "", out c) ? c : Lights["ice"])[Now.Dark ? 0 : 1]; } public static Color Accent { get { return LightOf(Light); } }
    static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
    public static void Choose(string look, string light = null) {
      bool dark = look == "evening" || look != "day" && !LightApps();
      Now = dark ? Graphite : Frost; if (light != null) Light = light;
    }
    static bool LightApps() { try { return Equals(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 1); } catch (Exception) { return false; } }
  }

  public static class Ui {
    static readonly Dictionary<string, Color[]> Hues = new Dictionary<string, Color[]> { { "tomato", new[] { C("#FF7A66"), C("#D9452F") } }, { "mustard", new[] { C("#FFC05C"), C("#B97A08") } }, { "teal", new[] { C("#4FD8C4"), C("#0E8C7C") } }, { "plum", new[] { C("#C08CFF"), C("#8246D2") } }, { "sky", new[] { C("#74B4FF"), C("#2A78D0") } }, { "moss", new[] { C("#A6DB6C"), C("#528A1C") } }, { "blush", new[] { C("#FF9CC2"), C("#CB4680") } }, { "ink", new[] { C("#A7B0C4"), C("#566077") } } };
    public static IEnumerable<string> Colors { get { return Hues.Keys; } }
    public static Color Red { get { return Room.Now.Dark ? C("#FF6B5E") : C("#D13B2E"); } } public static Color Good { get { return Room.Now.Dark ? C("#6FE3A5") : C("#1C8F57"); } }
    static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
    public static Color ColorOf(string name) { Color[] c; return (Hues.TryGetValue(name ?? "", out c) ? c : Hues["teal"])[Room.Now.Dark ? 0 : 1]; }
    public static Color On(Color back) { return .299 * back.R + .587 * back.G + .114 * back.B > 143 ? C("#12151D") : C("#FFFFFF"); }
    public static Color Mix(Color a, Color b, double t) { return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
    public static Color Fade(Color c, double alpha) { return Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B); }
    public static SolidColorBrush Br(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    static FontFamily font, wide;
    static FontFamily Find(string name) { var folder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "look") + "\\"; return Directory.Exists(folder) ? new FontFamily(new Uri(folder), "./#" + name + ", Segoe UI, Nirmala UI") : new FontFamily("Segoe UI, Nirmala UI"); }
    public static FontFamily Font { get { return font ?? (font = Find("Lanora Anek")); } }
    public static FontFamily Wide { get { return wide ?? (wide = Find("Lanora Wide")); } }

    // ---- Building blocks
    public static TextBlock T(string text, double size = 15, Color? color = null, bool bold = false, bool wrap = false) {
      return new TextBlock { Text = text, FontFamily = Font, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Br(color ?? Room.Now.Ink), TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    }
    // Titles and big numbers, in the wide cut.
    public static TextBlock H(string text, double size, Color? color = null, bool wrap = false) { var t = T(text, size, color, false, wrap); t.FontFamily = Wide; return t; }
    public static FrameworkElement Icon(string name, double size, Color color, double weight = 1.8) {
      string d; if (!Icons.All.TryGetValue(name ?? "", out d)) d = Icons.All["spark"];
      var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Stroke = Br(color), StrokeThickness = weight, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
      var canvas = new Canvas { Width = 24, Height = 24 }; canvas.Children.Add(path);
      return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
    }
    public static StackPanel Row(double gap, params UIElement[] items) { return Stack(Orientation.Horizontal, gap, items); }
    public static StackPanel Col(double gap, params UIElement[] items) { return Stack(Orientation.Vertical, gap, items); }
    static StackPanel Stack(Orientation o, double gap, UIElement[] items) {
      var p = new StackPanel { Orientation = o };
      foreach (var i in items.Where(i => i != null)) { var f = i as FrameworkElement; if (f != null && p.Children.Count > 0) { var m = f.Margin; f.Margin = o == Orientation.Horizontal ? new Thickness(m.Left + gap, m.Top, m.Right, m.Bottom) : new Thickness(m.Left, m.Top + gap, m.Right, m.Bottom); } p.Children.Add(i); }
      return p;
    }
    public static T At<T>(this T e, int col = 0, int row = 0, int colSpan = 1, int rowSpan = 1) where T : UIElement { Grid.SetColumn(e, col); Grid.SetRow(e, row); Grid.SetColumnSpan(e, colSpan); Grid.SetRowSpan(e, rowSpan); return e; }
    public static T M<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
    public static T Align<T>(this T e, HorizontalAlignment h, VerticalAlignment v = VerticalAlignment.Center) where T : FrameworkElement { e.HorizontalAlignment = h; e.VerticalAlignment = v; return e; }

    static readonly ControlTemplate Pill = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
      <Grid><Border x:Name='ring' CornerRadius='{TemplateBinding Border.CornerRadius}' BorderThickness='2' BorderBrush='{TemplateBinding Foreground}' Margin='-4' Opacity='0'/>
        <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='{TemplateBinding Border.CornerRadius}'>
          <Grid><Border x:Name='over' CornerRadius='{TemplateBinding Border.CornerRadius}' Background='{TemplateBinding Foreground}' Opacity='0'/><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Grid></Border></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='over' Property='Opacity' Value='.10'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='over' Property='Opacity' Value='.20'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='ring' Property='Opacity' Value='.8'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static readonly ControlTemplate Bare = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Grid Background='Transparent'><ContentPresenter/></Grid></ControlTemplate>");

    public static Button Btn(string text, string icon, Action click, Color? back = null, Color? ink = null, double size = 15, double height = 42) {
      var b = back ?? Fade(Room.Now.Ink, Room.Now.Dark ? .08 : .06); var i = ink ?? (back.HasValue && back.Value.A > 128 ? On(back.Value) : Room.Now.Ink);
      var button = new Button { Template = Pill, Background = Br(b), Foreground = Br(i), BorderThickness = new Thickness(0), Height = height, Padding = new Thickness(text == null ? 0 : height * .42, 0, text == null ? 0 : height * .46, 0), Cursor = Cursors.Hand, FocusVisualStyle = null, HorizontalContentAlignment = HorizontalAlignment.Center };
      if (text == null) button.Width = height;
      button.SetValue(Border.CornerRadiusProperty, new CornerRadius(height * .29));
      button.Content = text == null ? Icon(icon, height * .48, i) : icon == null ? (UIElement)T(text, size, i, true) : Row(8, Icon(icon, size * 1.2, i), T(text, size, i, true));
      if (text != null) AutomationProperties.SetName(button, text);
      button.Click += (s, e) => { e.Handled = true; click(); };
      return button;
    }
    // The one button that matters most.
    public static Button Strong(string text, string icon, Action click, double size = 15, double height = 42) { return Btn(text, icon, click, Room.Now.Ink, Room.Now.Dark ? C("#12151D") : C("#FFFFFF"), size, height); }
    // Dark glass: flat, with one thin line around it.
    public static Border Glass(UIElement child, double radius = 18, Color? back = null) { return new Border { Child = child, Background = Br(back ?? Room.Now.Panel), BorderBrush = Br(Room.Now.Line), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius) }; }
    public static Button IconBtn(string icon, string says, Action click, double size = 38, Color? ink = null) { var b = Btn(null, icon, click, Fade(Room.Now.Ink, 0), ink ?? Room.Now.Ink, 15, size); b.ToolTip = says; AutomationProperties.SetName(b, says); return b; }
    public static Button Wrap(FrameworkElement content, string says, Action click) { var b = new Button { Template = Bare, Content = content, Cursor = Cursors.Hand, FocusVisualStyle = null }; AutomationProperties.SetName(b, says); b.Click += (s, e) => { e.Handled = true; click(); }; return b; }

    public static TextBox Field(string value, string hint, double size = 16) {
      var box = (TextBox)XamlReader.Parse(@"<TextBox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><TextBox.Template><ControlTemplate TargetType='TextBox'>
        <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='14' Padding='14,0'><Grid><TextBlock x:Name='hint' Text='{TemplateBinding Tag}' Foreground='{TemplateBinding Foreground}' Opacity='0' VerticalAlignment='Center' Margin='2,0'/><ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/></Grid></Border>
        <ControlTemplate.Triggers><Trigger Property='Text' Value=''><Setter TargetName='hint' Property='Opacity' Value='.55'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='" + Room.Accent + "'/></Trigger></ControlTemplate.Triggers></ControlTemplate></TextBox.Template></TextBox>");
      box.Text = value; box.Tag = hint; box.FontFamily = Font; box.FontSize = size; box.Height = 46; box.MaxLength = 60;
      box.Background = Br(Room.Now.Field); box.Foreground = box.CaretBrush = Br(Room.Now.Ink); box.BorderBrush = Br(Room.Now.Line); box.SelectionBrush = Br(Room.Accent);
      AutomationProperties.SetName(box, hint);
      return box;
    }

    public static UIElement Switch(bool on, string says, Action<bool> changed) {
      Func<Color> back = () => on ? Room.Accent : Fade(Room.Now.Ink, .16);
      var knob = new Ellipse { Width = 20, Height = 20, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0), RenderTransform = new TranslateTransform(on ? 20 : 0, 0) };
      var track = new Border { Width = 48, Height = 28, CornerRadius = new CornerRadius(14), Background = Br(back()), Child = knob };
      return Wrap(track, says, () => { on = !on; track.Background = Br(back()); Slide(knob.RenderTransform, TranslateTransform.XProperty, on ? 20 : 0, 200); changed(on); });
    }

    public static ScrollViewer Scroll(UIElement content) {
      var s = (ScrollViewer)XamlReader.Parse(@"<ScrollViewer xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' Focusable='False'><ScrollViewer.Resources><Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Margin='3,2,1,2' Background='#667B8499'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style></ScrollViewer.Resources></ScrollViewer>");
      s.Content = content;
      return s;
    }

    public static readonly IEasingFunction Soft = new CubicEase { EasingMode = EasingMode.EaseOut }, Spring = new BackEase { Amplitude = .45, EasingMode = EasingMode.EaseOut };
    public static bool Still { get { return !SystemParameters.ClientAreaAnimation; } } // respects "show animations: off"
    public static void Slide(Animatable what, DependencyProperty p, double to, int ms, IEasingFunction ease = null, double? from = null, Action done = null) {
      var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Still ? 1 : ms)) { EasingFunction = ease ?? Soft }; if (from.HasValue) a.From = from;
      if (done != null) a.Completed += (s, e) => done();
      what.BeginAnimation(p, a);
    }
    public static void Slide(UIElement what, DependencyProperty p, double to, int ms, IEasingFunction ease = null, double? from = null, Action done = null) {
      var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Still ? 1 : ms)) { EasingFunction = ease ?? Soft }; if (from.HasValue) a.From = from;
      if (done != null) a.Completed += (s, e) => done();
      what.BeginAnimation(p, a);
    }
    public static void Appear(FrameworkElement e, double rise = 14, int ms = 320) { var t = new TranslateTransform(); e.RenderTransform = t; Slide(e, UIElement.OpacityProperty, 1, ms, null, 0); Slide(t, TranslateTransform.YProperty, 0, ms, null, rise); }

    // The app's own icon, so a step looks like the thing it does.
    static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
    public static FrameworkElement AppIcon(string exe, double size) {
      ImageSource source;
      if (!icons.TryGetValue(exe ?? "", out source)) {
        try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(exe)) { source = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); source.Freeze(); } } catch (Exception) { source = null; }
        icons[exe ?? ""] = source;
      }
      if (source == null) return null;
      var image = new Image { Source = source, Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality); return image;
    }
    public static string StepIcon(Step s) { return s.Type == "open" ? "spark" : s.Type == "text" ? s.Secret ? "key" : "keyboard" : s.Type == "key" ? "keyboard" : s.Type == "scroll" ? "scroll" : "pointer"; }

    // One recorded step: a point on a thin line. All of them together are the "map" of a command.
    public static FrameworkElement Node(Step s, bool first, bool last, Color line, Action remove) {
      var g = new Grid { MinHeight = 50 }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      foreach (bool up in new[] { true, false }) if (up ? !first : !last) g.Children.Add(new Border { Width = 1.5, Background = Br(Fade(line, .55)), VerticalAlignment = up ? VerticalAlignment.Top : VerticalAlignment.Stretch, Height = up ? 9 : double.NaN, Margin = new Thickness(0, up ? 0 : 41, 0, 0) });
      var app = AppIcon(s.Exe, 18);
      g.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Background = Br(Room.Now.Raise), BorderBrush = Br(Fade(line, .7)), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 0, 0), Child = app ?? Icon(StepIcon(s), 16, Room.Now.Ink) });
      var words = Col(0, T(s.Say(), 15, null, true));
      if (s.Confirm) words.Children.Add(T("Asks you first, to be safe", 12.5, line)); else if (s.Type != "open" && s.App.Length > 0) words.Children.Add(T("in " + s.App, 12.5, Room.Now.Soft));
      words.VerticalAlignment = VerticalAlignment.Top; words.Margin = new Thickness(9, words.Children.Count > 1 ? 6 : 14, 4, 4);
      g.Children.Add(words.At(1));
      if (remove != null) g.Children.Add(IconBtn("x", "Remove this step", remove, 30, Room.Now.Soft).At(2).Align(HorizontalAlignment.Right, VerticalAlignment.Top).M(0, 10));
      return g;
    }

    public static ImageSource Shot(Visual v, double w, double h, double scale) { var r = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); r.Render(v); return r; }
  }

  // A tile of dark glass, lit from one corner in the colour of its command. While it works, a light runs along its edge.
  public sealed class TileShape : Grid {
    static readonly DependencyProperty GlowProperty = DependencyProperty.Register("Glow", typeof(double), typeof(TileShape), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public Color Color; public double Radius = 20; bool busy; Rectangle runner;
    public bool Lit { set { Ui.Slide(this, GlowProperty, value ? 1 : 0, value ? 110 : 380); } }
    public bool Busy {
      get { return busy; }
      set {
        if (busy == value) return; busy = value; Lit = value; if (runner != null) { Children.Remove(runner); runner = null; } if (!value || ActualWidth < 10) return;
        double all = (2 * (ActualWidth + ActualHeight - 4 * Radius) + 2 * Math.PI * Radius) / 2.6, piece = all * .22;
        runner = new Rectangle { RadiusX = Radius - 1, RadiusY = Radius - 1, Stroke = Ui.Br(Ui.Mix(Color, Colors.White, .45)), StrokeThickness = 2.6, StrokeDashArray = new DoubleCollection { piece, all - piece }, StrokeDashCap = PenLineCap.Round, IsHitTestVisible = false }; Children.Add(runner);
        if (!Ui.Still) runner.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(all, 0, TimeSpan.FromSeconds(1.9)) { RepeatBehavior = RepeatBehavior.Forever });
      }
    }
    protected override void OnRender(DrawingContext d) {
      double w = ActualWidth, h = ActualHeight, g = (double)GetValue(GlowProperty); if (w < 10 || h < 10) return; var r = Room.Now; var box = new Rect(.5, .5, w - 1, h - 1);
      d.DrawRoundedRectangle(Ui.Br(r.Panel), null, box, Radius, Radius);
      double reach = Math.Max(w, h) * 1.05, k = .62 + .38 * g; var light = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(w * .06, 0), GradientOrigin = new Point(w * .06, 0), RadiusX = reach, RadiusY = reach };
      light.GradientStops.Add(new GradientStop(Ui.Fade(Color, (r.Dark ? .30 : .24) * k), 0)); light.GradientStops.Add(new GradientStop(Ui.Fade(Color, (r.Dark ? .09 : .07) * k), .5)); light.GradientStops.Add(new GradientStop(Ui.Fade(Color, 0), 1));
      var line = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) }; line.GradientStops.Add(new GradientStop(Ui.Fade(Color, .62), 0)); line.GradientStops.Add(new GradientStop(r.Line, .55));
      d.DrawRoundedRectangle(light, new Pen(line, 1), box, Radius, Radius);
      if (g > 0) d.DrawRoundedRectangle(null, new Pen(Ui.Br(Ui.Fade(Color, .7 * g)), 1.4), new Rect(1, 1, w - 2, h - 2), Radius, Radius);
    }
  }

  // Lays tiles out in even columns that always fill the width.
  public sealed class Tiles : Panel {
    public double Least = 206, Tall = 126, Gap = 14; int cols = 1; double each;
    protected override Size MeasureOverride(Size s) {
      double w = double.IsInfinity(s.Width) ? 900 : s.Width; cols = Math.Max(1, (int)((w + Gap) / (Least + Gap))); each = (w - Gap * (cols - 1)) / cols;
      foreach (UIElement e in InternalChildren) e.Measure(new Size(each, Tall)); int rows = (InternalChildren.Count + cols - 1) / cols; return new Size(w, Math.Max(0, rows * (Tall + Gap) - Gap));
    }
    protected override Size ArrangeOverride(Size s) { for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Arrange(new Rect(i % cols * (each + Gap), i / cols * (Tall + Gap), each, Tall)); return s; }
  }

  // What lies behind everything: a quiet field of dots, with a little light coming in from above.
  public sealed class Backdrop : FrameworkElement {
    protected override void OnRender(DrawingContext d) {
      double w = ActualWidth, h = ActualHeight; if (w < 10) return; var r = Room.Now; var all = new Rect(0, 0, w, h); var c = Room.Accent;
      d.DrawRectangle(new LinearGradientBrush(r.Top, r.Low, 90), null, all);
      double reach = Math.Max(w, h) * .68; var at = new Point(w * .80, -reach * .16); var light = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = at, GradientOrigin = at, RadiusX = reach, RadiusY = reach };
      light.GradientStops.Add(new GradientStop(Ui.Fade(c, r.Dark ? .20 : .22), 0)); light.GradientStops.Add(new GradientStop(Ui.Fade(c, .065), .5)); light.GradientStops.Add(new GradientStop(Ui.Fade(c, 0), 1)); d.DrawRectangle(light, null, all);
      var dot = new DrawingBrush(new GeometryDrawing(Ui.Br(Ui.Fade(r.Ink, r.Dark ? .075 : .10)), null, new EllipseGeometry(new Point(12, 12), .95, .95))) { TileMode = TileMode.Tile, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 24, 24) }; d.DrawRectangle(dot, null, all);
    }
  }

  // The little pointer from the app's icon.
  public sealed class Mark : FrameworkElement {
    public Mark(double size) { Width = Height = size; }
    protected override void OnRender(DrawingContext d) { double u = ActualHeight / 19.6; d.PushTransform(new ScaleTransform(u, u)); d.DrawGeometry(Ui.Br(Room.Accent), null, Geometry.Parse("M 3 0 L 3 17 L 7.2 13.2 L 10 19.4 L 12.8 18.2 L 10.1 12.2 L 15.6 12 Z")); d.Pop(); }
  }

  // Our own window look: rounded, no title bar, moves by dragging.
  public class LanoraWindow : Window {
    protected readonly bool Quiet; // never takes the keyboard away from the app the person is using
    public LanoraWindow(bool resizable, bool quiet) {
      Quiet = quiet;
      WindowStyle = WindowStyle.None; ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.NoResize; UseLayoutRounding = true; SnapsToDevicePixels = true; FontFamily = Ui.Font; Title = "Lanora";
      TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
      WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0, 0, 0, 1), ResizeBorderThickness = new Thickness(resizable ? 6 : 0), UseAeroCaptionButtons = false });
      SourceInitialized += (s, e) => {
        var h = new WindowInteropHelper(this).Handle; int round = 2; Win.DwmSetWindowAttribute(h, 33, ref round, 4);
        if (quiet) { Win.SetWindowLong(h, -20, Win.GetWindowLong(h, -20) | 0x08000000 | 0x00000080); }
      };
    }
    public IntPtr Handle { get { return new WindowInteropHelper(this).Handle; } }
    // Keeps our own little helpers out of the picture on the phone.
    protected void HideFromPhone() { SourceInitialized += (s, e) => Seen(false); }
    // But whoever holds the mouse has to see what is in the way of it.
    public void Seen(bool byPhone) { Win.SetWindowDisplayAffinity(Handle, byPhone ? 0 : 0x11); }
    protected void Drag(MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed && !e.Handled) try { DragMove(); } catch (InvalidOperationException) { } }
  }
}

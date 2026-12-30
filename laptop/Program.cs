using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Sofa {
  public static class Program {
    public static bool Leaving; static Forms.NotifyIcon tray; static MainWindow main; static Hub hub; static bool told;
    // With SOFA_ONLY_HERE set, nothing outside this laptop can connect, and it stays out of the way of the Sofa its owner uses. For tests.
    public static readonly bool Alone = Environment.GetEnvironmentVariable("SOFA_ONLY_HERE") != null;
    public static readonly IPAddress Doors = Alone ? IPAddress.Loopback : IPAddress.Any;
    public static readonly int Port = Alone ? 47480 : Server.Port; static readonly string Mine = Alone ? @"Local\Sofa-alone-" : @"Local\Sofa-";
    static string Here { get { return AppDomain.CurrentDomain.BaseDirectory; } }

    [STAThread]
    static int Main(string[] args) {
      if (args.Length == 2 && args[0] == "--pictures") return Pictures.Make(args[1]);
      bool first; var once = new Mutex(true, Mine + "laptop", out first); var wake = new EventWaitHandle(false, EventResetMode.AutoReset, Mine + "show");
      var bye = new EventWaitHandle(false, EventResetMode.AutoReset, Mine + "quit");
      if (args.Contains("--quit")) { if (!first) bye.Set(); return 0; }
      if (!first) { wake.Set(); return 0; } // already running: just show it
      var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
      var folder = Environment.GetEnvironmentVariable("SOFA_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sofa");
      app.DispatcherUnhandledException += (s, e) => { try { File.AppendAllText(Path.Combine(folder, "problems.log"), DateTime.Now + "\r\n" + e.Exception + "\r\n\r\n"); } catch (IOException) { } e.Handled = true; if (main != null) main.Say("Something went wrong. Please try that again."); };
      try { hub = new Hub(folder, Doors, Port); hub.Start(); } catch (SocketException) { MessageBox.Show("Another program is using the door Sofa needs (port " + Port + ").", "Sofa"); return 1; }
      Room.Choose(hub.Store.Settings.S("look", "evening"), hub.Store.Settings.S("light", "ice"));
      main = new MainWindow(hub) { Record = Record, AddDevice = Add, ShowPhone = d => new PhoneWindow(hub, d).Show(), AutoStarts = AutoStarts, AutoStart = AutoStart };
      Icon(main);
      var pill = new PillWindow(hub); new WindowInteropHelper(pill).EnsureHandle();
      tray = new Forms.NotifyIcon { Icon = TrayIcon(), Text = "Sofa", Visible = true }; tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Show(); };
      tray.ContextMenu = new Forms.ContextMenu(new[] { new Forms.MenuItem("Open Sofa", (s, e) => Show()), new Forms.MenuItem("Record a command", (s, e) => Record()), new Forms.MenuItem("-"), new Forms.MenuItem("Quit", (s, e) => Quit()) });
      new Thread(() => { while (true) { int what = WaitHandle.WaitAny(new WaitHandle[] { wake, bye }); app.Dispatcher.BeginInvoke(new Action(what == 0 ? (Action)Show : Quit)); if (what == 1) return; } }) { IsBackground = true }.Start();
      app.SessionEnding += (s, e) => { Leaving = true; };
      if (!args.Contains("--quiet")) main.Show();
      app.Run();
      tray.Visible = false; hub.Dispose(); GC.KeepAlive(once);
      return 0;
    }
    static void Show() { main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate(); }
    static void Quit() { Leaving = true; Application.Current.Shutdown(); }
    public static void StillHere() { if (told || tray == null) return; told = true; tray.ShowBalloonTip(4000, "Sofa is still here", "Your phone can keep using your commands. To quit, right-click the pointer next to the clock.", Forms.ToolTipIcon.None); }

    static void Record() {
      if (hub.Recorder.On || hub.Runner.Busy) return;
      main.CloseSheet(); main.WindowState = WindowState.Minimized;
      var w = new RecorderWindow(hub.Recorder);
      w.Finished = steps => {
        Show();
        if (steps.Count == 0) { main.Say("Nothing was recorded"); return; }
        var last = steps.LastOrDefault(s => s.Name.Length > 0 || s.Type == "open"); var name = last == null ? "" : last.Type == "open" ? last.Say() : Util.Clip("Open " + System.Text.RegularExpressions.Regex.Replace(last.Name, @" \((un)?pinned\)$", ""), 40);
        var words = string.Join(" ", steps.Select(s => s.Name + " " + s.App)); var colours = Ui.Colors.Where(k => k != "ink").ToList();
        main.CommandSheet(new Command { Name = name, Steps = steps, Icon = Command.GuessIcon(name) == "spark" ? Command.GuessIcon(words) : Command.GuessIcon(name), Color = colours[hub.Store.Commands.Count % colours.Count], Link = hub.Recorder.Link }, true);
      };
      w.Show(); hub.Recorder.Start();
      Action look = () => w.Dispatcher.BeginInvoke(new Action(() => w.Seen(hub.Holding.Count > 0))); hub.HandsChanged += look; w.Closed += (s, e) => hub.HandsChanged -= look; look(); // a phone that holds the mouse can press “I’m done”
    }

    static void Add() {
      var address = Server.Addresses().FirstOrDefault() ?? "this laptop’s address"; var apk = Path.Combine(Here, "Sofa.apk"); Gift gift = null;
      if (File.Exists(apk)) try { gift = new Gift(apk); } catch (SocketException) { }
      var w = new AddWindow(hub, address, gift == null ? null : "http://" + address + ":" + Gift.Port + "/sofa.apk") { Owner = main };
      w.Closed += (s, e) => { if (gift != null) gift.Dispose(); };
      w.ShowDialog();
    }

    const string RunKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
    static bool AutoStarts() { return Microsoft.Win32.Registry.GetValue(RunKey, "Sofa", null) != null; }
    static void AutoStart(bool on) {
      if (on) Microsoft.Win32.Registry.SetValue(RunKey, "Sofa", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --quiet");
      else using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) if (k != null) k.DeleteValue("Sofa", false);
    }

    static void Icon(Window w) { var f = Path.Combine(Here, "look", "sofa.ico"); if (File.Exists(f)) w.Icon = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(f)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); }
    static System.Drawing.Icon TrayIcon() { var f = Path.Combine(Here, "look", "sofa.ico"); return File.Exists(f) ? new System.Drawing.Icon(f, Forms.SystemInformation.SmallIconSize) : System.Drawing.SystemIcons.Application; }
  }

  // Hands the Android app to phones at home, only while the "Add" window is open.
  public sealed class Gift : IDisposable {
    public static readonly int Port = Program.Port + 2; readonly TcpListener door; readonly byte[] apk; volatile bool stop;
    public Gift(string file) { apk = File.ReadAllBytes(file); door = new TcpListener(Program.Doors, Port); door.Start(8); new Thread(Serve) { IsBackground = true, Name = "Sofa gift" }.Start(); }
    void Serve() { while (!stop) { TcpClient c; try { c = door.AcceptTcpClient(); } catch (Exception) { return; } ThreadPool.QueueUserWorkItem(x => Give(c)); } }
    void Give(TcpClient c) {
      using (c) try {
        if (!Server.Home(((IPEndPoint)c.Client.RemoteEndPoint).Address)) return;
        c.ReceiveTimeout = 5000; c.SendTimeout = 60000; var s = c.GetStream(); var head = new byte[2048]; int n = s.Read(head, 0, head.Length); var ask = Encoding.ASCII.GetString(head, 0, n).Split(' ');
        bool right = ask.Length > 1 && ask[1] == "/sofa.apk" && (ask[0] == "GET" || ask[0] == "HEAD");
        var reply = Encoding.ASCII.GetBytes(right ? "HTTP/1.1 200 OK\r\nContent-Type: application/vnd.android.package-archive\r\nCache-Control: no-store\r\nContent-Disposition: attachment; filename=\"Sofa.apk\"\r\nContent-Length: " + apk.Length + "\r\nConnection: close\r\n\r\n" : "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        s.Write(reply, 0, reply.Length); if (right && ask[0] == "GET") s.Write(apk, 0, apk.Length); s.Flush();
      } catch (Exception) { }
    }
    public void Dispose() { stop = true; door.Stop(); }
  }

  // Draws Sofa's own windows into files, with made-up commands, to check how everything looks.
  static class Pictures {
    public static int Make(string folder) {
      Directory.CreateDirectory(folder); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var data = Path.Combine(folder, "data-" + Util.NewId(3));
      string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe"); Exception bad = null;
      var steps = new List<Step> { new Step { Type = "open", App = "File Explorer", Exe = explorer }, new Step { Type = "click", App = "File Explorer", Exe = explorer, Name = "Downloads (pinned)" }, new Step { Type = "double", App = "File Explorer", Exe = explorer, Name = "Holiday photos" }, new Step { Type = "text", App = "Notepad", Exe = notepad, Text = "Shopping list" }, new Step { Type = "click", App = "Mail", Name = "Send", Confirm = true } };
      using (var hub = new Hub(data, IPAddress.Loopback, 0)) {
        hub.Name = "Living room laptop"; hub.Start();
        app.Dispatcher.UnhandledException += (s, e) => { bad = e.Exception; e.Handled = true; app.Shutdown(); };
        var main = new MainWindow(hub) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false };
        var jobs = new Queue<Action>(); Action<Window, string> save = (w, name) => { var v = (FrameworkElement)VisualTreeHelper.GetChild(w, 0); w.UpdateLayout(); var r = (RenderTargetBitmap)Ui.Shot(v, v.ActualWidth, v.ActualHeight, 1.25); var back = new DrawingVisual(); using (var d = back.RenderOpen()) { d.DrawRectangle(w.Background, null, new Rect(0, 0, v.ActualWidth, v.ActualHeight)); d.DrawImage(r, new Rect(0, 0, v.ActualWidth, v.ActualHeight)); } var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create((RenderTargetBitmap)Ui.Shot(back, v.ActualWidth, v.ActualHeight, 1.25))); using (var f = File.Create(Path.Combine(folder, name + ".png"))) enc.Save(f); };
        Action<Window> away = w => { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = w.Top = -4000; w.ShowInTaskbar = false; w.ShowActivated = false; };
        jobs.Enqueue(() => main.Show()); jobs.Enqueue(() => save(main, "1-empty"));
        jobs.Enqueue(() => { string[][] c = { new[] { "Open Downloads", "mustard", "download" }, new[] { "Watch Hotstar", "tomato", "film" }, new[] { "Evening music", "plum", "music" }, new[] { "Family photos", "sky", "image" }, new[] { "बिल दिखाओ", "blush", "note" }, new[] { "Print the last file", "moss", "print" }, new[] { "Morning news", "teal", "news" } }; foreach (var x in c) hub.Keep(x[0], x[1], x[2], steps, ""); hub.Store.Devices.Add(new Device { Id = "demo-phone", Name = "My phone" }); hub.Store.Devices.Add(new Device { Id = "demo-tv", Name = "Living room TV", Kind = "tv" }); hub.Save(); });
        jobs.Enqueue(() => { }); jobs.Enqueue(() => save(main, "2-home"));
        jobs.Enqueue(() => main.CommandSheet(hub.Store.Commands[0], true)); jobs.Enqueue(() => save(main, "3-name"));
        jobs.Enqueue(() => main.Settings()); jobs.Enqueue(() => save(main, "4-settings"));
        jobs.Enqueue(() => { main.CloseSheet(); Room.Choose("day"); main.Build(); }); jobs.Enqueue(() => { }); jobs.Enqueue(() => save(main, "5-day")); jobs.Enqueue(() => main.CommandSheet(hub.Store.Commands[1], false)); jobs.Enqueue(() => save(main, "6-day-command"));
        RecorderWindow rec = null; jobs.Enqueue(() => { Room.Choose("evening"); rec = new RecorderWindow(hub.Recorder); rec.Loaded += (s, e) => rec.Left = -4000; away(rec); rec.Show(); rec.Fill(steps.Take(4).ToList()); }); jobs.Enqueue(() => save(rec, "7-recorder"));
        AddWindow add = null; jobs.Enqueue(() => { add = new AddWindow(hub, "192.168.0.6", "http://192.168.0.6:47472/sofa.apk"); away(add); add.Show(); }); jobs.Enqueue(() => save(add, "8-add")); jobs.Enqueue(() => add.Number(new Pairing { Name = "My phone", Number = "196 022" })); jobs.Enqueue(() => save(add, "9-number"));
        PhoneWindow phone = null; jobs.Enqueue(() => { phone = new PhoneWindow(hub, new Device { Id = "x", Name = "My phone" }); away(phone); phone.Show(); }); jobs.Enqueue(() => save(phone, "10-phone"));
        PillWindow pill = null; jobs.Enqueue(() => { pill = new PillWindow(hub); pill.LayoutUpdated += (s, e) => pill.Left = -4000; pill.Show(); pill.Preview("My phone is controlling this laptop", true, false); }); jobs.Enqueue(() => save(pill, "11-bar")); jobs.Enqueue(() => pill.Preview("My phone is controlling this laptop", true, true)); jobs.Enqueue(() => save(pill, "12-bar-small"));
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) }; t.Tick += (s, e) => { if (jobs.Count == 0) { t.Stop(); app.Shutdown(); return; } jobs.Dequeue()(); }; t.Start();
        app.Run();
      }
      try { Directory.Delete(data, true); } catch (IOException) { }
      if (bad != null) { File.WriteAllText(Path.Combine(folder, "error.txt"), bad.ToString()); return 1; }
      return 0;
    }
  }
}

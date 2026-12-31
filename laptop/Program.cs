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

namespace Lanora {
  public static class Program {
    public static bool Leaving; static Forms.NotifyIcon tray; static MainWindow main; static Hub hub; static Awake awake; static bool told, listening;
    // With LANORA_ONLY_HERE set, nothing outside this laptop can connect, and it stays out of the way of the Lanora its owner uses. For tests.
    public static readonly bool Alone = Environment.GetEnvironmentVariable("LANORA_ONLY_HERE") != null;
    public static readonly IPAddress Doors = Alone ? IPAddress.Loopback : IPAddress.Any;
    public static readonly int Port = Alone ? 47480 : Server.Port; static readonly string Mine = Alone ? @"Local\Lanora-alone-" : @"Local\Lanora-";
    static string Here { get { return AppDomain.CurrentDomain.BaseDirectory; } }

    [STAThread]
    static int Main(string[] args) {
      if (args.Length == 2 && args[0] == "--pictures") return Pictures.Make(args[1]);
      if (args.Contains("--let-phones-in")) return Door.Open(); // these two run as administrator, for a moment
      if (args.Contains("--keep-phones-out")) return Door.Close();
      if (args.Contains("--forget")) { Startup.On = false; if (Door.Known()) Door.Ask("--keep-phones-out"); return 0; } // while it is being removed from the laptop
      bool first; var once = new Mutex(true, Mine + "laptop", out first); var wake = new EventWaitHandle(false, EventResetMode.AutoReset, Mine + "show");
      var bye = new EventWaitHandle(false, EventResetMode.AutoReset, Mine + "quit");
      if (args.Contains("--quit")) { if (!first) { bye.Set(); Gone(once); } return 0; }
      if (!first) { wake.Set(); return 0; } // already running: just show it
      Mutex sofa; if (!Alone && Mutex.TryOpenExisting(@"Local\Sofa-laptop", out sofa)) { using (var end = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Sofa-quit")) end.Set(); Gone(sofa); } // the same app under its old name: take over from it
      var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
      var folder = Environment.GetEnvironmentVariable("LANORA_DATA") ?? Home();
      app.DispatcherUnhandledException += (s, e) => { try { File.AppendAllText(Path.Combine(folder, "problems.log"), DateTime.Now + "\r\n" + e.Exception + "\r\n\r\n"); } catch (IOException) { } e.Handled = true; if (main != null) main.Say("Something went wrong. Please try that again."); };
      bool quiet = args.Contains("--quiet"); hub = new Hub(folder, Doors, Port); var way = Alone ? Way.Open : Door.Look();
      // While nobody has let phones in yet, do not listen: Windows would ask its own question at once, without a word about what it is for. Lanora asks first, in plain words.
      bool ask = !quiet && !Alone && (way == Way.Closed || !hub.Store.Settings.B("ready")); if (!(ask && way == Way.Closed) && !Listen()) return 1;
      Startup.Tidy(); awake = new Awake(hub);
      Room.Choose(hub.Store.Settings.S("look", "evening"), hub.Store.Settings.S("light", "ice"));
      main = new MainWindow(hub, awake) { Record = Record, AddDevice = Add, ShowPhone = d => new PhoneWindow(hub, d).Show(), LetIn = LetIn, Way = way };
      Icon(main);
      var pill = new PillWindow(hub); new WindowInteropHelper(pill).EnsureHandle();
      tray = new Forms.NotifyIcon { Icon = TrayIcon(), Text = "Lanora", Visible = true }; tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Show(); };
      tray.ContextMenu = new Forms.ContextMenu(new[] { new Forms.MenuItem("Open Lanora", (s, e) => Show()), new Forms.MenuItem("Record a command", (s, e) => Record()), new Forms.MenuItem("-"), new Forms.MenuItem("Quit", (s, e) => Quit()) });
      new Thread(() => { while (true) { int what = WaitHandle.WaitAny(new WaitHandle[] { wake, bye }); app.Dispatcher.BeginInvoke(new Action(what == 0 ? (Action)Show : Quit)); if (what == 1) return; } }) { IsBackground = true }.Start();
      app.SessionEnding += (s, e) => { Leaving = true; };
      main.Activated += (s, e) => LookAtDoor(); System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (s, e) => LookAtDoor(); // another Wi-Fi may be another kind of Wi-Fi
      if (!quiet) { main.Show(); if (ask) main.GetReady(way == Way.Closed, ok => { hub.Store.Settings["ready"] = true; hub.Save(); if (!listening && !Listen()) { Quit(); return; } if (ok && hub.Store.Devices.Count == 0) Add(); }); }
      app.Run();
      tray.Visible = false; awake.Dispose(); hub.Dispose(); GC.KeepAlive(once);
      return 0;
    }
    static string Home() { var all = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); var old = Path.Combine(all, "Sofa"); return File.Exists(Path.Combine(old, "sofa.json")) ? old : Path.Combine(all, "Lanora"); } // whoever used it as Sofa keeps everything
    static void Gone(Mutex other) { try { if (other.WaitOne(8000)) other.ReleaseMutex(); } catch (AbandonedMutexException) { try { other.ReleaseMutex(); } catch (ApplicationException) { } } } // waits until it has really ended
    static bool Listen() { try { hub.Start(); return listening = true; } catch (SocketException) { MessageBox.Show("Another program is using the door Lanora needs (port " + Port + ").", "Lanora"); return false; } }
    // Looks again whether phones can come in, without holding anything up.
    static int looking; static void LookAtDoor() { if (Alone || Interlocked.Exchange(ref looking, 1) == 1) return; ThreadPool.QueueUserWorkItem(x => { var way = Door.Look(); looking = 0; main.Dispatcher.BeginInvoke(new Action(() => main.Way = way)); }); }
    // Windows asks for permission. Calls back on the window's own thread.
    static void LetIn(Action<bool> done) { ThreadPool.QueueUserWorkItem(x => { Door.Ask(); var way = Door.Look(); main.Dispatcher.BeginInvoke(new Action(() => { main.Way = way; done(way == Way.Open); })); }); }
    static void Show() { main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate(); }
    static void Quit() { Leaving = true; Application.Current.Shutdown(); }
    public static void StillHere() { if (told || tray == null) return; told = true; tray.ShowBalloonTip(4000, "Lanora is still here", "Your phone can keep using your commands. To quit, right-click the pointer next to the clock.", Forms.ToolTipIcon.None); }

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
      if (!listening && !Listen()) return;
      var address = Server.Addresses().FirstOrDefault() ?? "this laptop’s address"; var apk = Path.Combine(Here, "Lanora.apk"); Gift gift = null;
      if (File.Exists(apk)) try { gift = new Gift(apk, hub, address); } catch (SocketException) { }
      var w = new AddWindow(hub, address, gift == null ? null : "http://" + address + ":" + Gift.Port, () => main.Way, LetIn) { Owner = main };
      w.Closed += (s, e) => { if (gift != null) gift.Dispose(); };
      w.ShowDialog();
    }

    static void Icon(Window w) { var f = Path.Combine(Here, "look", "lanora.ico"); if (File.Exists(f)) w.Icon = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(f)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); }
    static System.Drawing.Icon TrayIcon() { var f = Path.Combine(Here, "look", "lanora.ico"); return File.Exists(f) ? new System.Drawing.Icon(f, Forms.SystemInformation.SmallIconSize) : System.Drawing.SystemIcons.Application; }
  }

  // The page behind the code on the "Add" window. It opens the app on phones that have it, and hands it to phones that do not. Only while that window is open.
  public sealed class Gift : IDisposable {
    public static readonly int Port = Program.Port + 2; readonly TcpListener door; readonly byte[] apk; readonly Hub hub; readonly string address; volatile bool stop;
    public Gift(string file, Hub hub, string address) { this.hub = hub; this.address = address; apk = File.ReadAllBytes(file); door = new TcpListener(Program.Doors, Port); door.Start(8); new Thread(Serve) { IsBackground = true, Name = "Lanora gift" }.Start(); }
    void Serve() { while (!stop) { TcpClient c; try { c = door.AcceptTcpClient(); } catch (Exception) { return; } ThreadPool.QueueUserWorkItem(x => Give(c)); } }
    void Give(TcpClient c) {
      using (c) try {
        if (!Server.Home(((IPEndPoint)c.Client.RemoteEndPoint).Address)) return;
        c.ReceiveTimeout = 5000; c.SendTimeout = 60000; var s = c.GetStream(); var head = new byte[4096]; int n = s.Read(head, 0, head.Length); var text = Encoding.ASCII.GetString(head, 0, n); var ask = text.Split(' ');
        bool good = ask.Length > 1 && (ask[0] == "GET" || ask[0] == "HEAD"), page = good && (ask[1] == "/" || ask[1].StartsWith("/?")), app = good && (ask[1] == "/lanora.apk" || ask[1] == "/tv" || ask[1] == "/sofa.apk");
        var body = page ? Encoding.UTF8.GetBytes(Page(text)) : app ? apk : new byte[0];
        var reply = Encoding.ASCII.GetBytes((page || app ? "HTTP/1.1 200 OK" : "HTTP/1.1 404 Not Found") + "\r\n" + (app ? "Content-Type: application/vnd.android.package-archive\r\nContent-Disposition: attachment; filename=\"Lanora.apk\"\r\n" : page ? "Content-Type: text/html; charset=utf-8\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'\r\n" : "") + "X-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
        s.Write(reply, 0, reply.Length); if (ask[0] == "GET") s.Write(body, 0, body.Length); s.Flush();
      } catch (Exception) { }
    }
    // "Continue" opens the app and tells it which laptop this is. A phone without the app goes to the download instead.
    string Page(string request) {
      var asked = System.Text.RegularExpressions.Regex.Match(request, @"\r\nHost: *(\d{1,3}(?:\.\d{1,3}){3})(?::\d+)?\r\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase); var host = asked.Success ? asked.Groups[1].Value : address; // the way that phone came in is the way that works for it
      string file; using (var r = new StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("phone.html"), Encoding.UTF8)) file = r.ReadToEnd();
      var open = "intent://add?h=" + host + "&p=" + hub.Server.ActualPort + "&i=" + Uri.EscapeDataString(hub.Store.Id) + "#Intent;scheme=lanora;package=app.lanora;S.browser_fallback_url=" + Uri.EscapeDataString("http://" + host + ":" + Port + "/lanora.apk") + ";end";
      return file.Replace("{OPEN}", WebUtility.HtmlEncode(open)).Replace("{SIZE}", (apk.Length / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Replace("{NAME}", WebUtility.HtmlEncode(hub.Name));
    }
    public void Dispose() { stop = true; door.Stop(); }
  }

  // Draws Lanora's own windows into files, with made-up commands, to check how everything looks.
  static class Pictures {
    public static int Make(string folder) {
      Directory.CreateDirectory(folder); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var data = Path.Combine(folder, "data-" + Util.NewId(3));
      string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe"); Exception bad = null;
      var steps = new List<Step> { new Step { Type = "open", App = "File Explorer", Exe = explorer }, new Step { Type = "click", App = "File Explorer", Exe = explorer, Name = "Downloads (pinned)" }, new Step { Type = "double", App = "File Explorer", Exe = explorer, Name = "Holiday photos" }, new Step { Type = "text", App = "Notepad", Exe = notepad, Text = "Shopping list" }, new Step { Type = "click", App = "Mail", Name = "Send", Confirm = true } };
      using (var hub = new Hub(data, IPAddress.Loopback, 0)) {
        hub.Name = "Living room laptop"; hub.Start(); var awake = new Awake(hub);
        app.Dispatcher.UnhandledException += (s, e) => { bad = e.Exception; e.Handled = true; app.Shutdown(); };
        var main = new MainWindow(hub, awake) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false };
        var jobs = new Queue<Action>(); Action<Window, string> save = (w, name) => { var v = (FrameworkElement)VisualTreeHelper.GetChild(w, 0); w.UpdateLayout(); var r = (RenderTargetBitmap)Ui.Shot(v, v.ActualWidth, v.ActualHeight, 1.25); var back = new DrawingVisual(); using (var d = back.RenderOpen()) { d.DrawRectangle(w.Background, null, new Rect(0, 0, v.ActualWidth, v.ActualHeight)); d.DrawImage(r, new Rect(0, 0, v.ActualWidth, v.ActualHeight)); } var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create((RenderTargetBitmap)Ui.Shot(back, v.ActualWidth, v.ActualHeight, 1.25))); using (var f = File.Create(Path.Combine(folder, name + ".png"))) enc.Save(f); };
        Action<Window> away = w => { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = w.Top = -4000; w.ShowInTaskbar = false; w.ShowActivated = false; };
        jobs.Enqueue(() => main.Show()); jobs.Enqueue(() => save(main, "1-empty"));
        jobs.Enqueue(() => { string[][] c = { new[] { "Open Downloads", "mustard", "download" }, new[] { "Watch a film", "tomato", "film" }, new[] { "Evening music", "plum", "music" }, new[] { "Family photos", "sky", "image" }, new[] { "बिल दिखाओ", "blush", "note" }, new[] { "Print the last file", "moss", "print" }, new[] { "Morning news", "teal", "news" } }; foreach (var x in c) hub.Keep(x[0], x[1], x[2], steps, ""); hub.Store.Devices.Add(new Device { Id = "demo-phone", Name = "My phone" }); hub.Store.Devices.Add(new Device { Id = "demo-tv", Name = "Living room TV", Kind = "tv" }); hub.Save(); });
        jobs.Enqueue(() => { }); jobs.Enqueue(() => save(main, "2-home"));
        jobs.Enqueue(() => main.CommandSheet(hub.Store.Commands[0], true)); jobs.Enqueue(() => save(main, "3-name"));
        jobs.Enqueue(() => { main.CloseSheet(); main.Way = Way.Closed; }); jobs.Enqueue(() => save(main, "13-kept-out")); jobs.Enqueue(() => main.GetReady(true, ok => { })); jobs.Enqueue(() => save(main, "14-ready")); jobs.Enqueue(() => { main.Way = Way.Open; hub.Store.Settings["awake"] = "plugged"; main.AwakeSheet(); }); jobs.Enqueue(() => save(main, "15-awake")); jobs.Enqueue(() => { Startup.Pretend = true; main.CloseSheet(); main.Build(); }); jobs.Enqueue(() => { }); jobs.Enqueue(() => save(main, "17-all-on"));
        jobs.Enqueue(() => main.Settings()); jobs.Enqueue(() => save(main, "4-settings"));
        jobs.Enqueue(() => { main.CloseSheet(); Room.Choose("day"); main.Build(); }); jobs.Enqueue(() => { }); jobs.Enqueue(() => save(main, "5-day")); jobs.Enqueue(() => main.CommandSheet(hub.Store.Commands[1], false)); jobs.Enqueue(() => save(main, "6-day-command"));
        RecorderWindow rec = null; jobs.Enqueue(() => { Room.Choose("evening"); rec = new RecorderWindow(hub.Recorder); rec.Loaded += (s, e) => rec.Left = -4000; away(rec); rec.Show(); rec.Fill(steps.Take(4).ToList()); }); jobs.Enqueue(() => save(rec, "7-recorder"));
        AddWindow add = null; jobs.Enqueue(() => { add = new AddWindow(hub, "192.168.0.6", "http://192.168.0.6:47472", () => Way.Open, done => { }); away(add); add.Show(); }); jobs.Enqueue(() => save(add, "8-add")); jobs.Enqueue(() => add.Number(new Pairing { Name = "My phone", Number = "196 022" })); jobs.Enqueue(() => save(add, "9-number")); AddWindow shut = null; jobs.Enqueue(() => { add.Close(); shut = new AddWindow(hub, "192.168.0.6", "http://192.168.0.6:47472", () => Way.Closed, done => { }); away(shut); shut.Show(); }); jobs.Enqueue(() => save(shut, "16-add-kept-out"));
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

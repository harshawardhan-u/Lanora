// A pretend laptop for trying the phone app: a made-up desktop goes through the real pipeline, on this computer only.
// It reads simple orders from a file, and writes down everything the phone does. Nothing touches the real mouse.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Lanora {
  static class StageTest {
    static readonly object gate = new object(); static string logFile;
    static void Log(string s) { lock (gate) File.AppendAllText(logFile, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\n"); }
    static float scroll = 0; static int mx = 900, my = 500; static string typed = "";

    static byte[] still; // a picture of 1920 by 1080 in place of the drawn desktop, for example for the website
    static byte[] Draw(int tick) {
      var file = Environment.GetEnvironmentVariable("LANORA_PICTURE");
      if (file != null) { if (still == null) using (var p = new Bitmap(file)) { var d = p.LockBits(new Rectangle(0, 0, 1920, 1080), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); still = new byte[1920 * 1080 * 4]; Marshal.Copy(d.Scan0, still, 0, still.Length); p.UnlockBits(d); } return still; }
      using (var b = new Bitmap(1920, 1080, PixelFormat.Format32bppRgb)) using (var g = Graphics.FromImage(b)) {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var back = new LinearGradientBrush(new Rectangle(0, 0, 1920, 1080), Color.FromArgb(74, 111, 165), Color.FromArgb(222, 160, 130), 60f)) g.FillRectangle(back, 0, 0, 1920, 1080);
        var f = new Font("Segoe UI", 13); var bold = new Font("Segoe UI Semibold", 15); var small = new Font("Segoe UI", 11); var ink = new SolidBrush(Color.FromArgb(35, 38, 45)); var gray = new SolidBrush(Color.FromArgb(110, 115, 125));
        g.FillRectangle(new SolidBrush(Color.FromArgb(235, 240, 243, 248)), 0, 1028, 1920, 52); for (int i = 0; i < 7; i++) g.FillRectangle(new SolidBrush(Color.FromArgb(90 + i * 20, 130, 200 - i * 18)), 760 + i * 58, 1038, 32, 32);
        g.DrawString("12:4" + tick / 60 % 10 + ":" + (tick % 60).ToString("00"), small, ink, 1810, 1042);
        // A file window
        g.FillRectangle(Brushes.White, 300, 120, 1000, 720); g.FillRectangle(new SolidBrush(Color.FromArgb(238, 242, 248)), 300, 120, 1000, 92); g.DrawString("Downloads", bold, ink, 324, 134); g.DrawString("Home  >  Downloads      " + typed, f, gray, 324, 172);
        string[] side = { "Home", "Desktop", "Downloads", "Documents", "Pictures", "Music" }; for (int i = 0; i < side.Length; i++) { if (i == 2) g.FillRectangle(new SolidBrush(Color.FromArgb(214, 230, 250)), 306, 232 + i * 44, 188, 38); g.DrawString(side[i], f, ink, 330, 238 + i * 44); }
        g.SetClip(new Rectangle(500, 214, 800, 626));
        for (int i = 0; i < 60; i++) { float y = 226 + i * 46 + scroll; g.FillRectangle(new SolidBrush(Color.FromArgb(245, 190, 80)), 520, y + 6, 24, 20); g.DrawString("Holiday " + (2026 - i / 6) + " part " + (i % 6 + 1) + ".zip", f, ink, 560, y); g.DrawString((i * 37 % 900 + 12) + " MB", f, gray, 1140, y); }
        g.ResetClip();
        var d = b.LockBits(new Rectangle(0, 0, 1920, 1080), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var px = new byte[1920 * 1080 * 4]; Marshal.Copy(d.Scan0, px, 0, px.Length); b.UnlockBits(d); return px;
      }
    }

    // A pretend TV that is added and connected, and writes down what it is told.
    static void Tv(Hub hub) {
      var token = Util.Hex(Util.Random(32)); var d = new Device { Id = "pretend-tv", Name = "Bedroom TV", Kind = "tv", TokenHash = Util.Hex(Util.Sha(System.Text.Encoding.ASCII.GetBytes(token))), Added = Util.Now() };
      lock (hub.Store) { hub.Store.Devices.RemoveAll(x => x.Id == d.Id); hub.Store.Devices.Add(d); } hub.Save();
      new Thread(() => { try {
        var tcp = new System.Net.Sockets.TcpClient(); tcp.Connect(IPAddress.Loopback, hub.Server.ActualPort); var ssl = new System.Net.Security.SslStream(tcp.GetStream(), false, (s, c, h, e) => true); ssl.AuthenticateAsClient("Lanora", null, System.Security.Authentication.SslProtocols.Tls12, false);
        var hello = System.Text.Encoding.UTF8.GetBytes(new J("hello").With("id", d.Id).With("token", token).ToString()); ssl.Write(new[] { (byte)0, (byte)0, (byte)(hello.Length >> 8), (byte)hello.Length, (byte)1 }.Concat(hello).ToArray());
        Func<int, byte[]> read = n => { var b = new byte[n]; for (int at = 0; at < n;) { int k = ssl.Read(b, at, n - at); if (k <= 0) throw new IOException(); at += k; } return b; };
        while (true) { var h = read(5); var m = J.Parse(System.Text.Encoding.UTF8.GetString(read(h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3]))); if (m.S("t") == "show" || m.S("t") == "open") Log("tv told " + m); }
      } catch (Exception e) { Log("tv gone " + e.Message); } }) { IsBackground = true }.Start();
    }

    static int Main(string[] a) {
      var folder = a[0]; Directory.CreateDirectory(folder); logFile = Path.Combine(folder, "log.txt"); File.WriteAllText(logFile, ""); var orders = Path.Combine(folder, "orders.txt"); File.WriteAllText(orders, ""); int seconds = a.Length > 1 ? int.Parse(a[1]) : 600; bool real = a.Contains("--real");
      Share.Stage = new Stage { Front = new RECT { Left = 300, Top = 120, Right = 1300, Bottom = 840 }, Cursor = new POINT { X = mx, Y = my } };
      if (real) Share.Stage = null;
      if (!real) Input.Divert = list => { foreach (var i in list) if (i.Type == 0) { var m = i.Data.Mouse; if ((m.Flags & 1) != 0) { int l = Win.GetSystemMetrics(76), t = Win.GetSystemMetrics(77), w = Win.GetSystemMetrics(78), h = Win.GetSystemMetrics(79); mx = (int)Math.Round(l + m.X / 65535.0 * (w - 1)); my = (int)Math.Round(t + m.Y / 65535.0 * (h - 1)); if (Share.Stage != null) Share.Stage.Cursor = new POINT { X = mx, Y = my }; } else if ((m.Flags & 0x800) != 0) { scroll = Math.Max(-1800, Math.Min(0, scroll + m.Data)); Log("wheel " + m.Data + " at " + mx + "," + my); } else Log("mouse " + m.Flags + " at " + mx + "," + my); } else { var k = i.Data.Keyboard; if ((k.Flags & 2) == 0) { if ((k.Flags & 4) != 0) { typed += (char)k.Scan; Log("char " + (char)k.Scan); } else Log("key " + Input.NameOf(k.Key)); } } };
      var hub = new Hub(Path.Combine(folder, "data"), IPAddress.Loopback, int.Parse(Environment.GetEnvironmentVariable("LANORA_PORT") ?? Server.Port.ToString())); hub.Name = Environment.GetEnvironmentVariable("LANORA_NAME") ?? "Living room laptop";
      Func<string, string, Step> key = (k, n) => new Step { Type = "key", Keys = k };
      if (hub.Store.Commands.Count == 0) {
        Action<string, string, string, string, Step[]> add = (n, c, i, l, s) => hub.Keep(n, c, i, s.ToList(), l);
        add("Open Downloads", "mustard", "download", "", new[] { key("F5", ""), key("Home", ""), new Step { Type = "text", Text = "holiday" }, key("Enter", ""), key("Down", ""), key("Down", "") });
        add("Watch Hotstar", "tomato", "film", "https://www.hotstar.com/in/home", new[] { key("F11", "") });
        add("Evening music", "plum", "music", "", new[] { key("Play", ""), new Step { Type = "click", App = "Music", Exe = "no-such.exe", WindowClass = "x", Name = "Evening mix" } });
        add("Family photos", "sky", "image", "", new[] { key("Home", "") }); add("बिल दिखाओ", "blush", "note", "", new[] { new Step { Type = "text", Secret = true, App = "Electricity site" } }); add("Print the last file", "moss", "print", "", new[] { key("Ctrl+P", "") }); add("Morning news", "teal", "news", "", new[] { key("Home", "") });
      }
      hub.Runner.FindTime = 900; hub.Runner.Changed += r => Log("run " + r.State + " " + r.Step + "/" + r.Total + " " + r.Doing + " " + r.Why);
      hub.PairChanged += p => { if (p == null) { Log("pairing over"); return; } Log("number " + p.Number + " yes there: " + p.ThereYes); if (!p.HereYes) { p.HereYes = true; } if (p.ThereYes) ThreadPool.QueueUserWorkItem(x => hub.SayMatch()); };
      hub.Added += d => Log("added " + d.Name + " " + d.Kind); hub.Share.Changed += () => Log("viewers " + hub.Share.Viewers.Count);
      IntPtr dec = IntPtr.Zero; int pics = 0; byte[] lastPic = null; int pw = 0, ph = 0, ps = 0; var picGate = new object();
      PictureCallback paint = (u, px, w, h, s) => { lock (picGate) { pics++; pw = w; ph = h; ps = s; if (lastPic == null || lastPic.Length != s * h) lastPic = new byte[s * h]; Marshal.Copy(px, lastPic, 0, lastPic.Length); } };
      hub.Picture += (d, v, k, t) => { if (dec == IntPtr.Zero) dec = Engine.LanoraDecoderStart(paint, IntPtr.Zero); Engine.LanoraDecoderPush(dec, v, v.Length, t); };
      hub.FromPhone += (d, m) => Log("phone says " + m.S("t") + " " + m.S("say") + (m.ContainsKey("on") ? " " + m["on"] : ""));
      hub.Start(); Log("ready");
      int done = 0; var end = Util.Now() + seconds * 1000L; int tick = 0; long nextDraw = 0; bool quiet = false, on = false; // quiet: nothing on the desktop moves, so it is only filmed once
      while (Util.Now() < end) {
        bool now = hub.Share.On; if (now != on) { on = now; Log(on ? "somebody watches" : "nobody watches"); if (on && quiet) hub.Share.Feed(Draw(0)); }
        if (!real && !quiet && hub.Share.On && Util.Now() >= nextDraw) { nextDraw = Util.Now() + 100; hub.Share.Feed(Draw(tick++ / 10)); }
        string[] lines; try { lines = File.ReadAllLines(orders); } catch (IOException) { Thread.Sleep(5); continue; }
        for (; done < lines.Length; done++) {
          var o = lines[done].Split(' '); Log("order " + lines[done]);
          if (o[0] == "quit") { hub.Dispose(); Log("bye"); return 0; }
          if (o[0] == "add") hub.OpenPairing();
          if (o[0] == "tv") Tv(hub);
          if (o[0] == "stop") hub.StopAll();
          if (o[0] == "yes") hub.SayMatch();
          if (o[0] == "quiet") quiet = true;
          var phone = hub.Store.Devices.FirstOrDefault(x => hub.Online(x.Id)) ?? hub.Store.Devices.FirstOrDefault();
          if (o[0] == "play") Log("play " + hub.Play(hub.Store.Commands[int.Parse(o[1])].Id, phone.Id, null)); // as if another phone sent it to this TV
          if (o[0] == "send" && phone != null) Log("sent " + hub.Send(phone.Id, J.Parse(lines[done].Substring(5))));
          if (o[0] == "picture") lock (picGate) { Log("pictures " + pics + " " + pw + "x" + ph); if (lastPic != null) using (var b = new Bitmap(pw, ph, PixelFormat.Format32bppRgb)) { var bd = b.LockBits(new Rectangle(0, 0, pw, ph), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb); for (int y = 0; y < ph; y++) Marshal.Copy(lastPic, y * ps, bd.Scan0 + y * bd.Stride, pw * 4); b.UnlockBits(bd); b.Save(Path.Combine(folder, o[1])); } }
        }
        Thread.Sleep(15);
      }
      hub.Dispose(); return 0;
    }
  }
}

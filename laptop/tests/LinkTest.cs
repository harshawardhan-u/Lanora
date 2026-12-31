// A pretend phone talks to a real laptop core on this computer only (127.0.0.1): pairing, watching, control, and unwelcome visitors.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace Lanora {
  sealed class Fake : IDisposable {
    readonly TcpClient tcp = new TcpClient(); readonly SslStream ssl; public byte[] Fp;
    public readonly BlockingCollection<J> Inbox = new BlockingCollection<J>(); public readonly List<byte[]> Video = new List<byte[]>(); public int Keys, SoundBytes, LastKey; public volatile bool Closed; public int ReadDelay, Hold; readonly Queue<long> held = new Queue<long>(); public readonly List<long> Late = new List<long>();
    public Fake(int port) {
      tcp.Connect(IPAddress.Loopback, port); tcp.NoDelay = true;
      ssl = new SslStream(tcp.GetStream(), false, (o, cert, chain, e) => { Fp = Identity.Fingerprint(cert); return true; });
      ssl.AuthenticateAsClient("Lanora", null, SslProtocols.Tls12, false);
      new Thread(() => { try { var h = new byte[5]; while (Fill(h)) { var d = new byte[h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3]]; if (!Fill(d)) break; if (h[4] == 1) Inbox.Add(J.Parse(Encoding.UTF8.GetString(d))); else if (h[4] == 2) { long t = 0; for (int i = 0; i < 8; i++) t = t << 8 | d[1 + i]; lock (Video) { Video.Add(d.Skip(9).ToArray()); if (d[0] != 0) { Keys++; LastKey = Video.Count; } Late.Add(System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000000) - t); } if (ReadDelay > 0) Thread.Sleep(ReadDelay); held.Enqueue(t); while (held.Count > Hold) Send(new J("seen").With("p", held.Dequeue())); } else SoundBytes += d.Length; } } catch (Exception) { } Closed = true; }) { IsBackground = true }.Start();
    }
    bool Fill(byte[] b) { int at = 0; while (at < b.Length) { int n = ssl.Read(b, at, b.Length - at); if (n <= 0) return false; at += n; } return true; }
    public void Raw(byte[] b) { try { ssl.Write(b, 0, b.Length); } catch (Exception) { } }
    public void Send(J j) { var d = Encoding.UTF8.GetBytes(j.ToString()); Raw(new[] { (byte)(d.Length >> 24), (byte)(d.Length >> 16), (byte)(d.Length >> 8), (byte)d.Length, (byte)1 }.Concat(d).ToArray()); }
    public J Wait(string type, int ms = 4000, Func<J, bool> ok = null) { var end = Util.Now() + ms; J j; while (Inbox.TryTake(out j, (int)Math.Max(1, end - Util.Now()))) if (j.S("t") == type && (ok == null || ok(j))) return j; return new J(); }
    public bool Gone(int ms = 3000) { for (int i = 0; i < ms / 20 && !Closed; i++) Thread.Sleep(20); return Closed; }
    public void Dispose() { tcp.Close(); }
  }

  static class LinkTest {
    static int failed;
    static void Is(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }

    // Nothing moves on the laptop while a phone opens the picture. The phone's player is ready a moment after the first pictures came, so it asks for a new one.
    static void Quiet(Hub hub, int port, string id, string token, int hold) {
      Share.Stage = new Stage();
      try {
        using (var f = new Fake(port)) {
          f.Send(new J("hello").With("id", id).With("token", token).With("role", "view")); f.Wait("screen"); var pic = new byte[hub.Share.Info.ScreenWidth * hub.Share.Info.ScreenHeight * 4]; for (int i = 0; i < pic.Length; i++) pic[i] = (byte)(i / 640);
          hub.Share.Feed(pic); Thread.Sleep(900); int keys; lock (f.Video) keys = f.Keys;
          f.Hold = hold; f.Send(new J("again")); var from = Util.Now(); bool shown = false; int got = 0;
          while (!shown && Util.Now() - from < 3000) { Thread.Sleep(10); lock (f.Video) { got = f.Keys > keys ? f.Video.Count - f.LastKey + 1 : 0; shown = got > hold; } }
          Is(shown, "on a quiet screen, a phone that keeps " + hold + " pictures back sees the first one" + (shown ? " after " + (Util.Now() - from) + " ms" : ": NO, only " + got + " came"));
        }
      } finally { Thread.Sleep(300); Share.Stage = null; }
    }

    // Shows made-up pictures: calm, then a lot of movement, then calm again, a few times. What the phone gets last must be what was shown last.
    static void Freeze(Hub hub, int port, string id, string token, int hold) {
      Share.Stage = new Stage();
      try {
        using (var f = new Fake(port) { Hold = hold == 60 ? 0 : hold }) {
          f.Send(new J("hello").With("id", id).With("token", token).With("role", "view")); f.Wait("screen"); int w = hub.Share.Info.ScreenWidth, h = hub.Share.Info.ScreenHeight; var good = new List<string>(); var pic = new byte[w * h * 4]; var random = new Random(4);
          var decoded = new byte[3]; PictureCallback seen = (u, d, a, b, st) => Marshal.Copy(d + st * (b / 2) + a / 2 * 4, decoded, 0, 3); var dec = Engine.LanoraDecoderStart(seen, IntPtr.Zero); int done = 0;
          for (int turn = 0; turn < 4; turn++) {
            byte shade = (byte)(40 + turn * 55); if (turn == 1) f.Hold = hold; // 60: this phone suddenly stops answering
            for (int k = 0; k < 25; k++) { // a new window: the whole picture changes, and changes again
              for (int i = 0; i < pic.Length; i += 4096) pic[i] = (byte)random.Next(256);
              if (k == 24 || k % 6 == 0) for (int i = 0; i < pic.Length; i++) pic[i] = k == 24 ? shade : (byte)((i / 64 + k * 9) & 255);
              hub.Share.Feed(pic); Thread.Sleep(12);
            }
            Thread.Sleep(1500);
            List<byte[]> v; lock (f.Video) v = f.Video.ToList(); for (; done < v.Count; done++) Engine.LanoraDecoderPush(dec, v[done], v[done].Length, done);
            good.Add(Math.Abs(decoded[0] - shade) < 12 ? "yes" : "FROZEN");
          }
          Engine.LanoraDecoderStop(dec); GC.KeepAlive(seen);
          Is(good.All(g => g == "yes"), (hold == 60 ? "a phone that stops answering" : "a phone that keeps " + hold + " pictures back") + " still gets every new window: " + string.Join(" ", good) + ", " + done + " pictures");
        }
      } finally { Thread.Sleep(300); Share.Stage = null; }
    }

    // With the real mouse, and a window that runs as administrator in front. Somebody else has to put it there: "LinkTest guard" then only moves the pointer a little.
    static int Guard(string report) {
      var words = new StringWriter(); Console.SetOut(words); var folder = Path.Combine(Path.GetTempPath(), "lanora-guard-" + Util.NewId(4)); var hub = new Hub(folder, IPAddress.Loopback, 0);
      try {
        hub.Start(); string id = "phone-" + Util.NewId(), token = Util.NewId(); hub.Store.Devices.Add(new Device { Id = id, Name = "Test phone", Kind = "phone", TokenHash = Util.Hex(Util.Sha(Encoding.ASCII.GetBytes(token))) });
        using (var line = new Fake(hub.Server.ActualPort)) {
          line.Send(new J("hello").With("id", id).With("token", token)); line.Wait("welcome"); line.Send(new J("hands").With("on", true));
          File.WriteAllText(report + ".ready", ""); IntPtr tm = IntPtr.Zero; for (int i = 0; i < 1500 && !Win.Guarded(tm = Win.GetForegroundWindow()); i++) Thread.Sleep(10);
          if (!Win.Guarded(tm)) { Is(false, "no window that runs as administrator came to the front"); return failed; }
          Is(true, "in front: " + Win.Class(tm)); POINT a, b; Win.GetCursorPos(out a);
          line.Send(new J("text").With("v", "x")); Is(line.Wait("note", 1500).S("why").Contains("administrator") && Win.GetForegroundWindow() == tm, "typing: the phone is told why it does not work");
          int wide = Win.GetSystemMetrics(0), way = a.X > 400 ? -1 : 1; for (int k = 0; k < 20; k++) { line.Send(new J("m").With("a", "move").With("dx", way * 4.0 / wide).With("dy", 0)); Thread.Sleep(10); } Thread.Sleep(200); Win.GetCursorPos(out b);
          Is(Math.Abs(way * (b.X - a.X) - 80) <= 4, "the pointer follows the mouse pad: " + way * (b.X - a.X) + " of 80 dots"); Is(!Win.IsIconic(tm) && Win.IsWindowVisible(tm), "and that window is still open where it was"); Console.WriteLine("       now in front: " + Win.Class(Win.GetForegroundWindow()));
          var r = Win.Frame(tm); int x = (r.Left + r.Right) / 2, y = r.Top + 14; if (Win.RootAt(x, y) == tm) { Input.MoveTo(x, y); Thread.Sleep(5200); if (Win.RootAt(x, y) == tm) { line.Send(new J("m").With("a", "click")); Is(line.Wait("note", 1500).S("why").Contains("administrator"), "clicking on it: the phone is told why it does not work"); } }
          Input.MoveTo(a.X, a.Y);
        }
      } catch (Exception e) { Is(false, e.ToString()); } finally { hub.Dispose(); Thread.Sleep(200); try { Directory.Delete(folder, true); } catch (Exception) { } Console.WriteLine(failed == 0 ? "ALL GOOD" : failed + " failed"); File.WriteAllText(report, words.ToString()); }
      return failed;
    }

    static int Main(string[] args) {
      if (args.Length == 2 && args[0] == "guard") return Guard(args[1]);
      Console.OutputEncoding = Encoding.UTF8;
      var folder = Path.Combine(Path.GetTempPath(), "lanora-link-" + Util.NewId(4));
      var hub = new Hub(folder, IPAddress.Loopback, 0); hub.Start(); int port = hub.Server.ActualPort;
      Pairing asked = null; hub.PairChanged += p => asked = p;
      string id = "phone-" + Util.NewId();
      try {
        // Strangers
        using (var f = new Fake(port)) { f.Send(new J("pair").With("id", id).With("name", "Test phone")); Is(f.Wait("no").S("why") == "closed", "nobody can be added unless the laptop's Add window is open"); }
        using (var f = new Fake(port)) { f.Send(new J("hello").With("id", id).With("token", "x")); Is(f.Wait("no").S("why") == "unknown" && f.Gone(), "an unknown phone is turned away"); }
        using (var f = new Fake(port)) { f.Send(new J("run").With("id", "x")); Is(f.Gone(), "commands from a stranger close the line"); }
        using (var f = new Fake(port)) { f.Raw(new byte[] { 0x7f, 0xff, 0xff, 0xff, 1 }); Is(f.Gone(), "a huge message from a stranger closes the line"); }
        Is(Server.Home(IPAddress.Parse("192.168.0.9")) && Server.Home(IPAddress.Parse("10.1.2.3")) && !Server.Home(IPAddress.Parse("8.8.8.8")) && !Server.Home(IPAddress.Parse("172.32.0.1")), "only home addresses are let in");

        // Pairing
        string token;
        hub.OpenPairing();
        using (var f = new Fake(port)) {
          f.Send(new J("pair").With("id", id).With("name", "Test phone").With("kind", "phone"));
          var commit = f.Wait("commit").S("c"); var mine = Util.Random(32);
          f.Send(new J("nonce").With("n", Util.Hex(mine)));
          var reveal = f.Wait("reveal").S("n"); var theirs = Enumerable.Range(0, reveal.Length / 2).Select(i => Convert.ToByte(reveal.Substring(i * 2, 2), 16)).ToArray();
          Is(commit.Length == 64 && commit == Util.Hex(PairCode.Commit(theirs, f.Fp, id)), "the laptop's promise checks out");
          var number = PairCode.Number(f.Fp, id, theirs, mine); Thread.Sleep(50);
          Is(asked != null && asked.Number == number, "both screens show the same number: " + number);
          Is(PairCode.Number(Util.Random(32), id, theirs, mine) != number, "with someone in between, the numbers differ");
          using (var g = new Fake(port)) { g.Send(new J("pair").With("id", "other-device").With("name", "Other")); Is(g.Wait("no").S("why") == "busy", "a second phone cannot sneak in at the same time"); }
          f.Send(new J("match")); Is(f.Wait("paired", 500).Count == 0, "one yes is not enough");
          hub.SayMatch(); var paired = f.Wait("paired"); token = paired.S("token"); Is(token.Length == 64 && hub.Store.Devices.Count == 1, "after both say yes, the phone is added");
        }
        Is(!File.ReadAllText(Path.Combine(folder, "lanora.json")).Contains(token), "the laptop's file does not contain the phone's key");

        // Everyday use
        var cmd = hub.Keep("Wait a little", "teal", "spark", new List<Step> { new Step { Type = "scroll", Amount = 0, Exe = "no-such-app.exe", App = "Nothing", WindowClass = "none" } }, "");
        using (var line = new Fake(port)) using (var view = new Fake(port)) {
          var hello = new J("hello").With("id", id).With("token", token);
          line.Send(hello); var w = line.Wait("welcome"); Is(w.A("commands").Count == 1 && w.A("commands")[0].S("name") == "Wait a little", "the phone gets its commands");
          Is(!w.ToString().Contains("no-such-app"), "inner details stay on the laptop");
          int sent = 0; long took = 0;

          // The mouse pad: works without watching, but only after the phone says so, and Stop on the laptop ends it. Nothing here reaches the real mouse.
          var got = new List<INPUT>(); Input.Divert = list => { lock (got) got.AddRange(list); foreach (var k in list) if (k.Type == 0 && (k.Data.Mouse.Flags & 1) != 0) { int l = Win.GetSystemMetrics(76), t = Win.GetSystemMetrics(77); Share.Stage.Cursor = new POINT { X = (int)Math.Round(l + k.Data.Mouse.X / 65535.0 * (Win.GetSystemMetrics(78) - 1)), Y = (int)Math.Round(t + k.Data.Mouse.Y / 65535.0 * (Win.GetSystemMetrics(79) - 1)) }; } };
          Share.Stage = new Stage { Cursor = new POINT { X = 400, Y = 300 } }; int across = Win.GetSystemMetrics(0); Func<int> flags = () => { lock (got) { int f = 0; foreach (var k in got) f |= k.Type == 0 ? k.Data.Mouse.Flags & 0xFF : 0x1000; return f; } }; Action clear = () => { lock (got) got.Clear(); };
          line.Send(new J("m").With("a", "move").With("dx", .1).With("dy", 0)); Thread.Sleep(150); Is(flags() == 0, "the mouse stays still until the phone opens its mouse pad");
          line.Send(new J("hands").With("on", true)); Thread.Sleep(150); Is(hub.Holding.Count == 1, "the laptop knows who holds the mouse");
          line.Send(new J("m").With("a", "move").With("dx", .1).With("dy", .05)); Thread.Sleep(150); Is(Math.Abs(Share.Stage.Cursor.X - 400 - across * .1) <= 1 && Share.Stage.Cursor.Y > 310, "the mouse pad moves the pointer from where it is");
          int from = Share.Stage.Cursor.X; for (int k = 0; k < 40; k++) line.Send(new J("m").With("a", "move").With("dx", .4 / across).With("dy", 0)); Thread.Sleep(250); Is(Math.Abs(Share.Stage.Cursor.X - from - 16) <= 1, "very slow movements add up: " + (Share.Stage.Cursor.X - from) + " of 16 dots");
          line.Send(new J("m").With("a", "move").With("dx", -1).With("dy", -1)); line.Send(new J("m").With("a", "move").With("dx", -1).With("dy", -1)); Thread.Sleep(150); Is(Share.Stage.Cursor.X == Win.GetSystemMetrics(76) && Share.Stage.Cursor.Y == Win.GetSystemMetrics(77), "the pointer stops at the edge");
          clear(); line.Send(new J("m").With("a", "click").With("b", "right")); Thread.Sleep(200); Is(flags() == 0x18, "right button"); clear(); line.Send(new J("m").With("a", "click").With("b", "middle")); Thread.Sleep(200); Is(flags() == 0x60, "middle button"); clear(); line.Send(new J("m").With("a", "down")); line.Send(new J("m").With("a", "up")); line.Send(new J("key").With("v", "Ctrl+C")); Thread.Sleep(250); Is(flags() == 0x1006, "hold, let go, and keys");
          // Tap, touch again and slide drags. Windows must not take it for a double click, or a window would fill the screen instead of moving.
          Func<int> presses = () => { lock (got) return got.Count(k => k.Type == 0 && (k.Data.Mouse.Flags & 2) != 0); }; Action<POINT> at = p => { Thread.Sleep(Win.GetDoubleClickTime() + 60); Share.Stage.Cursor = p; clear(); };
          Func<J, POINT> tapThen = down => { at(new POINT { X = 600, Y = 400 }); line.Send(new J("m").With("a", "click")); line.Send(down); var c = System.Diagnostics.Stopwatch.StartNew(); while (presses() < 2 && c.ElapsedMilliseconds < 2000) Thread.Sleep(2); took = c.ElapsedMilliseconds; var p = Share.Stage.Cursor; line.Send(new J("m").With("a", "up")); Thread.Sleep(60); return p; };
          var q = tapThen(new J("m").With("a", "down").With("way", "x")); Is(q.X == 600 && Math.Abs(q.Y - 400) * 2 > Win.GetSystemMetrics(37) && Math.Abs(q.Y - 400) < 9 && took < 200, "sideways drag after a tap: no double click, the press is " + (q.Y - 400) + " dots lower, after " + took + " ms");
          q = tapThen(new J("m").With("a", "down").With("way", "y")); Is(q.Y == 400 && Math.Abs(q.X - 600) * 2 > Win.GetSystemMetrics(36) && Math.Abs(q.X - 600) < 9 && took < 200, "drag up or down after a tap: " + (q.X - 600) + " dots to the side, after " + took + " ms");
          at(new POINT { X = 600, Y = 400 }); line.Send(new J("m").With("a", "click")); Thread.Sleep(Win.GetDoubleClickTime() - 100); line.Send(new J("m").With("a", "down").With("way", "")); { var c = System.Diagnostics.Stopwatch.StartNew(); while (presses() < 2 && c.ElapsedMilliseconds < 2000) Thread.Sleep(2); Is(Share.Stage.Cursor.X == 600 && Share.Stage.Cursor.Y == 400 && c.ElapsedMilliseconds > 40 && c.ElapsedMilliseconds < 260, "tap, then hold: it waits until it is no double click, " + c.ElapsedMilliseconds + " ms"); line.Send(new J("m").With("a", "up")); Thread.Sleep(60); }
          at(new POINT { X = 600, Y = 400 }); line.Send(new J("m").With("a", "down").With("way", "x")); Thread.Sleep(100); Is(presses() == 1 && Share.Stage.Cursor.Y == 400, "without a tap before, the pointer stays exactly where it is"); line.Send(new J("m").With("a", "up"));
          q = tapThen(new J("m").With("a", "click")); Is(q.X == 600 && q.Y == 400 && took < 200, "two taps stay a double click"); clear();
          hub.StopAll(); Is(line.Wait("off").S("why").Contains("Stopped") && hub.Holding.Count == 0, "Stop on the laptop takes the mouse back"); clear(); line.Send(new J("m").With("a", "click")); Thread.Sleep(150); Is(flags() == 0, "and later clicks are ignored");
          hub.FullControl = false; line.Send(new J("hands").With("on", true)); Is(line.Wait("off").S("why").Contains("switched off") && hub.Holding.Count == 0, "with free control switched off there is no mouse pad"); hub.FullControl = true;
          line.Send(new J("ping")); Is(line.Wait("pong", 500).Count > 0, "the laptop answers a heartbeat");
          // A busy laptop carries out movements a little late. None of them may get lost.
          var whole = Input.Divert; var queue = new Queue<KeyValuePair<long, INPUT[]>>(); bool busy = true; Input.Divert = list => { lock (queue) queue.Enqueue(new KeyValuePair<long, INPUT[]>(Util.Now() + 35, list)); };
          var lag = new Thread(() => { while (true) { INPUT[] now = null; lock (queue) { if (queue.Count > 0 && queue.Peek().Key <= Util.Now()) now = queue.Dequeue().Value; else if (!busy && queue.Count == 0) return; } if (now != null) whole(now); else Thread.Sleep(1); } }); lag.Start();
          Share.Stage.Cursor = new POINT { X = 200, Y = 300 }; line.Send(new J("hands").With("on", true)); for (int k = 0; k < 60; k++) { line.Send(new J("m").With("a", "move").With("dx", 8.0 / across).With("dy", 0)); Thread.Sleep(8); } Thread.Sleep(150); busy = false; lag.Join(); Is(Math.Abs(Share.Stage.Cursor.X - 680) <= 2, "on a busy laptop no movement gets lost: " + (Share.Stage.Cursor.X - 200) + " of 480 dots");
          Input.Divert = list => { }; bool told = false; for (int k = 0; k < 20; k++) { if (!Input.MoveBy(9, 0, Input.Everywhere())) told = true; Thread.Sleep(10); } Input.Divert = whole; Is(told, "Lanora notices when Windows does not move the pointer"); Thread.Sleep(120); Share.Stage.Cursor = new POINT { X = 500, Y = 300 }; line.Send(new J("m").With("a", "move").With("dx", 10.0 / across).With("dy", 0)); Thread.Sleep(100); Is(Math.Abs(Share.Stage.Cursor.X - 510) <= 1, "and carries on from the right place afterwards"); line.Send(new J("hands").With("on", false)); Thread.Sleep(100);
          Share.Stage = null; Input.Divert = null;
          view.Send(new J("hello").With("id", id).With("token", token).With("role", "view")); var screen = view.Wait("screen", 8000); Is(screen.I("w") > 0, "watching starts: " + screen.I("w") + "x" + screen.I("h"));
          view.Send(new J("sound").With("on", true));
          var cu = view.Wait("cursor"); var fo = view.Wait("focus"); Is(cu.ContainsKey("x") && fo.ContainsKey("x1"), "the phone knows where the action is");
          POINT home; Win.GetCursorPos(out home);
          if (Win.IdleTime() > 1500) { line.Send(new J("m").With("x", .5).With("y", .5)); Thread.Sleep(200); POINT p; Win.GetCursorPos(out p); Is(Math.Abs(p.X - screen.I("w") / 2.0) < 4, "the phone can move the pointer"); Input.MoveTo(home.X, home.Y); }
          else Console.WriteLine("  --   pointer check skipped, someone is using the laptop");
          Thread.Sleep(2000);
          List<byte[]> video; lock (view.Video) video = view.Video.ToList();
          PictureCallback seen = (u, d, a, b, s) => sent++; var dec = Engine.LanoraDecoderStart(seen, IntPtr.Zero); foreach (var v in video) Engine.LanoraDecoderPush(dec, v, v.Length, 0); Engine.LanoraDecoderStop(dec); GC.KeepAlive(seen);
          Is(video.Count > 0 && sent == video.Count, "live picture: " + video.Count + " pictures, all readable, on the phone's side after " + (view.Late.Count > 0 ? (view.Late.Average() / 1000).ToString("0.0") : "?") + " ms on average");
          Console.WriteLine("       sound received: " + view.SoundBytes / 1024 + " KB (0 is fine when nothing is playing)");

          // A command that gets stuck asks instead of guessing
          hub.Runner.FindTime = 600;
          line.Send(new J("run").With("id", cmd.Id).With("on", "no-such-tv")); Is(line.Wait("oops").S("why").Contains("TV") && !hub.Runner.Busy, "nothing runs when the chosen TV is not there");
          hub.Runner.Stop(); // pressing Stop while nothing runs must not spoil the next question
          line.Send(new J("run").With("id", cmd.Id)); var ask = line.Wait("run", 4000, j => j.S("state") == "asking"); Is(ask.S("ask") == "stuck", "when stuck it asks: " + ask.S("why")); Thread.Sleep(400); Is(hub.Runner.Busy && hub.Runner.Current.State == "asking", "and it keeps waiting for the answer");
          line.Send(new J("run").With("id", cmd.Id)); Is(line.Wait("oops").S("why").Contains("busy"), "only one command at a time");
          line.Send(new J("answer").With("q", "wrong").With("choice", "skip")); Is(line.Wait("run", 400).Count == 0, "an answer to an old question is ignored");
          line.Send(new J("answer").With("q", ask.S("q")).With("choice", "skip")); Is(line.Wait("run", 4000, j => j.S("state") == "done").Count > 0, "after an answer it carries on");
          line.Send(new J("edit").With("id", cmd.Id).With("name", "Better name").With("color", "plum")); Is(line.Wait("commands").A("commands")[0].S("name") == "Better name", "renaming from the phone works");

          hub.FullControl = false; line.Send(new J("m").With("a", "click")); Is(line.Wait("oops").S("why").Contains("switched off"), "free control can be switched off");
          hub.FullControl = true;
          Is(hub.Share.On, "the laptop knows it is being watched"); hub.StopAll(); Is(view.Wait("bye").Count > 0 && view.Gone(), "Stop on the laptop ends watching"); Thread.Sleep(300); Is(!hub.Share.On, "and filming has stopped");

          // A very slow connection: pictures are left out, but what arrives is fresh
          using (var slow = new Fake(port)) {
            slow.ReadDelay = 50; slow.Send(new J("hello").With("id", id).With("token", token).With("role", "view")); Thread.Sleep(3000);
            long worst = slow.Late.Count > 0 ? slow.Late.Skip(3).DefaultIfEmpty().Max() / 1000 : 0; Is(slow.Video.Count > 3 && worst < 900, "a phone too slow for the stream still sees fresh pictures: " + slow.Video.Count + " pictures, never more than " + worst + " ms old");
          }
          // Many real phones keep the newest pictures back until more arrive. The picture must never freeze because of that.
          foreach (int hold in new[] { 0, 1, 3, 6, 60 }) Freeze(hub, port, id, token, hold);
          foreach (int hold in new[] { 0, 1, 2, 4, 8 }) Quiet(hub, port, id, token, hold);
          line.Send(new J("again").With("why", "chip\r\nof this phone " + new string('x', 900))); for (int k = 0; k < 60; k++) line.Send(new J("again").With("why", "again")); Thread.Sleep(500); var notes = File.Exists(Path.Combine(folder, "problems.log")) ? File.ReadAllText(Path.Combine(folder, "problems.log")) : "";
          Is(notes.Contains("Test phone could not show the picture: chipof this phone xxx") && notes.Length < 2500, "the laptop writes down why a phone shows nothing, and never too much: " + notes.Length + " letters");
          line.Send(new J("hands").With("on", true)); Thread.Sleep(100);
          using (var other = new Fake(port)) {
            other.Send(hello); other.Wait("welcome"); Is(line.Gone(), "when a phone comes back on a new line, the old one is closed"); other.Send(new J("hands").With("on", true)); Thread.Sleep(150); Is(hub.Holding.Count == 1, "and it carries on");
          }
          Thread.Sleep(300); Is(hub.Holding.Count == 0, "a phone that disappears lets go of the mouse");
          using (var last = new Fake(port)) { last.Send(hello); last.Wait("welcome"); hub.Forget(hub.Store.Devices[0]); Is(last.Wait("removed").Count > 0 && last.Gone(), "a removed phone is disconnected at once"); }
        }
        using (var f = new Fake(port)) { f.Send(new J("hello").With("id", id).With("token", token)); Is(f.Wait("no").S("why") == "unknown", "and cannot come back"); }
      } finally { hub.Dispose(); Thread.Sleep(200); try { Directory.Delete(folder, true); } catch (Exception) { } }
      Console.WriteLine(failed == 0 ? "ALL GOOD" : failed + " failed");
      return failed;
    }
  }
}

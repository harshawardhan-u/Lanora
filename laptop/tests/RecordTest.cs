// The example that started it all: open File Explorer, go to Downloads, record it, and play it back.
// It moves the real mouse, and closes only the windows it opened itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Lanora {
  static class RecordTest {
    static int failed;
    static void Is(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }

    // Clicks that look like a person's, so without Lanora's own mark.
    static void Person(int flags, int x = 0, int y = 0) {
      int left = Win.GetSystemMetrics(76), top = Win.GetSystemMetrics(77), w = Win.GetSystemMetrics(78), h = Win.GetSystemMetrics(79);
      var i = new INPUT { Type = 0, Data = new INPUTUNION { Mouse = new MOUSEINPUT { X = (int)((x - left) * 65535.0 / (w - 1)), Y = (int)((y - top) * 65535.0 / (h - 1)), Flags = flags } } };
      Win.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
    }
    // Only ever clicks inside the window it is meant for, never in something the owner of this laptop has open.
    static void PersonClick(IntPtr window, int x, int y, int times = 1) {
      Person(0x0001 | 0x8000 | 0x4000, x, y); Thread.Sleep(350);
      if (!Win.Belongs(Win.RootAt(x, y), window)) throw new Exception("a window of " + Path.GetFileName(Win.Exe(Win.ProcessOf(Win.RootAt(x, y)))) + " (" + Win.Class(Win.RootAt(x, y)) + ") is in the way at " + x + "," + y + ", so the test did not click");
      for (int i = 0; i < times; i++) { Person(0x0002); Thread.Sleep(40); Person(0x0004); Thread.Sleep(70); }
    }
    static void Search(string text) {
      PersonKey(0x5B);
      string exe = "";
      for (int i = 0; i < 60; i++) { Thread.Sleep(50); exe = Path.GetFileName(Win.Exe(Win.ProcessOf(Win.GetForegroundWindow()))).ToLowerInvariant(); if (exe == "searchhost.exe" || exe == "startmenuexperiencehost.exe") break; }
      if (exe != "searchhost.exe" && exe != "startmenuexperiencehost.exe") throw new Exception("Start did not open, so the test did not type");
      Thread.Sleep(400); foreach (var c in text) PersonKey(c);
      Thread.Sleep(1500); PersonKey(0x0D);
    }
    static void PersonKey(int vk) { foreach (var up in new[] { 0, 2 }) { Win.SendInput(1, new[] { new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { Key = (short)vk, Flags = up } } } }, Marshal.SizeOf(typeof(INPUT))); Thread.Sleep(25); } }

    static HashSet<IntPtr> Explorers() { var set = new HashSet<IntPtr>(); Win.EnumWindows((h, l) => { if (Win.IsWindowVisible(h) && Win.Class(h) == "CabinetWClass") set.Add(h); return true; }, IntPtr.Zero); return set; }
    static IntPtr WaitNew(HashSet<IntPtr> before, int ms = 8000) { for (int t = 0; t < ms; t += 50) { var n = Explorers().Except(before).FirstOrDefault(); if (n != IntPtr.Zero) return n; Thread.Sleep(50); } return IntPtr.Zero; }

    // ---- The same thing with the finished app: its own buttons, its own windows. Only Lanora's window is ever photographed.
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out int affinity);
    static void Shot(IntPtr h, string file) { RECT r; Win.GetWindowRect(h, out r); using (var b = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top)) { using (var g = System.Drawing.Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(file); } }
    static IntPtr WindowOf(int process, string title, int ms = 10000) {
      var found = IntPtr.Zero;
      for (int t = 0; t < ms && found == IntPtr.Zero; t += 50) { Win.EnumWindows((h, l) => { if (Win.IsWindowVisible(h) && Win.ProcessOf(h) == process && Win.Text(h) == title) { found = h; return false; } return true; }, IntPtr.Zero); if (found == IntPtr.Zero) Thread.Sleep(50); }
      return found;
    }
    static bool Has(IntPtr w, string name, int kind, int ms = 4000) { ElementInfo e; for (int t = 0; t < ms; t += 100) { var want = new ElementInfo { Name = name, Kind = kind }; if (Engine.LanoraFindElement(w.ToInt64(), ref want, .5, .5, out e) == 1) return true; Thread.Sleep(100); } return false; }
    // Lifts Lanora's own test window above the others. Nothing else is moved.
    static void Lift(IntPtr w) { foreach (var where in new[] { -1, -2 }) Win.SetWindowPos(w, new IntPtr(where), 0, 0, 0, 0, 0x0013); Thread.Sleep(150); }
    static void Press(IntPtr w, string button) {
      ElementInfo e = new ElementInfo(); bool got = false;
      for (int t = 0; t < 4000 && !got; t += 100) { var want = new ElementInfo { Name = button, Kind = 50000 }; got = Engine.LanoraFindElement(w.ToInt64(), ref want, .5, .5, out e) == 1; if (!got) Thread.Sleep(100); }
      Is(got, "button “" + button + "”"); if (!got) throw new Exception("stopping here");
      if (!Win.Belongs(Win.RootAt(e.CenterX, e.CenterY), w)) Lift(w);
      for (int t = 0; t < 3000 && !Win.Belongs(Win.RootAt(e.CenterX, e.CenterY), w); t += 100) { RECT mr; Win.GetWindowRect(w, out mr); Person(0x0001 | 0x8000 | 0x4000, (mr.Left + mr.Right) / 2 + t / 50, mr.Top + 60); Thread.Sleep(100); if (t % 1000 == 900) Lift(w); } // a preview of the taskbar closes by itself
      PersonClick(w, e.CenterX, e.CenterY); Thread.Sleep(700);
    }
    static int WholeApp(string exe, string pictures) {
      var data = Path.Combine(pictures, "data-app"); if (Directory.Exists(data)) Directory.Delete(data, true); Directory.CreateDirectory(pictures);
      POINT home; Win.GetCursorPos(out home); var before = Explorers(); var p = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false }; p.EnvironmentVariables["LANORA_DATA"] = data; p.EnvironmentVariables["LANORA_ONLY_HERE"] = "1";
      var clock = System.Diagnostics.Stopwatch.StartNew(); var app = System.Diagnostics.Process.Start(p);
      try {
        var main = WindowOf(app.Id, "Lanora"); Is(main != IntPtr.Zero, "Lanora opens in " + clock.ElapsedMilliseconds + " ms"); Thread.Sleep(1500); Shot(main, Path.Combine(pictures, "app1.png"));
        Press(main, "Record a command");
        var rec = WindowOf(app.Id, "Lanora is recording"); Is(rec != IntPtr.Zero, "the floating window is there"); if (rec == IntPtr.Zero) { Shot(main, Path.Combine(pictures, "app-stuck.png")); throw new Exception("stopping here"); } int hidden; GetWindowDisplayAffinity(rec, out hidden); Is(hidden == 0x11, "and phones never see it"); Is(Win.IsIconic(main), "the big window steps aside");
        Search("FILE EXPLORER"); var w = WaitNew(before); Is(w != IntPtr.Zero, "File Explorer opened"); if (w == IntPtr.Zero) return 1; Thread.Sleep(1200); Win.SetWindowPos(w, IntPtr.Zero, 700, 40, 800, 900, 0x0014); Thread.Sleep(500);
        var ahead = Win.GetForegroundWindow(); Console.WriteLine("       in front now: " + (ahead == w ? "File Explorer" : Win.Class(ahead) + " of " + Path.GetFileName(Win.Exe(Win.ProcessOf(ahead)))));
        Is(Has(rec, "1 step", 50020), "the map shows the first step at once");
        foreach (var n in new[] { "Downloads", "Downloads (pinned)" }) { ElementInfo d; var want = new ElementInfo { Name = n, Kind = 50024 }; if (Engine.LanoraFindElement(w.ToInt64(), ref want, .1, .4, out d) == 1) { PersonClick(w, d.CenterX, d.CenterY); break; } }
        Is(Has(rec, "2 steps", 50020), "and the second one");
        Press(rec, "I’m done"); Thread.Sleep(900); Shot(main, Path.Combine(pictures, "app2.png"));
        Win.PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero);
        Press(main, "Save"); Thread.Sleep(900); Shot(main, Path.Combine(pictures, "app3.png"));
        var again = Explorers(); Press(main, "Open Downloads"); Thread.Sleep(500); Shot(main, Path.Combine(pictures, "app4.png")); Press(main, "Do it now");
        var second = WaitNew(again); Is(second != IntPtr.Zero, "it opens File Explorer by itself"); Thread.Sleep(3500); Is(second != IntPtr.Zero && Win.Text(second).Contains("Downloads"), "and goes to Downloads");
      } catch (Exception e) { Is(false, e.Message); } finally {
        foreach (var h in Explorers().Except(before)) if (Win.Text(h).Contains("Downloads")) Win.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
        Input.MoveTo(home.X, home.Y); System.Diagnostics.Process.Start(exe, "--quit"); Is(app.WaitForExit(8000), "it quits cleanly"); if (!app.HasExited) app.Kill();
        var bad = Path.Combine(data, "problems.log"); Is(!File.Exists(bad), "no hidden problems" + (File.Exists(bad) ? ": " + File.ReadAllText(bad) : ""));
      }
      Console.WriteLine(failed == 0 ? "ALL GOOD" : failed + " failed"); return failed;
    }

    // ---- Everything together: the finished laptop app and the finished phone app on a pretend phone.
    static string adb;
    static string Adb(string what) { var p = new System.Diagnostics.ProcessStartInfo(adb, "-s emulator-5584 " + what) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 }; using (var r = System.Diagnostics.Process.Start(p)) { r.ErrorDataReceived += (s, e) => { }; r.BeginErrorReadLine(); var t = r.StandardOutput.ReadToEnd(); r.WaitForExit(); return t; } }
    static string OnPhone() { Adb("shell uiautomator dump /sdcard/u.xml"); return Adb("exec-out cat /sdcard/u.xml"); } // only words and places, no picture
    static bool PhoneHas(string text, int tries = 4) { for (int i = 0; i < tries; i++) { if (OnPhone().Contains(text)) return true; Thread.Sleep(300); } return false; }
    static bool PhonePress(string text, bool must = true) {
      for (int i = 0; i < (must ? 5 : 1); i++) {
        foreach (System.Text.RegularExpressions.Match n in System.Text.RegularExpressions.Regex.Matches(OnPhone(), "<node [^>]*>")) {
          var t = n.Value; if (!t.Contains(" text=\"" + text + "\"") && !t.Contains("content-desc=\"" + text + "\"")) continue;
          var b = System.Text.RegularExpressions.Regex.Match(t, "bounds=\"\\[(\\d+),(\\d+)\\]\\[(\\d+),(\\d+)\\]"); Func<int, int> v = k => int.Parse(b.Groups[k].Value);
          int x = (v(1) + v(3)) / 2, y = (v(2) + v(4)) / 2; Adb("shell input swipe " + x + " " + y + " " + (x + 7) + " " + (y + 5) + " 110"); // a real finger is never perfectly still
          if (must) Is(true, "phone: “" + text + "”"); return true;
        }
        Thread.Sleep(400);
      }
      if (must) { Is(false, "phone: “" + text + "”"); throw new Exception("stopping here"); }
      return false;
    }
    // The live picture must follow every new window, and the little bar must never be in the way.
    static int Bar(string exe, string pictures, string adbPath) {
      adb = adbPath; var data = Path.Combine(pictures, "data-bar"); if (Directory.Exists(data)) Directory.Delete(data, true); Directory.CreateDirectory(pictures); System.Windows.Forms.Form card = null; System.Windows.Forms.Control stage = null;
      POINT home; Win.GetCursorPos(out home); var p = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false }; p.EnvironmentVariables["LANORA_DATA"] = data; p.EnvironmentVariables["LANORA_ONLY_HERE"] = "1"; var app = System.Diagnostics.Process.Start(p);
      try {
        var main = WindowOf(app.Id, "Lanora"); Pair(app.Id, main, exe); Win.ShowWindow(main, 6);
        PhonePress("Control laptop"); var bar = WindowOf(app.Id, "Lanora bar"); Is(bar != IntPtr.Zero, "the bar with Stop is there"); int hidden; GetWindowDisplayAffinity(bar, out hidden); Is(hidden == 0x11, "somebody who only watches does not see it");
        PhonePress("Following the action. Press to see everything"); var see = Spot("Laptop screen"); var pad = Spot("Mouse pad"); Adb("shell input swipe " + (pad.Left + 200) + " " + (pad.Top + 200) + " " + (pad.Left + 260) + " " + (pad.Top + 230) + " 200"); Thread.Sleep(500); GetWindowDisplayAffinity(bar, out hidden); Is(hidden == 0, "a phone that holds the mouse can see it"); RECT wide, r; Win.GetWindowRect(bar, out wide); int sw = Win.GetSystemMetrics(0), sh = Win.GetSystemMetrics(1);

        // New windows, one after the other, like opening Edge over Chrome
        var up = new ManualResetEvent(false); var t = new Thread(() => { stage = new System.Windows.Forms.Control(); stage.CreateControl(); var h = stage.Handle; up.Set(); System.Windows.Forms.Application.Run(); }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); up.WaitOne();
        var colours = new[] { System.Drawing.Color.White, System.Drawing.Color.FromArgb(200, 40, 40), System.Drawing.Color.FromArgb(40, 160, 60), System.Drawing.Color.FromArgb(40, 70, 200), System.Drawing.Color.FromArgb(230, 200, 60), System.Drawing.Color.FromArgb(150, 40, 170) }; var got = new List<string>();
        foreach (var c in colours) {
          stage.Invoke(new Action(() => { var old = card; card = new Quiet { BackColor = c, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(sw / 4, sh / 5), Size = new System.Drawing.Size(sw / 2, sh / 2), ShowInTaskbar = false, TopMost = true }; card.Show(); Win.SetWindowPos(card.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0053); if (old != null) old.Close(); }));
          var clock = System.Diagnostics.Stopwatch.StartNew(); double off; Thread.Sleep(200);
          do off = Different(see, true); while (off > 20 && clock.ElapsedMilliseconds < 5000);
          got.Add(off <= 20 ? clock.ElapsedMilliseconds + " ms" : "NO (" + off.ToString("0") + ")"); Thread.Sleep(900);
        }
        stage.Invoke(new Action(() => card.Close()));
        var before = Explorers(); System.Diagnostics.Process.Start("explorer.exe", "shell:Downloads"); var folder = WaitNew(before); Thread.Sleep(1500); { var clock = System.Diagnostics.Stopwatch.StartNew(); double off; do off = Different(see); while (off > 9 && clock.ElapsedMilliseconds < 5000); got.Add("a real folder window: " + (off <= 9 ? "yes" : "NO") + " (" + off.ToString("0.0") + ")"); } if (folder != IntPtr.Zero) Win.PostMessage(folder, 0x0010, IntPtr.Zero, IntPtr.Zero);
        Is(got.All(g => !g.Contains("NO")), "every new window shows up on the phone: " + string.Join(" ", got));

        // A window is moved by the bar at its top, the way people do it on a laptop: tap, touch again, slide
        System.Windows.Forms.Form win = null; stage.Invoke(new Action(() => { win = new System.Windows.Forms.Form { Text = "Lanora test", StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(sw / 2 - 200, sh / 2 - 60), Size = new System.Drawing.Size(520, 300), ShowInTaskbar = false, TopMost = true }; win.Show(); }));
        int qx = (pad.Left + pad.Right) / 2 + 150, qy = (pad.Top + pad.Bottom) / 2 + 100; Func<string, int, string> finger = (what, k) => "input motionevent " + what + " " + (qx - 66 * k) + " " + (qy - 42 * k) + "; "; string slide = finger("MOVE", 1) + finger("MOVE", 2) + finger("MOVE", 3) + finger("MOVE", 4) + finger("MOVE", 5) + "sleep 0.1; " + finger("UP", 5), tap = finger("DOWN", 0) + finger("UP", 0);
        Func<string, string> play = script => {
          bool full = false; stage.Invoke(new Action(() => { win.WindowState = System.Windows.Forms.FormWindowState.Normal; win.Location = new System.Drawing.Point(sw / 2 - 200, sh / 2 - 60); })); Thread.Sleep(700); RECT a, b; Win.GetWindowRect(win.Handle, out a); int tx = a.Left + 200, ty = a.Top + 18; Input.MoveTo(tx, ty); Thread.Sleep(300); if (!Win.Belongs(Win.RootAt(tx, ty), win.Handle)) throw new Exception("another window is in the way, so the test did not click");
          Adb("shell \"" + script + "\""); Thread.Sleep(700); POINT p; Win.GetCursorPos(out p); Win.GetWindowRect(win.Handle, out b); stage.Invoke(new Action(() => full = win.WindowState == System.Windows.Forms.FormWindowState.Maximized));
          return full ? "full screen" : Math.Abs(b.Left - a.Left) < 3 && Math.Abs(b.Top - a.Top) < 3 ? "stayed" + (tx - p.X > 30 ? ", pointer moved" : "") : tx - p.X > 30 && Math.Abs(a.Left - b.Left - (tx - p.X)) < 9 && Math.Abs(a.Top - b.Top - (ty - p.Y)) < 9 ? "moved with the pointer" : "moved, but not with the pointer";
        };
        var did = play(tap + finger("DOWN", 0) + slide); Is(did == "moved with the pointer", "tap, touch again, slide: the window " + did);
        did = play(tap + "sleep 0.12; " + finger("DOWN", 0) + slide); Is(did == "moved with the pointer", "the same with a slower finger: the window " + did);
        did = play(tap + finger("DOWN", 0) + "sleep 0.6; " + slide); Is(did == "moved with the pointer", "tap, touch again, wait, slide: the window " + did);
        did = play(finger("DOWN", 0) + "sleep 0.6; " + slide); Is(did == "moved with the pointer", "hold, slide: the window " + did);
        did = play(tap + tap); Is(did == "full screen", "two taps: the window went to " + did);
        did = play(tap + "sleep 0.7; " + finger("DOWN", 0) + slide); Is(did == "stayed, pointer moved", "a tap, and later a slide: the window " + did);
        stage.Invoke(new Action(() => win.Close())); Thread.Sleep(5000);

        Win.GetWindowRect(bar, out r); Is(r.Width < wide.Width / 2, "after a few seconds the bar is small: " + wide.Width + " → " + r.Width + " dots wide");
        // Dragged from the phone: hold, then slide
        Action<int, int> over = (x, y) => { Input.MoveTo(x, y); Thread.Sleep(350); if (!Win.Belongs(Win.RootAt(x, y), bar)) throw new Exception("another window is in the way, so the test did not click"); };
        over(r.Left + 14, (r.Top + r.Bottom) / 2); int px = (pad.Left + pad.Right) / 2 + 150, py = (pad.Top + pad.Bottom) / 2 + 100; Func<int, string> to = k => " " + (px - 330 * k / 5) + " " + (py - 210 * k / 5); // held a little longer than needed, like a person does
        Adb("shell \"input motionevent DOWN" + to(0) + "; sleep 0.6; input motionevent MOVE" + to(1) + "; input motionevent MOVE" + to(2) + "; input motionevent MOVE" + to(3) + "; input motionevent MOVE" + to(4) + "; input motionevent MOVE" + to(5) + "; sleep 0.2; input motionevent UP" + to(5) + "\""); Thread.Sleep(600); POINT at; Win.GetCursorPos(out at);
        RECT moved; Win.GetWindowRect(bar, out moved); Is(r.Left - moved.Left > 30 && Math.Abs(moved.Left + 14 - at.X) < 4 && Math.Abs((moved.Top + moved.Bottom) / 2 - at.Y) < 4, "the phone can drag it away, right under the pointer: " + r.Left + "," + r.Top + " → " + moved.Left + "," + moved.Top);
        // Dragged on the laptop
        over(moved.Left + 14, (moved.Top + moved.Bottom) / 2); int gx = moved.Left + 14, gy = (moved.Top + moved.Bottom) / 2; Person(2); for (int k = 1; k <= 10; k++) { Person(0x0001 | 0x8000 | 0x4000, gx - 12 * k, gy - 10 * k); Thread.Sleep(15); } Person(4); Thread.Sleep(400);
        RECT last; Win.GetWindowRect(bar, out last); Is(Math.Abs(moved.Left - last.Left - 120) < 6 && Math.Abs(moved.Top - last.Top - 100) < 6, "and so can the mouse: " + moved.Left + "," + moved.Top + " → " + last.Left + "," + last.Top); Thread.Sleep(300); Is(File.ReadAllText(Path.Combine(data, "lanora.json")).Contains("\"bar\""), "the place is remembered");
        over(last.Right - 20, (last.Top + last.Bottom) / 2); Adb("shell input swipe " + px + " " + py + " " + (px + 5) + " " + (py + 4) + " 90"); Is(PhoneHas("Mouse pad, keys and live screen", 8), "pressing its Stop from the phone ends it"); Thread.Sleep(300); Is(!Win.IsWindowVisible(bar), "and the bar goes away");
        PhonePress("Control laptop"); Thread.Sleep(2500); Win.GetWindowRect(bar, out r); Is(Win.IsWindowVisible(bar) && Math.Abs((r.Top + r.Bottom) / 2 - (last.Top + last.Bottom) / 2) < 30, "next time it is where it was left");
      } catch (Exception e) { Is(false, e.Message); } finally {
        if (stage != null) stage.BeginInvoke(new Action(() => { if (card != null) card.Close(); System.Windows.Forms.Application.ExitThread(); })); Input.ReleaseAll();
        Input.MoveTo(home.X, home.Y); System.Diagnostics.Process.Start(exe, "--quit"); Is(app.WaitForExit(8000), "it quits cleanly"); if (!app.HasExited) app.Kill();
        var bad = Path.Combine(data, "problems.log"); Is(!File.Exists(bad), "no hidden problems" + (File.Exists(bad) ? ": " + File.ReadAllText(bad) : ""));
      }
      Console.WriteLine(failed == 0 ? "ALL GOOD" : failed + " failed"); return failed;
    }
    sealed class Quiet : System.Windows.Forms.Form { protected override bool ShowWithoutActivation { get { return true; } } protected override System.Windows.Forms.CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x00000080; return c; } } }
    static RECT Spot(string what) { for (int i = 0; i < 6; i++) { var m = System.Text.RegularExpressions.Regex.Match(OnPhone(), "content-desc=\"" + what + "\"[^>]*bounds=\"\\[(\\d+),(\\d+)\\]\\[(\\d+),(\\d+)\\]\""); if (m.Success) return new RECT { Left = int.Parse(m.Groups[1].Value), Top = int.Parse(m.Groups[2].Value), Right = int.Parse(m.Groups[3].Value), Bottom = int.Parse(m.Groups[4].Value) }; Thread.Sleep(300); } throw new Exception("“" + what + "” is not on the phone"); }
    // How different the phone's picture is from the laptop's screen: 0 is the same, 255 is black against white.
    // Both are shrunk to a few dots in memory and forgotten at once. Nobody looks at them.
    // With "card", only the middle of the coloured card counts: whatever else moves on the screen, like a film, must not decide.
    static double Different(RECT see, bool card = false) {
      const int W = 48, H = 27; int sw = Win.GetSystemMetrics(0), sh = Win.GetSystemMetrics(1); double fit = Math.Min((see.Right - see.Left) / (double)sw, (see.Bottom - see.Top) / (double)sh); double w = sw * fit, h = sh * fit;
      var p = new System.Diagnostics.ProcessStartInfo(adb, "-s emulator-5584 exec-out screencap -p") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
      using (var r = System.Diagnostics.Process.Start(p)) using (var m = new MemoryStream()) using (var here = new System.Drawing.Bitmap(sw, sh)) {
        r.StandardOutput.BaseStream.CopyTo(m); r.WaitForExit(); m.Position = 0; using (var g = System.Drawing.Graphics.FromImage(here)) g.CopyFromScreen(0, 0, 0, 0, here.Size);
        using (var phone = new System.Drawing.Bitmap(m)) using (var a = Shrink(phone, new System.Drawing.RectangleF((float)((see.Left + see.Right - w) / 2), (float)((see.Top + see.Bottom - h) / 2), (float)w, (float)h), W, H)) using (var b = Shrink(here, new System.Drawing.RectangleF(0, 0, sw, sh), W, H)) {
          double sum = 0; int n = 0; for (int y = card ? 7 : 1; y < (card ? 17 : H - 1); y++) for (int x = card ? 14 : 1; x < (card ? 34 : W - 1); x++) { var c = a.GetPixel(x, y); var d = b.GetPixel(x, y); sum += (Math.Abs(c.R - d.R) + Math.Abs(c.G - d.G) + Math.Abs(c.B - d.B)) / 3.0; n++; } return sum / n;
        }
      }
    }
    static System.Drawing.Bitmap Shrink(System.Drawing.Bitmap from, System.Drawing.RectangleF part, int w, int h) { var b = new System.Drawing.Bitmap(w, h); using (var g = System.Drawing.Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(from, new System.Drawing.RectangleF(0, 0, w, h), part, System.Drawing.GraphicsUnit.Pixel); } return b; }

    static void Pair(int process, IntPtr main, string exe) {
        RECT mr; Win.GetWindowRect(main, out mr); Person(0x0001 | 0x8000 | 0x4000, (mr.Left + mr.Right) / 2, mr.Top + 60); // away from the taskbar, whose previews would cover the buttons
        Thread.Sleep(1200); Adb("reverse tcp:47470 tcp:47480"); Adb("shell pm clear app.lanora"); Adb("shell am start -n app.lanora/.MainActivity");
        Press(main, "Add your phone or TV"); var add = WindowOf(process, "Add a phone or TV"); Is(add != IntPtr.Zero, "the Add window opens");
        using (var web = new System.Net.WebClient()) Is(web.DownloadData("http://127.0.0.1:47482/sofa.apk").Length == new FileInfo(Path.Combine(Path.GetDirectoryName(exe), "Lanora.apk")).Length, "the phone app can be downloaded from the laptop");
        PhonePress("It’s not in the list"); PhonePress("Address, like 192.168.0.6"); Adb("shell input text 127.0.0.1"); Adb("shell input keyevent 66"); Thread.Sleep(1500);
        var number = System.Text.RegularExpressions.Regex.Match(OnPhone(), "text=\"(\\d{3} \\d{3})\"").Groups[1].Value; Is(number.Length == 7 && Has(add, number, 50020), "both show the same number");
        PhonePress("Yes, the same"); Press(add, "Yes, the same number"); Thread.Sleep(800); Press(add, "Good");
    }
    static int Everything(string exe, string pictures, string adbPath) {
      adb = adbPath; var data = Path.Combine(pictures, "data-app"); if (!File.Exists(Path.Combine(data, "problems.log")) && !Directory.Exists(data)) throw new Exception("run the app test first, it records the command"); // uses the command recorded there
      POINT home; Win.GetCursorPos(out home); var before = Explorers(); var p = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false }; p.EnvironmentVariables["LANORA_DATA"] = data; p.EnvironmentVariables["LANORA_ONLY_HERE"] = "1"; var app = System.Diagnostics.Process.Start(p);
      try {
        var main = WindowOf(app.Id, "Lanora"); Pair(app.Id, main, exe); Is(PhoneHas("Open Downloads"), "the command is on the phone");
        Win.ShowWindow(main, 6); Thread.Sleep(400);
        PhonePress("Open Downloads"); var w = WaitNew(before, 12000); Is(w != IntPtr.Zero, "pressing it on the phone opens File Explorer on the laptop"); Is(PhoneHas("Done", 6), "the phone says Done"); Is(w != IntPtr.Zero && Win.Text(w).Contains("Downloads"), "Downloads is open");
        Is(WindowOf(app.Id, "Lanora bar", 100) != IntPtr.Zero, "the laptop shows that a phone is watching"); Adb("shell input keyevent 4"); Thread.Sleep(1500);
        if (w != IntPtr.Zero) Win.PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero);

        // The other way round
        Adb("shell settings put secure enabled_accessibility_services app.lanora/app.lanora.mirror.Hands"); Adb("shell settings put secure accessibility_enabled 1");
        System.Diagnostics.Process.Start(exe).WaitForExit(5000); Thread.Sleep(900); Is(!Win.IsIconic(main), "starting Lanora again just brings it back");
        var phoneName = Adb("shell settings get global device_name").Trim(); Press(main, phoneName + ", connected"); Press(main, "See this phone on the laptop"); var ph = WindowOf(app.Id, phoneName); Is(ph != IntPtr.Zero, "the phone window opens");
        PhonePress("Continue"); Thread.Sleep(900); if (PhonePress("ALLOW", false)) Thread.Sleep(900); PhonePress("START"); Thread.Sleep(3000);
        Shot(ph, Path.Combine(pictures, "app5.png")); bool tap = Adb("shell dumpsys package app.lanora").Contains("mirror.Hands"); Is(Has(ph, "Home", 50000, 600) == tap, tap ? "the phone window has its buttons" : "without the extra version there are no buttons that do nothing");
        if (tap) { Press(ph, "Home"); Thread.Sleep(1500); Shot(ph, Path.Combine(pictures, "app6.png")); }
        if (tap) Is(!Adb("shell dumpsys activity activities").Split('\n').Any(l => l.Contains("topResumedActivity") && l.Contains("app.lanora")), "Home on the laptop's phone window works on the phone");
        RECT r; Win.GetWindowRect(ph, out r); Win.PostMessage(ph, 0x0010, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(1500);
        Is(!Adb("shell dumpsys media_projection").Contains("app.lanora"), "closing the window ends it on the phone");
      } catch (Exception e) { Is(false, e.Message); } finally {
        foreach (var h in Explorers().Except(before)) if (Win.Text(h).Contains("Downloads")) Win.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
        Input.MoveTo(home.X, home.Y); System.Diagnostics.Process.Start(exe, "--quit"); Is(app.WaitForExit(8000), "it quits cleanly"); if (!app.HasExited) app.Kill();
        var bad = Path.Combine(data, "problems.log"); Is(!File.Exists(bad), "no hidden problems" + (File.Exists(bad) ? ": " + File.ReadAllText(bad) : ""));
      }
      Console.WriteLine(failed == 0 ? "ALL GOOD" : failed + " failed"); return failed;
    }

    [STAThread] static int Main(string[] args) {
      Console.OutputEncoding = Encoding.UTF8;
      if (!Win.Unlocked()) { Console.WriteLine("The laptop is locked, so this cannot be tested now."); return 2; }
      int calm = int.Parse(Environment.GetEnvironmentVariable("LANORA_CALM") ?? "2500"), most = int.Parse(Environment.GetEnvironmentVariable("LANORA_PATIENCE") ?? "20000"); for (int i = 0; i < most / 100 && Win.IdleTime() < calm; i++) Thread.Sleep(100);
      if (Win.IdleTime() < calm) { Console.WriteLine("Someone is using the laptop, so the test waits for another time."); return 2; }
      Environment.SetEnvironmentVariable("LANORA_ONLY_HERE", "1"); // never touches the Lanora the owner of this laptop has open
      if (args.Length == 3 && args[0] == "app") return WholeApp(args[1], args[2]);
      if (args.Length == 4 && args[0] == "bar") return Bar(args[1], args[2], args[3]);
      if (args.Length == 4 && args[0] == "all") return Everything(args[1], args[2], args[3]);
      POINT home; Win.GetCursorPos(out home);
      var mine = new List<IntPtr>(); var before = Explorers();
      try {
        var tray = IntPtr.Zero; Win.EnumWindows((h, l) => { if (Win.Class(h) == "Shell_TrayWnd") { tray = h; return false; } return true; }, IntPtr.Zero);
        var recorder = new Recorder(); recorder.Start();
        // Open File Explorer from the taskbar if it is there, otherwise from Start by typing its name.
        ElementInfo button = new ElementInfo(); bool onBar = false;
        if (before.Count == 0) foreach (var name in new[] { "File Explorer", "File Explorer pinned" }) { var want = new ElementInfo { Name = name, Kind = 50000 }; if (!onBar) onBar = Engine.LanoraFindElement(tray.ToInt64(), ref want, .5, .5, out button) == 1; }
        if (onBar) PersonClick(tray, button.CenterX, button.CenterY); else Search("FILE EXPLORER");
        Console.WriteLine("opened from " + (onBar ? "the taskbar" : "Start"));
        var w = WaitNew(before); Is(w != IntPtr.Zero, "File Explorer opened"); if (w == IntPtr.Zero) return 1;
        mine.Add(w); Thread.Sleep(1200);
        Win.SetWindowPos(w, IntPtr.Zero, 1100, 40, 800, 900, 0x0014); Thread.Sleep(500); // beside anything that always stays on top
        ElementInfo downloads; var tree = new ElementInfo { Name = "Downloads", Kind = 50024 }; int got = 0;
        foreach (var name in new[] { "Downloads", "Downloads (pinned)" }) { tree.Name = name; if (got == 0) got = Engine.LanoraFindElement(w.ToInt64(), ref tree, .1, .4, out downloads); else break; if (got == 1) { PersonClick(w, downloads.CenterX, downloads.CenterY); } }
        Is(got == 1, "Downloads is in the side list"); Thread.Sleep(1300);
        Is(Win.Text(w).Contains("Downloads"), "it is showing Downloads");
        var steps = recorder.Stop();
        Console.WriteLine("recorded:"); foreach (var s in steps) Console.WriteLine("     " + s.Say() + "   [" + s.App + "]");
        Is(steps.Count == 2 && steps[0].Type == "open" && steps[0].App == "File Explorer", "first step is: Open File Explorer");
        Is(steps.Count == 2 && steps[1].Type == "click" && steps[1].Name.StartsWith("Downloads"), "second step is: Click Downloads");

        var saved = Command.From(J.Parse(new Command { Name = "Show Downloads", Steps = steps }.ToJson().ToString()));
        var again = Explorers(); var runner = new Runner(); var log = new List<string>();
        runner.Changed += r => { lock (log) log.Add(r.State + " " + r.Step + "/" + r.Total + " " + r.Doing + r.Why); };
        var clock = System.Diagnostics.Stopwatch.StartNew(); var run = runner.Start(saved);
        var second = WaitNew(again); if (second != IntPtr.Zero) mine.Add(second);
        while (runner.Busy && clock.ElapsedMilliseconds < 25000 && run.State != "asking") Thread.Sleep(50);
        Is(run.State == "done", "played back: " + string.Join(" | ", log)); if (run.State != "done") runner.Stop();
        Console.WriteLine("     took " + clock.ElapsedMilliseconds / 1000.0 + " s"); Thread.Sleep(700);
        Is(second != IntPtr.Zero && Win.Text(second).Contains("Downloads"), "the new window shows Downloads: " + Win.Text(second));
      } catch (Exception e) { Is(false, e.Message); } finally {
        foreach (var h in mine) Win.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
        Input.MoveTo(home.X, home.Y);
      }
      Console.WriteLine(failed == 0 ? "ALL GOOD" : failed + " failed");
      return failed == 0 ? 0 : 1;
    }
  }
}
